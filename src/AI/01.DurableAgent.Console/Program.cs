using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using WJb;
using WJb.Demo.AI.Clients;
using WJb.Demo.AI.Contracts;

// 1. Configure DI container without reflection scanning
var services = new ServiceCollection();
services.AddSingleton<AgentSessionStore>();
services.AddSingleton<SimulatedTicketClassifier>();
services.AddSingleton<IChatClient, SimulatedBackgroundChatClient>();

await using var serviceProvider = services.BuildServiceProvider();

var approvalPauseReached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var workflowCompleted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

// 2. Configure WJb host (WJb.Generators intercepts .Map<T>() at compile time)
await using var host = WJbHost.Create(wjb =>
{
    wjb.UseServices(serviceProvider);

    // Step 1: Classify incoming support ticket
    wjb.Map<SupportTicketPayload>(async (
        SupportTicketPayload ticket,
        SimulatedTicketClassifier classifier,
        AgentSessionStore store,
        IWJbClient client,
        CancellationToken ct) =>
    {
        Console.WriteLine($"[Step 1] Classifying ticket {ticket.TicketId}...");
        TicketDecisionResult decision = await classifier.ClassifyAsync(ticket, ct);

        var session = new AgentSessionState(
            TicketId: ticket.TicketId,
            OrderId: ticket.OrderId,
            Amount: ticket.RequestedRefundAmount,
            Status: AgentWorkflowStatus.PollingBackgroundModel,
            ContinuationToken: null,
            PollAttempt: 0,
            PendingToolCallId: null,
            PendingToolName: null,
            FinalResponse: null);

        store.Save(session);
        Console.WriteLine($"[Step 1] Category: {decision.Category} (Refund prob: {decision.RefundProbability:P0})");

        await client.EnqueueAsync(new PollTicketSessionJob(ticket.TicketId), ct);
    }, JobDeliveryMode.InMemory);

    // Step 2: Poll background LLM response using ContinuationToken until HITL approval is needed
    wjb.Map<PollTicketSessionJob>(async (
        PollTicketSessionJob job,
        IChatClient chatClient,
        AgentSessionStore store,
        IWJbClient client,
        CancellationToken ct) =>
    {
        AgentSessionState session = store.GetRequired(job.TicketId);
        int attempt = session.PollAttempt + 1;

        var options = new ChatOptions
        {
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

        // If model is still reasoning in background, save token and re-enqueue without blocking worker
        if (response.ContinuationToken is { } nextToken)
        {
            string tokenText = Encoding.UTF8.GetString(nextToken.ToBytes().Span);
            store.Save(session with
            {
                ContinuationToken = tokenText,
                PollAttempt = attempt
            });

            Console.WriteLine($"[Step 2] Model still working. Saved token '{tokenText}' and re-enqueued.");
            await Task.Delay(TimeSpan.FromMilliseconds(300), ct);
            await client.EnqueueAsync(new PollTicketSessionJob(job.TicketId), ct);
            return;
        }

        // Check if model requested human approval before executing RefundOrder
        ToolApprovalRequestContent? approvalReq = response.Messages
            .SelectMany(m => m.Contents)
            .OfType<ToolApprovalRequestContent>()
            .FirstOrDefault();

        if (approvalReq is not null)
        {
            string toolName = approvalReq.ToolCall is FunctionCallContent fn
                ? fn.Name
                : approvalReq.ToolCall.CallId;

            store.Save(session with
            {
                Status = AgentWorkflowStatus.AwaitingHumanApproval,
                ContinuationToken = null,
                PollAttempt = attempt,
                PendingToolCallId = approvalReq.RequestId,
                PendingToolName = toolName
            });

            Console.WriteLine($"[Step 2] PAUSED: Tool '{toolName}' requires human approval (RequestId: {approvalReq.RequestId}).");
            approvalPauseReached.TrySetResult();
        }
    }, JobDeliveryMode.InMemory);

    // Step 3: Resume workflow after human-in-the-loop approval signal
    wjb.Map<ToolApprovalSignal>(async (
        ToolApprovalSignal signal,
        IChatClient chatClient,
        AgentSessionStore store,
        CancellationToken ct) =>
    {
        AgentSessionState session = store.GetRequired(signal.TicketId);
        Console.WriteLine($"[Step 3] Resuming {signal.TicketId} with decision Approved={signal.IsApproved}...");

        var toolCall = new FunctionCallContent(signal.ToolCallId, session.PendingToolName ?? "RefundOrder");
        var approvalReply = new ToolApprovalResponseContent(signal.ToolCallId, signal.IsApproved, toolCall);

        ChatResponse finalResponse = await chatClient.GetResponseAsync(
            [new ChatMessage(ChatRole.User, [approvalReply])],
            cancellationToken: ct);

        store.Save(session with
        {
            Status = signal.IsApproved ? AgentWorkflowStatus.Completed : AgentWorkflowStatus.Rejected,
            PendingToolCallId = null,
            FinalResponse = finalResponse.Text
        });

        Console.WriteLine($"[Step 3] DONE: {finalResponse.Text}");
        workflowCompleted.TrySetResult();
    }, JobDeliveryMode.InMemory);
});

await host.StartAsync();

// 3. Run demo scenario
var store = serviceProvider.GetRequiredService<AgentSessionStore>();

var incomingTicket = new SupportTicketPayload(
    TicketId: "TCK-9001",
    CustomerId: "CUST-10",
    OrderId: "ORD-42",
    Message: "I was charged twice for order ORD-42. Please issue a refund.",
    RequestedRefundAmount: 149.99m);

await host.EnqueueAsync(incomingTicket);

// Wait until workflow hits the HITL pause
await approvalPauseReached.Task;

AgentSessionState pausedState = store.GetRequired("TCK-9001");
Console.WriteLine($"\n>>> Operator action required for {pausedState.PendingToolName} (${pausedState.Amount}). Approving... <<<\n");

// Simulate operator approval signal
await host.EnqueueAsync(new ToolApprovalSignal(
    TicketId: pausedState.TicketId,
    ToolCallId: pausedState.PendingToolCallId!,
    IsApproved: true,
    ReviewerNote: "Verified duplicate transaction in Stripe"));

await workflowCompleted.Task;

/// <summary>
/// Lightweight job payload for scheduling the next background poll iteration.
/// </summary>
public sealed record PollTicketSessionJob(string TicketId);
