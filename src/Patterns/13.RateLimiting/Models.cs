namespace WJb.Patterns.RateLimiting;

// Strongly-typed job payload representing an outbound third-party API call
public readonly record struct ExternalApiRequestJob(
    int RequestId,
    string Endpoint,
    string Payload,
    DateTimeOffset EnqueuedAt);
