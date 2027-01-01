using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using WJb;
using DurableAgent.Console.Clients;
using DurableAgent.Console.Contracts;

string sessionDir = Path.Combine(Path.GetTempPath(), $"wjb-durable-agent-{Guid.NewGuid():N}");
string hostStateFile = Path.Combine(sessionDir, "wjb-host-state.json");

try
{
    // =========================================================================
    // PHASE 1: Start first host instance, classify tickets, poll & pause at HITL
    // =========================================================================
    Console.WriteLine("=== PHASE 1: Starting Host #1 ===");
    await using (var sp1 = BuildServiceProvider(sessionDir))
    await using (var host1 = CreateAgentHost(sp1, hostStateFile))
    {
        await host1.StartAsync();

        await host1.EnqueueAsync(new SupportTicketPayload(
            TicketId: "TCK-9000",
            CustomerId: "CUST-05",
            OrderId: "ORD-11",
            Message: "Where can I download my PDF invoice?",
            RequestedRefundAmount: 0m));

        await host1.EnqueueAsync(new SupportTicketPayload(
            TicketId: "TCK-9001",
            CustomerId: "CUST-10",
            OrderId: "ORD-42",
            Message: "I was charged twice for order ORD-42. Please issue a refund.",
            RequestedRefundAmount: 149.99m));

        await WaitUntilIdleAsync(host1);
        await host1.StopAsync();
    }

    Console.WriteLine("\n=== Host #1 completely stopped & disposed (simulating process restart) ===\n");

    // =========================================================================
    // PHASE 2: Boot a brand new host instance, recover from disk & approve tool
    // =========================================================================
    Console.WriteLine("=== PHASE 2: Starting Host #2 & Recovering Session ===");
    await using (var sp2 = BuildServiceProvider(sessionDir))
    await using (var host2 = CreateAgentHost(sp2, hostStateFile))
    {
        await host2.StartAsync();

        var recoveredStore = sp2.GetRequiredService<FileAgentSessionStore>();
        AgentSessionState pausedState = recoveredStore.GetRequired("TCK-9001");
        Console.WriteLine($">>> Recovered session {pausedState.TicketId} in state '{pausedState.Status}' for {pausedState.PendingToolName} (${pausedState.Amount}). Approving... <<<\n");

        var signal = new ToolApprovalSignal(
            TicketId: pausedState.TicketId,
            ToolCallId: pausedState.PendingToolCallId!,
            IsApproved: true,
            ReviewerNote: "Verified duplicate transaction in Stripe");

        // Enqueue twice concurrently to verify compare-and-swap idempotency
        await host2.EnqueueAsync(signal);
        await host2.EnqueueAsync(signal);

        await WaitUntilIdleAsync(host2);
        await host2.StopAsync();
    }
}
finally
{
    if (Directory.Exists(sessionDir))
    {
        Directory.Delete(sessionDir, recursive: true);
    }
}

static ServiceProvider BuildServiceProvider(string sessionDirectory)
{
    var services = new ServiceCollection();
    services.AddSingleton(new FileAgentSessionStore(sessionDirectory));
    services.AddSingleton<SimulatedTicketClassifier>();
    services.AddSingleton<IChatClient, SimulatedBackgroundChatClient>();
    return services.BuildServiceProvider();
}

static IWJbHost CreateAgentHost(IServiceProvider serviceProvider, string stateFilePath)
{
    const double RefundApprovalThreshold = 0.75;

    return WJbHost.Create(wjb =>
    {
        wjb.UseServices(serviceProvider);
        wjb.UseFileStateStorage(stateFilePath);

        // Step 1: Classify incoming ticket and return PollTicketSessionJob? as a continuation
        wjb.Map<SupportTicketPayload>(async (
            SupportTicketPayload ticket,
            SimulatedTicketClassifier classifier,
            FileAgentSessionStore store,
            CancellationToken ct) =>
        {
            Console.WriteLine($"[Step 1] Classifying ticket {ticket.TicketId}...");
            TicketDecisionResult decision = await classifier.ClassifyAsync(ticket, ct);

            bool requiresRefundFlow = decision.Category == TicketCategory.BillingRefund
                                      && decision.RefundProbability >= RefundApprovalThreshold;

            var session = new AgentSessionState(
                TicketId: ticket.TicketId,
                OrderId: ticket.OrderId,
                Amount: ticket.RequestedRefundAmount,
                Status: requiresRefundFlow ? AgentWorkflowStatus.PollingBackgroundModel : AgentWorkflowStatus.Completed,
                ContinuationToken: null,
                PollAttempt: 0,
                PendingToolCallId: null,
                PendingToolName: null,
                FinalResponse: requiresRefundFlow ? null : "Routed to standard support queue.");

            store.Save(session);
            Console.WriteLine($"[Step 1] Category: {decision.Category} (Refund prob: {decision.RefundProbability:P0})");

            if (!requiresRefundFlow)
            {
                Console.WriteLine($"[Step 1] Completed without refund workflow.");
                return null;
            }

            return new PollTicketSessionJob(ticket.TicketId);
        });

        // Step 2: Non-blocking background polling; returns next PollTicketSessionJob? until HITL pause
        wjb.Map<PollTicketSessionJob>(async (
            PollTicketSessionJob job,
            IChatClient chatClient,
            FileAgentSessionStore store,
            CancellationToken ct) =>
        {
            AgentSessionState session = store.GetRequired(job.TicketId);
            if (session.Status != AgentWorkflowStatus.PollingBackgroundModel)
            {
                return null;
            }

            int attempt = session.PollAttempt + 1;
            var options = new ChatOptions
            {
                ConversationId = session.TicketId,
                AllowBackgroundResponses = true,
                ContinuationToken = session.ContinuationToken is not null
                    ? ResponseContinuationToken.FromBytes(Encoding.UTF8.GetBytes(session.ContinuationToken))
                    : null
            };

            Console.WriteLine($"[Step 2] Polling background model for {job.TicketId} (Attempt #{attempt})...");
            ChatResponse response = await chatClient.GetResponseAsync(
                [new ChatMessage(ChatRole.User, $"Process refund for order {session.OrderId}")],
                options,
                ct);

            if (response.ContinuationToken is { } nextToken)
            {
                string tokenText = Encoding.UTF8.GetString(nextToken.ToBytes().Span);
                store.Save(session with
                {
                    ContinuationToken = tokenText,
                    PollAttempt = attempt
                });

                Console.WriteLine($"[Step 2] Model still working. Persisted token '{tokenText}' -> continuation.");
                return new PollTicketSessionJob(job.TicketId);
            }

            ToolApprovalRequestContent? approvalReq = response.Messages
                .SelectMany(m => m.Contents)
                .OfType<ToolApprovalRequestContent>()
                .FirstOrDefault();

            if (approvalReq is not null)
            {
                string toolName = approvalReq.ToolCall is FunctionCallContent fn ? fn.Name : approvalReq.ToolCall.CallId;

                store.Save(session with
                {
                    Status = AgentWorkflowStatus.AwaitingHumanApproval,
                    ContinuationToken = null,
                    PollAttempt = attempt,
                    PendingToolCallId = approvalReq.RequestId,
                    PendingToolName = toolName
                });

                Console.WriteLine($"[Step 2] PAUSED: Tool '{toolName}' requires human approval (RequestId: {approvalReq.RequestId}).");
            }

            return null;
        });

        // Step 3: Compare-and-swap idempotent resumption after human-in-the-loop approval signal
        wjb.Map<ToolApprovalSignal>(async (
            ToolApprovalSignal signal,
            IChatClient chatClient,
            FileAgentSessionStore store,
            CancellationToken ct) =>
        {
            if (!store.TryTransitionToProcessingApproval(signal.TicketId, signal.ToolCallId, out AgentSessionState? session))
            {
                Console.WriteLine($"[Step 3] Ignored duplicate or concurrent approval signal for {signal.TicketId}.");
                return;
            }

            Console.WriteLine($"[Step 3] Claimed lock & resuming {signal.TicketId} with decision Approved={signal.IsApproved}...");

            var toolCall = new FunctionCallContent(signal.ToolCallId, session.PendingToolName ?? "RefundOrder");
            var approvalReply = new ToolApprovalResponseContent(signal.ToolCallId, signal.IsApproved, toolCall);

            ChatResponse finalResponse = await chatClient.GetResponseAsync(
                [new ChatMessage(ChatRole.User, [approvalReply])],
                new ChatOptions { ConversationId = session.TicketId },
                ct);

            store.Save(session with
            {
                Status = signal.IsApproved ? AgentWorkflowStatus.Completed : AgentWorkflowStatus.Rejected,
                PendingToolCallId = null,
                ApprovalLeaseExpiresAtUtc = null,
                FinalResponse = finalResponse.Text
            });

            Console.WriteLine($"[Step 3] DONE: {finalResponse.Text}");
        });
    });
}

static async Task WaitUntilIdleAsync(IWJbHost host)
{
    while (true)
    {
        await Task.Delay(50);
        WJbHostSnapshot snap = host.GetSnapshot();
        if (snap.Active == 0 && snap.Jobs.All(j => !j.IsQueued))
        {
            break;
        }
    }
}
