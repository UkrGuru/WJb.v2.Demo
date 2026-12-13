using System.Diagnostics;
using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var analyticsSdk = new AnalyticsSdk();
var loyaltySdk = new LoyaltySdk();
var webhookSdk = new WebhookSdk();

await using var app = WJbApp.Create();

// Step 1: Domain event fans out into independent typed jobs
app.Map<OrderPlacedEvent>(async (OrderPlacedEvent evt, CancellationToken ct) =>
{
    Console.WriteLine($"[Event] OrderPlaced #{evt.OrderId} | Customer #{evt.CustomerId} | Total: ${evt.TotalAmount:F2}");

    await app.EnqueueAsync(new TrackAnalyticsJob(evt.OrderId, evt.TotalAmount), ct);
    await app.EnqueueAsync(new AwardLoyaltyPointsJob(evt.CustomerId, evt.TotalAmount), ct);
    await app.EnqueueAsync(new DispatchWebhookJob("order.placed", evt.OrderId), ct);
});

// Step 2a: Independent analytics job
app.Map<TrackAnalyticsJob>(async (TrackAnalyticsJob job, CancellationToken ct) =>
{
    await analyticsSdk.TrackPurchaseAsync(job.OrderId, job.TotalAmount, ct);
});

// Step 2b: Independent loyalty job
app.Map<AwardLoyaltyPointsJob>(async (AwardLoyaltyPointsJob job, CancellationToken ct) =>
{
    await loyaltySdk.AwardPointsAsync(job.CustomerId, job.TotalAmount, ct);
});

// Step 2c: Independent webhook job
app.Map<DispatchWebhookJob>(async (DispatchWebhookJob job, CancellationToken ct) =>
{
    await webhookSdk.DispatchAsync(job.EventName, job.EntityId, ct);
});

Console.WriteLine("=== Pattern 02: Event Processing ===\n");

var sw = Stopwatch.StartNew();

await app.EnqueueAsync(new OrderPlacedEvent(OrderId: 501, CustomerId: 88, TotalAmount: 149.90m));
await app.EnqueueAsync(new OrderPlacedEvent(OrderId: 502, CustomerId: 92, TotalAmount: 320.00m));

sw.Stop();
Console.WriteLine($"[Checkout] 2 domain events published in {sw.Elapsed.TotalMicroseconds:F1} µs\n");

await app.RunAsync();

Console.WriteLine("\n=== All domain events and follow-up jobs processed ===");

// ============================================================================
// Event & Follow-Up Job Payloads
// ============================================================================
public readonly record struct OrderPlacedEvent(int OrderId, int CustomerId, decimal TotalAmount);
public readonly record struct TrackAnalyticsJob(int OrderId, decimal TotalAmount);
public readonly record struct AwardLoyaltyPointsJob(int CustomerId, decimal TotalAmount);
public readonly record struct DispatchWebhookJob(string EventName, int EntityId);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class AnalyticsSdk
{
    public async Task TrackPurchaseAsync(int orderId, decimal amount, CancellationToken ct)
    {
        // TODO: Call your Analytics SDK here (e.g., Segment, PostHog, Mixpanel)
        await Task.Delay(1, ct);
        Console.WriteLine($"  -> [Analytics] Recorded sale for Order #{orderId} (${amount:F2})");
    }
}

public sealed class LoyaltySdk
{
    public async Task AwardPointsAsync(int customerId, decimal amount, CancellationToken ct)
    {
        // TODO: Call your Loyalty / CRM SDK here
        var points = (int)(amount * 10);
        await Task.Delay(1, ct);
        Console.WriteLine($"  -> [Loyalty] Awarded {points} pts to Customer #{customerId}");
    }
}

public sealed class WebhookSdk
{
    public async Task DispatchAsync(string eventName, int entityId, CancellationToken ct)
    {
        // TODO: Call your Webhook / HTTP delivery SDK here (e.g., Svix, HttpClient)
        await Task.Delay(1, ct);
        Console.WriteLine($"  -> [Webhook] Dispatched '{eventName}' for #{entityId}");
    }
}
