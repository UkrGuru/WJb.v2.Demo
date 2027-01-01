namespace DurableAgent.Console.Contracts;

/// <summary>
/// Ticket categories evaluated by the classifier.
/// </summary>
public enum TicketCategory
{
    GeneralInquiry = 0,
    TechnicalSupport = 1,
    BillingRefund = 2
}

/// <summary>
/// Current lifecycle state of a durable AI agent workflow.
/// </summary>
public enum AgentWorkflowStatus
{
    PendingClassification = 0,
    PollingBackgroundModel = 1,
    AwaitingHumanApproval = 2,
    ProcessingApproval = 3,
    Completed = 4,
    Rejected = 5
}

/// <summary>
/// Input payload for starting the support ticket workflow.
/// </summary>
public sealed record SupportTicketPayload(
    string TicketId,
    string CustomerId,
    string OrderId,
    string Message,
    decimal RequestedRefundAmount);

/// <summary>
/// Lightweight job payload for scheduling the next background poll iteration.
/// </summary>
public sealed record PollTicketSessionJob(string TicketId);

/// <summary>
/// Strongly typed decision output populated by the ticket classifier.
/// </summary>
public sealed record TicketDecisionResult(
    TicketCategory Category,
    double RefundProbability);

/// <summary>
/// Durable state persisted across background polling iterations, HITL pauses, and approval leases.
/// </summary>
public sealed record AgentSessionState(
    string TicketId,
    string OrderId,
    decimal Amount,
    AgentWorkflowStatus Status,
    string? ContinuationToken,
    int PollAttempt,
    string? PendingToolCallId,
    string? PendingToolName,
    string? FinalResponse,
    DateTimeOffset? ApprovalLeaseExpiresAtUtc = null);

/// <summary>
/// Tool input contract for AOT-compatible AIFunction binding.
/// </summary>
public sealed record RefundOrderArgs(
    string OrderId,
    decimal Amount,
    string Reason);

/// <summary>
/// External signal payload used to resume a paused workflow after operator approval.
/// </summary>
public sealed record ToolApprovalSignal(
    string TicketId,
    string ToolCallId,
    bool IsApproved,
    string? ReviewerNote);
