using System.Collections.Concurrent;
using System.Text.Json.Serialization;

namespace WJb.Patterns.WebhookGateway;

// Strongly-typed job payload enqueued from the HTTP webhook endpoint
public readonly record struct IncomingWebhookJob(
    string EventId,
    string Provider,
    string EventType,
    string RawPayload,
    DateTimeOffset ReceivedAt);

// Native AOT source-generated JSON context (zero reflection)
[JsonSerializable(typeof(WebhookRequestDto))]
[JsonSerializable(typeof(WebhookAcceptedResponse))]
public partial class WebhookJsonContext : JsonSerializerContext;

public sealed record WebhookRequestDto(
    string EventId,
    string EventType,
    string Data);

public sealed record WebhookAcceptedResponse(
    string Status,
    string EventId);

// Simple idempotency store to prevent duplicate webhook processing
public sealed class ProcessedWebhookStore
{
    private readonly ConcurrentDictionary<string, DateTimeOffset> _processed = new();

    public bool TryBegin(string eventId) =>
        _processed.TryAdd(eventId, DateTimeOffset.UtcNow);
}
