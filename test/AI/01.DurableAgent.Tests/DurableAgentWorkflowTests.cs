using System.Text;
using Microsoft.Extensions.AI;
using WJb.Demo.AI.Clients;
using WJb.Demo.AI.Contracts;
using Xunit;

namespace WJb.Demo.AI.Tests;

public sealed class DurableAgentWorkflowTests
{
    [Theory]
    [InlineData(0.85, true)]
    [InlineData(0.75, true)]
    [InlineData(0.74, false)]
    [InlineData(0.10, false)]
    public void DecisionThreshold_DeterminesRefundBranching(double probability, bool expectedRequiresApproval)
    {
        // Arrange
        var decision = new TicketDecisionResult(TicketCategory.BillingRefund, probability);
        const double approvalThreshold = 0.75;

        // Act
        bool requiresRefundFlow = decision.Category == TicketCategory.BillingRefund
                                  && decision.RefundProbability >= approvalThreshold;

        // Assert
        Assert.Equal(expectedRequiresApproval, requiresRefundFlow);
    }

    [Fact]
    public void WorkflowTransition_OnToolApprovalRequest_PausesAndStoresPendingCallId()
    {
        // Arrange
        var pollingState = new AgentSessionState(
            TicketId: "TCK-55",
            OrderId: "ORD-77",
            Amount: 50.00m,
            Status: AgentWorkflowStatus.PollingBackgroundModel,
            ContinuationToken: "tok_1",
            PollAttempt: 1,
            PendingToolCallId: null,
            PendingToolName: null,
            FinalResponse: null);

        // Act
        var pausedState = pollingState with
        {
            Status = AgentWorkflowStatus.AwaitingHumanApproval,
            ContinuationToken = null,
            PendingToolCallId = "call_abc_123",
            PendingToolName = "RefundOrder"
        };

        // Assert
        Assert.Equal(AgentWorkflowStatus.AwaitingHumanApproval, pausedState.Status);
        Assert.Null(pausedState.ContinuationToken);
        Assert.Equal("call_abc_123", pausedState.PendingToolCallId);
    }

    [Theory]
    [InlineData(true, AgentWorkflowStatus.Completed, "Refund approved")]
    [InlineData(false, AgentWorkflowStatus.Rejected, "Refund rejected")]
    public async Task EndToEndAgentWorkflow_PollsTokensPausesForApproval_AndCompletesWithDecision(
        bool isApproved,
        AgentWorkflowStatus expectedFinalStatus,
        string expectedResponsePrefix)
    {
        // Arrange
        CancellationToken ct = TestContext.Current.CancellationToken;
        var store = new AgentSessionStore();
        var classifier = new SimulatedTicketClassifier();
        using var chatClient = new SimulatedBackgroundChatClient();

        var ticket = new SupportTicketPayload(
            TicketId: $"TCK-{Guid.NewGuid():N}",
            CustomerId: "CUST-99",
            OrderId: "ORD-42",
            Message: "I was charged twice for my subscription, please issue a refund.",
            RequestedRefundAmount: 149.99m);

        // Act - Step 1: Classification
        TicketDecisionResult decision = await classifier.ClassifyAsync(ticket, ct);
        Assert.Equal(TicketCategory.BillingRefund, decision.Category);
        Assert.True(decision.RefundProbability >= 0.75);

        store.Save(new AgentSessionState(
            TicketId: ticket.TicketId,
            OrderId: ticket.OrderId,
            Amount: ticket.RequestedRefundAmount,
            Status: AgentWorkflowStatus.PollingBackgroundModel,
            ContinuationToken: null,
            PollAttempt: 0,
            PendingToolCallId: null,
            PendingToolName: null,
            FinalResponse: null));

        // Act - Step 2: Background polling loop until ToolApprovalRequestContent is emitted
        while (true)
        {
            AgentSessionState current = store.GetRequired(ticket.TicketId);
            var options = new ChatOptions
            {
                AllowBackgroundResponses = true,
                ContinuationToken = current.ContinuationToken is not null
                    ? ResponseContinuationToken.FromBytes(Encoding.UTF8.GetBytes(current.ContinuationToken))
                    : null
            };

            ChatResponse pollResponse = await chatClient.GetResponseAsync(
                [new ChatMessage(ChatRole.User, $"Process refund for order {current.OrderId}")],
                options,
                ct);

            if (pollResponse.ContinuationToken is { } nextToken)
            {
                store.Save(current with
                {
                    ContinuationToken = Encoding.UTF8.GetString(nextToken.ToBytes().Span),
                    PollAttempt = current.PollAttempt + 1
                });
                continue;
            }

            ToolApprovalRequestContent approvalReq = Assert.Single(
                pollResponse.Messages.SelectMany(m => m.Contents).OfType<ToolApprovalRequestContent>());

            string toolName = approvalReq.ToolCall is FunctionCallContent fn ? fn.Name : approvalReq.ToolCall.CallId;
            store.Save(current with
            {
                Status = AgentWorkflowStatus.AwaitingHumanApproval,
                ContinuationToken = null,
                PollAttempt = current.PollAttempt + 1,
                PendingToolCallId = approvalReq.RequestId,
                PendingToolName = toolName
            });
            break;
        }

        // Assert intermediate HITL pause state
        AgentSessionState pausedState = store.GetRequired(ticket.TicketId);
        Assert.Equal(AgentWorkflowStatus.AwaitingHumanApproval, pausedState.Status);
        Assert.Equal(3, pausedState.PollAttempt);
        Assert.Equal("req_refund_01", pausedState.PendingToolCallId);
        Assert.Equal("RefundOrder", pausedState.PendingToolName);

        // Act - Step 3: Resume workflow with external operator decision
        var toolCall = new FunctionCallContent(pausedState.PendingToolCallId!, pausedState.PendingToolName!);
        var approvalReply = new ToolApprovalResponseContent(pausedState.PendingToolCallId!, isApproved, toolCall);

        ChatResponse finalResponse = await chatClient.GetResponseAsync(
            [new ChatMessage(ChatRole.User, [approvalReply])],
            cancellationToken: ct);

        store.Save(pausedState with
        {
            Status = isApproved ? AgentWorkflowStatus.Completed : AgentWorkflowStatus.Rejected,
            PendingToolCallId = null,
            FinalResponse = finalResponse.Text
        });

        // Assert final workflow state
        AgentSessionState completedState = store.GetRequired(ticket.TicketId);
        Assert.Equal(expectedFinalStatus, completedState.Status);
        Assert.Null(completedState.PendingToolCallId);
        Assert.NotNull(completedState.FinalResponse);
        Assert.StartsWith(expectedResponsePrefix, completedState.FinalResponse);
    }
}
