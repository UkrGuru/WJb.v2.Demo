using System.Collections.Concurrent;
using Microsoft.Extensions.AI;
using WJb.Demo.AI.Contracts;

namespace WJb.Demo.AI.Clients;

/// <summary>
/// Thread-safe in-memory store for persisting durable agent state between job runs.
/// </summary>
public sealed class AgentSessionStore
{
    private readonly ConcurrentDictionary<string, AgentSessionState> _sessions = new();

    public void Save(AgentSessionState state) => _sessions[state.TicketId] = state;

    public AgentSessionState GetRequired(string ticketId) =>
        _sessions.TryGetValue(ticketId, out var state)
            ? state
            : throw new InvalidOperationException($"Session '{ticketId}' was not found.");
}

/// <summary>
/// Deterministic ticket classifier simulating IDecisionClient behavior without external API keys.
/// </summary>
public sealed class SimulatedTicketClassifier
{
    public ValueTask<TicketDecisionResult> ClassifyAsync(
        SupportTicketPayload ticket,
        CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        bool mentionsRefund = ticket.Message.Contains("refund", StringComparison.OrdinalIgnoreCase)
                              || ticket.Message.Contains("charged twice", StringComparison.OrdinalIgnoreCase);

        TicketDecisionResult result = mentionsRefund && ticket.RequestedRefundAmount > 0
            ? new TicketDecisionResult(TicketCategory.BillingRefund, 0.92)
            : new TicketDecisionResult(TicketCategory.GeneralInquiry, 0.08);

        return ValueTask.FromResult(result);
    }
}

/// <summary>
/// Deterministic IChatClient simulating AllowBackgroundResponses and ToolApprovalRequestContent.
/// </summary>
public sealed class SimulatedBackgroundChatClient : IChatClient
{
    private int _pollCounter;

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // 1. Resume after human approval signal was provided in ToolApprovalResponseContent
        ToolApprovalResponseContent? approvalResponse = messages
            .SelectMany(m => m.Contents)
            .OfType<ToolApprovalResponseContent>()
            .FirstOrDefault();

        if (approvalResponse is not null)
        {
            string finalMsg = approvalResponse.Approved
                ? $"Refund approved for call '{approvalResponse.RequestId}'. Funds have been returned."
                : $"Refund rejected for call '{approvalResponse.RequestId}'. Ticket closed without chargeback.";

            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, finalMsg)));
        }

        // 2. Simulate long-running background reasoning with ResponseContinuationToken
        if (options?.AllowBackgroundResponses == true)
        {
            int currentAttempt = Interlocked.Increment(ref _pollCounter);

            if (options.ContinuationToken is null)
            {
                return Task.FromResult(new ChatResponse
                {
                    ContinuationToken = ResponseContinuationToken.FromBytes("bg_token_step_1"u8.ToArray())
                });
            }

            if (currentAttempt == 2)
            {
                return Task.FromResult(new ChatResponse
                {
                    ContinuationToken = ResponseContinuationToken.FromBytes("bg_token_step_2"u8.ToArray())
                });
            }
        }

        // 3. Emit a tool call requiring human approval (HITL pause)
        var argsDict = new Dictionary<string, object?>
        {
            ["orderId"] = "ORD-42",
            ["amount"] = 149.99m,
            ["reason"] = "Duplicate charge confirmed"
        };

        var functionCall = new FunctionCallContent("call_refund_01", "RefundOrder", argsDict);
        var approvalRequest = new ToolApprovalRequestContent("req_refund_01", functionCall);

        return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [approvalRequest])));
    }

    public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Streaming is not used in durable background polling mode.");

    public object? GetService(Type serviceType, object? serviceKey = null) =>
        serviceType.IsInstanceOfType(this) ? this : null;

    public void Dispose()
    {
    }
}
