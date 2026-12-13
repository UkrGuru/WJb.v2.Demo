using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var probeSdk = new HttpProbeSdk();
var alertSdk = new IncidentAlertSdk();

await using var app = WJbApp.Create();

// Step 1: Probe endpoint -> trigger alert & follow-up check on failure, or resolve if recovered
app.Map<CheckEndpointJob>(async (CheckEndpointJob job, CancellationToken ct) =>
{
    var (isHealthy, latencyMs, statusCode) = await probeSdk.CheckAsync(job.ServiceName, job.Url, job.Attempt, ct);

    if (!isHealthy)
    {
        Console.WriteLine($"[Probe] ALERT: {job.ServiceName} ({job.Url}) returned HTTP {statusCode} ({latencyMs} ms) [Attempt #{job.Attempt}]");

        await app.EnqueueAsync(new SendIncidentAlertJob(job.ServiceName, job.Url, statusCode), ct);

        // Schedule immediate follow-up verification probe
        if (job.Attempt < 2)
        {
            await app.EnqueueAsync(job with { Attempt = job.Attempt + 1 }, ct);
        }

        return;
    }

    Console.WriteLine($"[Probe] OK: {job.ServiceName} ({job.Url}) -> HTTP {statusCode} ({latencyMs} ms)");

    if (job.Attempt > 1)
    {
        await app.EnqueueAsync(new ResolveIncidentJob(job.ServiceName), ct);
    }
});

// Step 2a: Dispatch on-call incident alert
app.Map<SendIncidentAlertJob>(async (SendIncidentAlertJob job, CancellationToken ct) =>
{
    await alertSdk.TriggerAlertAsync(job.ServiceName, $"HTTP {job.StatusCode} on {job.Url}", ct);
});

// Step 2b: Auto-resolve incident once follow-up probe succeeds
app.Map<ResolveIncidentJob>(async (ResolveIncidentJob job, CancellationToken ct) =>
{
    await alertSdk.ResolveAsync(job.ServiceName, ct);
});

Console.WriteLine("=== Pattern 21: API & Website Monitoring ===\n");

await app.EnqueueAsync(new CheckEndpointJob("Auth API", "https://example.com", Attempt: 1));
await app.EnqueueAsync(new CheckEndpointJob("Payments Gateway", "https://example.com", Attempt: 1));

await app.RunAsync();

Console.WriteLine("\n=== Monitoring cycle completed ===");

// ============================================================================
// Monitoring Payloads
// ============================================================================
public readonly record struct CheckEndpointJob(string ServiceName, string Url, int Attempt);
public readonly record struct SendIncidentAlertJob(string ServiceName, string Url, int StatusCode);
public readonly record struct ResolveIncidentJob(string ServiceName);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class HttpProbeSdk
{
    public async Task<(bool IsHealthy, int LatencyMs, int StatusCode)> CheckAsync(
        string serviceName, string url, int attempt, CancellationToken ct)
    {
        // TODO: Use HttpClient / IHttpClientFactory to probe endpoint & SSL expiry
        await Task.Delay(1, ct);

        // Simulate a transient 503 outage on Payments Gateway during attempt #1
        if (serviceName == "Payments Gateway" && attempt == 1)
        {
            return (IsHealthy: false, LatencyMs: 480, StatusCode: 503);
        }

        return (IsHealthy: true, LatencyMs: 18, StatusCode: 200);
    }
}

public sealed class IncidentAlertSdk
{
    public async Task TriggerAlertAsync(string serviceName, string reason, CancellationToken ct)
    {
        // TODO: Call PagerDuty, Opsgenie, Slack, or Telegram Bot SDK here
        await Task.Delay(1, ct);
        Console.WriteLine($"  -> [Incident] Paged on-call engineer for '{serviceName}': {reason}");
    }

    public async Task ResolveAsync(string serviceName, CancellationToken ct)
    {
        // TODO: Resolve active incident in PagerDuty / Opsgenie / Slack
        await Task.Delay(1, ct);
        Console.WriteLine($"  -> [Incident] Resolved alert for '{serviceName}' (service recovered)");
    }
}
