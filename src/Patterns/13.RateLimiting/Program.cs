using System.Diagnostics;
using WJb;
using System.Threading.RateLimiting;
using WJb.Patterns.RateLimiting;

const int MaxRequestsPerSecond = 3;
const int TotalJobs = 10;

// 1. Configure a Token Bucket rate limiter (3 requests/sec, burst capacity = 3)
await using var limiter = new TokenBucketRateLimiter(new TokenBucketRateLimiterOptions
{
    TokenLimit = MaxRequestsPerSecond,
    TokensPerPeriod = MaxRequestsPerSecond,
    ReplenishmentPeriod = TimeSpan.FromSeconds(1),
    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
    QueueLimit = 100,
    AutoReplenishment = true
});

var completedCount = 0;
var allDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var sw = Stopwatch.StartNew();

// 2. Initialize WJbHost with a rate-limited payload handler
await using var jobs = WJbHost.Create(wjb =>
{
    wjb.Map<ExternalApiRequestJob>(async (ExternalApiRequestJob job, CancellationToken ct) =>
    {
        // Wait asynchronously for an available rate-limit token
        using var lease = await limiter.AcquireAsync(permitCount: 1, ct);
        if (!lease.IsAcquired)
        {
            Console.WriteLine($"[Throttled] Rate limit queue full for request #{job.RequestId}");
            return;
        }

        // Simulate outbound HTTP call to rate-limited external API
        await Task.Delay(30, ct);

        var done = Interlocked.Increment(ref completedCount);
        Console.WriteLine(
            $"[{sw.Elapsed.TotalSeconds,5:F2}s] Executed #{job.RequestId:00} -> {job.Endpoint} ({done}/{TotalJobs})");

        if (done == TotalJobs)
        {
            allDone.TrySetResult();
        }
    }, JobDeliveryMode.InMemory);
});

await jobs.StartAsync();

// 3. Enqueue a sudden burst of 10 jobs at once
var batch = Enumerable.Range(1, TotalJobs)
    .Select(i => new ExternalApiRequestJob(
        RequestId: i,
        Endpoint: "/v1/crm/contacts/sync",
        Payload: $"{{\"contactId\":{1000 + i}}}",
        EnqueuedAt: DateTimeOffset.UtcNow))
    .ToArray();

await jobs.EnqueueBatchAsync<ExternalApiRequestJob>(batch);
Console.WriteLine($"[{sw.Elapsed.TotalSeconds,5:F2}s] Enqueued burst of {TotalJobs} jobs (limit: {MaxRequestsPerSecond} req/sec)");

// Wait until all throttled jobs finish (~2.3s for 10 jobs at 3 req/sec)
await allDone.Task.WaitAsync(TimeSpan.FromSeconds(15));

await jobs.StopAsync();
