using System.Text.Json.Serialization;

namespace DurableAgent.Console.Contracts;

/// <summary>
/// Compile-time JSON serialization metadata for Native AOT without reflection.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(SupportTicketPayload))]
[JsonSerializable(typeof(PollTicketSessionJob))]
[JsonSerializable(typeof(TicketDecisionResult))]
[JsonSerializable(typeof(AgentSessionState))]
[JsonSerializable(typeof(RefundOrderArgs))]
[JsonSerializable(typeof(ToolApprovalSignal))]
public partial class SupportAgentJsonContext : JsonSerializerContext;
