using System.Text;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using WJb;
using DurableAgent.Console.Clients;
using DurableAgent.Console.Contracts;
using Xunit;

namespace DurableAgent.Console.Tests;

public sealed class DurableAgentWorkflowTests : IDisposable
{
    private readonly string _tempSessionDir = Path.Combine(
        Path.GetTempPath(),
        $"wjb-agent-tests-{Guid.NewGuid():N}");

    public void Dispose()
    {
        if (Directory.Exists(_tempSessionDir))
        {
            Directory.Delete(_tempSessionDir, recursive: true);
        }
    }

    [Theory]
    [InlineData(0.85, true)]
    [InlineData(0.75, true)]
    [InlineData(0.74, false)]
    [InlineData(0.10, false)]
    public void DecisionThreshold_DeterminesRefundBranching(double probability, bool expectedRequiresApproval)
    {
        var decision = new TicketDecisionResult(TicketCategory.BillingRefund, probability);
        const double approvalThreshold = 0.75;

        bool requiresRefundFlow = decision.Category == TicketCategory.BillingRefund
                                  && decision.RefundProbability >= approvalThreshold;

        Assert.Equal(expectedRequiresApproval, requiresRefundFlow);
    }

    [Fact]
    public void TryTransitionToProcessingApproval_AllowsOnlySingleConcurrentWinner()
    {
        // Arrange
        var store = new FileAgentSessionStore(_tempSessionDir);
        store.Save(new AgentSessionState(
            TicketId: "TCK-CAS-01",
            OrderId: "ORD-88",
            Amount: 79.50m,
            Status: AgentWorkflowStatus.AwaitingHumanApproval,
            ContinuationToken: null,
            PollAttempt: 3,
            PendingToolCallId: "req_refund_88",
            PendingToolName: "RefundOrder",
            FinalResponse: null));

        // Act: simulate 10 concurrent workers trying to claim the same approval signal
        bool[] results = Enumerable.Range(0, 10)
            .AsParallel()
            .Select(index => store.TryTransitionToProcessingApproval("TCK-CAS-01", "req_refund_88", out _))
            .ToArray();


        // Assert: strictly one winner transitions the state to ProcessingApproval
        Assert.Equal(1, results.Count(static won => won));
        Assert.Equal(AgentWorkflowStatus.ProcessingApproval, store.GetRequired("TCK-CAS-01").Status);
    }

    [Theory]
    [InlineData(true, AgentWorkflowStatus.Completed, "Refund approved")]
    [InlineData(false, AgentWorkflowStatus.Rejected, "Refund rejected")]
    public async Task FullHostRestartRecovery_ResumesPausedWorkflowAcrossDisposedHosts(
        bool isApproved,
        AgentWorkflowStatus expectedFinalStatus,
        string expectedResponsePrefix)
    {
        // Arrange
        CancellationToken ct = TestContext.Current.CancellationToken;
        string stateFile = Path.Combine(_tempSessionDir, "host-state.json");
        string ticketId = $"TCK-{Guid.NewGuid():N}";

        // Phase 1: Run Host #1 until workflow pauses at AwaitingHumanApproval, then tear down Host #1 completely
        await using (var sp1 = BuildServices(_tempSessionDir))
        await using (var host1 = BuildHost(sp1, stateFile))
        {
            await host1.StartAsync(ct);

            await host1.EnqueueAsync(new SupportTicketPayload(
                TicketId: ticketId,
                CustomerId: "CUST-99",
                OrderId: "ORD-42",
                Message: "I was charged twice for my subscription, please issue a refund.",
                RequestedRefundAmount: 149.99m), ct);

            await WaitUntilIdleAsync(host1, ct);
            await host1.StopAsync(ct);
        }

        // Verify persisted pause state on disk with zero active hosts
        var diskCheckStore = new FileAgentSessionStore(_tempSessionDir);
        AgentSessionState paused = diskCheckStore.GetRequired(ticketId);
        Assert.Equal(AgentWorkflowStatus.AwaitingHumanApproval, paused.Status);
        Assert.Equal(3, paused.PollAttempt);
        Assert.Equal("req_refund_01", paused.PendingToolCallId);

        // Phase 2: Boot a brand new Host #2 and complete the recovered workflow
        await using (var sp2 = BuildServices(_tempSessionDir))
        await using (var host2 = BuildHost(sp2, stateFile))
        {
            await host2.StartAsync(ct);

            var signal = new ToolApprovalSignal(
                TicketId: ticketId,
                ToolCallId: paused.PendingToolCallId!,
                IsApproved: isApproved,
                ReviewerNote: "Verified");

            // Enqueue duplicate signals to verify CAS idempotency under real WJbHost execution
            await host2.EnqueueAsync(signal, ct);
            await host2.EnqueueAsync(signal, ct);

            await WaitUntilIdleAsync(host2, ct);
            await host2.StopAsync(ct);
        }

        // Assert final persisted state after Host #2 shutdown
        AgentSessionState completed = diskCheckStore.GetRequired(ticketId);
        Assert.Equal(expectedFinalStatus, completed.Status);
        Assert.Null(completed.PendingToolCallId);
        Assert.NotNull(completed.FinalResponse);
        Assert.StartsWith(expectedResponsePrefix, completed.FinalResponse);
    }

    private static ServiceProvider BuildServices(string sessionDir)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new FileAgentSessionStore(sessionDir));
        services.AddSingleton<SimulatedTicketClassifier>();
        services.AddSingleton<IChatClient, SimulatedBackgroundChatClient>();
        return services.BuildServiceProvider();
    }

    private static IWJbHost BuildHost(IServiceProvider sp, string stateFile)
    {
        return WJbHost.Create(wjb =>
        {
        wjb.UseServices(sp);
        wjb.UseFileStateStorage(stateFile);

        wjb.Map<SupportTicketPayload>(async (
            SupportTicketPayload ticket,
            SimulatedTicketClassifier classifier,
            FileAgentSessionStore store,
            CancellationToken ct) =>
        {
            TicketDecisionResult decision = await classifier.ClassifyAsync(ticket, ct);
            bool requiresRefund = decision.Category == TicketCategory.BillingRefund
                                  && decision.RefundProbability >= 0.75;

            store.Save(new AgentSessionState(
                TicketId: ticket.TicketId,
                OrderId: ticket.OrderId,
                Amount: ticket.RequestedRefundAmount,
                Status: requiresRefund ? AgentWorkflowStatus.PollingBackgroundModel : AgentWorkflowStatus.Completed,
                ContinuationToken: null,
                PollAttempt: 0,
                PendingToolCallId: null,
                PendingToolName: null,
                FinalResponse: requiresRefund ? null : "Routed to standard support queue."));

            return requiresRefund ? new PollTicketSessionJob(ticket.TicketId) : null;
        });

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
            ChatResponse response = await chatClient.GetResponseAsync(
                [new ChatMessage(ChatRole.User, $"Process refund for order {session.OrderId}")],
                new ChatOptions
                {
                    ConversationId = session.TicketId,
                    AllowBackgroundResponses = true,
                    ContinuationToken = session.ContinuationToken is not null
                        ? ResponseContinuationToken.FromBytes(Encoding.UTF8.GetBytes(session.ContinuationToken))
                        : null
                },
                ct);

            if (response.ContinuationToken is { } nextToken)
            {
                store.Save(session with
                {
                    ContinuationToken = Encoding.UTF8.GetString(nextToken.ToBytes().Span),
                    PollAttempt = attempt
                });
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
            }

            return null;
        });

            wjb.Map<ToolApprovalSignal>(async (
                ToolApprovalSignal signal,
                IChatClient chatClient,
                FileAgentSessionStore store,
                CancellationToken ct) =>
            {
                if (!store.TryTransitionToProcessingApproval(signal.TicketId, signal.ToolCallId, out AgentSessionState? session))
                {
                    return;
                }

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
                    FinalResponse = finalResponse.Text
                });
            });
        });
    }

    private static async Task WaitUntilIdleAsync(IWJbHost host, CancellationToken ct)
    {
        while (true)
        {
            await Task.Delay(30, ct);
            WJbHostSnapshot snap = host.GetSnapshot();
            if (snap.Active == 0 && snap.Jobs.All(j => !j.IsQueued))
            {
                break;
            }
        }
    }

    [Fact]
    public void TryTransitionToProcessingApproval_ReclaimsStaleLease_AfterWorkerCrash()
    {
        // Arrange: worker #1 claimed the lease at t0 and crashed before completing
        var store = new FileAgentSessionStore(_tempSessionDir);
        DateTimeOffset t0 = new(2027, 1, 1, 12, 0, 0, TimeSpan.Zero);

        store.Save(new AgentSessionState(
            TicketId: "TCK-LEASE-01",
            OrderId: "ORD-99",
            Amount: 199.00m,
            Status: AgentWorkflowStatus.AwaitingHumanApproval,
            ContinuationToken: null,
            PollAttempt: 3,
            PendingToolCallId: "req_refund_99",
            PendingToolName: "RefundOrder",
            FinalResponse: null));

        bool firstClaim = store.TryTransitionToProcessingApproval(
            "TCK-LEASE-01",
            "req_refund_99",
            out _,
            leaseDuration: TimeSpan.FromSeconds(30),
            utcNow: t0);
        Assert.True(firstClaim);

        // Act 1: another worker tries before lease expires (t0 + 15s) -> blocked
        bool activeLeaseClaim = store.TryTransitionToProcessingApproval(
            "TCK-LEASE-01",
            "req_refund_99",
            out _,
            leaseDuration: TimeSpan.FromSeconds(30),
            utcNow: t0.AddSeconds(15));
        Assert.False(activeLeaseClaim);

        // Act 2: recovery worker tries after lease expires (t0 + 31s) -> reclaims lease
        bool recoveredClaim = store.TryTransitionToProcessingApproval(
            "TCK-LEASE-01",
            "req_refund_99",
            out AgentSessionState? reclaimed,
            leaseDuration: TimeSpan.FromSeconds(30),
            utcNow: t0.AddSeconds(31));

        // Assert
        Assert.True(recoveredClaim);
        Assert.NotNull(reclaimed);
        Assert.Equal(AgentWorkflowStatus.ProcessingApproval, reclaimed.Status);
        Assert.Equal(t0.AddSeconds(61), reclaimed.ApprovalLeaseExpiresAtUtc);
    }
}
