using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Microsoft.Extensions.AI;
using DurableAgent.Console.Contracts;

namespace DurableAgent.Console.Clients;

/// <summary>
/// Crash-safe session store persisting agent state to disk via AOT source-generated JSON
/// with atomic compare-and-swap transitions and expiring approval leases.
/// </summary>
public sealed class FileAgentSessionStore
{
    private static readonly TimeSpan DefaultApprovalLeaseDuration = TimeSpan.FromSeconds(30);

    private readonly string _storageDirectory;
    private readonly Lock _syncLock = new();

    public FileAgentSessionStore(string? storageDirectory = null)
    {
        _storageDirectory = storageDirectory
            ?? Path.Combine(Path.GetTempPath(), "wjb-durable-agent-sessions");
        Directory.CreateDirectory(_storageDirectory);
    }

    public void Save(AgentSessionState state)
    {
        lock (_syncLock)
        {
            WriteAtomicUnsafe(state);
        }
    }

    public AgentSessionState GetRequired(string ticketId)
    {
        lock (_syncLock)
        {
            return ReadRequiredUnsafe(ticketId);
        }
    }

    /// <summary>
    /// Atomically claims an approval lease by transitioning from AwaitingHumanApproval
    /// (or reclaiming an expired ProcessingApproval lease after a worker crash) to ProcessingApproval.
    /// </summary>
    public bool TryTransitionToProcessingApproval(
        string ticketId,
        string toolCallId,
        [NotNullWhen(true)] out AgentSessionState? claimedSession,
        TimeSpan? leaseDuration = null,
        DateTimeOffset? utcNow = null)
    {
        lock (_syncLock)
        {
            AgentSessionState current = ReadRequiredUnsafe(ticketId);
            DateTimeOffset now = utcNow ?? DateTimeOffset.UtcNow;

            if (current.PendingToolCallId != toolCallId)
            {
                claimedSession = null;
                return false;
            }

            bool isFreshPause = current.Status == AgentWorkflowStatus.AwaitingHumanApproval;
            bool isExpiredLease = current.Status == AgentWorkflowStatus.ProcessingApproval
                                  && current.ApprovalLeaseExpiresAtUtc is { } expiresAt
                                  && expiresAt <= now;

            if (!isFreshPause && !isExpiredLease)
            {
                claimedSession = null;
                return false;
            }

            TimeSpan effectiveLease = leaseDuration ?? DefaultApprovalLeaseDuration;
            claimedSession = current with
            {
                Status = AgentWorkflowStatus.ProcessingApproval,
                ApprovalLeaseExpiresAtUtc = now.Add(effectiveLease)
            };

            WriteAtomicUnsafe(claimedSession);
            return true;
        }
    }

    private void WriteAtomicUnsafe(AgentSessionState state)
    {
        string targetPath = GetFilePath(state.TicketId);
        string tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";

        string json = JsonSerializer.Serialize(state, SupportAgentJsonContext.Default.AgentSessionState);
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, targetPath, overwrite: true);
    }

    private AgentSessionState ReadRequiredUnsafe(string ticketId)
    {
        string path = GetFilePath(ticketId);
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"Session '{ticketId}' was not found on disk.");
        }

        string json = File.ReadAllText(path);
        return JsonSerializer.Deserialize(json, SupportAgentJsonContext.Default.AgentSessionState)
            ?? throw new InvalidOperationException($"Failed to deserialize session '{ticketId}'.");
    }

    private string GetFilePath(string ticketId) =>
        Path.Combine(_storageDirectory, $"{ticketId}.json");
}

/// <summary>
/// Deterministic ticket classifier routing between standard support and refund approval flows.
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
/// Per-session isolated IChatClient simulating AllowBackgroundResponses and ToolApprovalRequestContent.
/// </summary>
public sealed class SimulatedBackgroundChatClient : IChatClient
{
    private readonly ConcurrentDictionary<string, int> _sessionPollCounters = new();

    public Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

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

        string sessionKey = options?.ConversationId ?? "default";

        if (options?.AllowBackgroundResponses == true)
        {
            int attempt = _sessionPollCounters.AddOrUpdate(sessionKey, 1, static (_, c) => c + 1);

            if (options.ContinuationToken is null || attempt == 1)
            {
                return Task.FromResult(new ChatResponse
                {
                    ContinuationToken = ResponseContinuationToken.FromBytes("bg_token_step_1"u8.ToArray())
                });
            }

            if (attempt == 2)
            {
                return Task.FromResult(new ChatResponse
                {
                    ContinuationToken = ResponseContinuationToken.FromBytes("bg_token_step_2"u8.ToArray())
                });
            }
        }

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
