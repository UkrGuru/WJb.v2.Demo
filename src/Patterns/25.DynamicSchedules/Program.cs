using System.Diagnostics;
using WJb;
using WJb.Patterns.DynamicSchedules;

var scheduleStore = new TenantScheduleStore();
var sw = Stopwatch.StartNew();
var now = DateTimeOffset.UtcNow;

// 1. Seed initial dynamic tenant schedules in DB
scheduleStore.Upsert("tenant-alpha", "BillingSync", intervalSeconds: 1, firstRunUtc: now.AddSeconds(1));
scheduleStore.Upsert("tenant-beta", "AnalyticsExport", intervalSeconds: 2, firstRunUtc: now.AddSeconds(1));

// 2. Configure WJbHost with a 1-second master ticker and concurrent tenant workers
IWJbHost? jobs = null;
jobs = WJbHost.Create(wjb =>
{
    wjb.Map<TenantSyncJob>(async (TenantSyncJob job, CancellationToken ct) =>
    {
        await Task.Delay(40, ct);
        Console.WriteLine(
            $"[{sw.Elapsed.TotalSeconds,5:F2}s] [Worker] {job.TenantId,-13} -> {job.JobType} (every {job.IntervalSeconds}s)");
    }, JobDeliveryMode.InMemory);

    // Master ticker checks DB every second for due tenant schedules
    wjb.Schedule(async (CancellationToken ct) =>
    {
        var dueJobs = scheduleStore.ClaimDueSchedules(DateTimeOffset.UtcNow);
        if (dueJobs.Length == 0)
        {
            return;
        }

        await jobs!.EnqueueBatchAsync<TenantSyncJob>(dueJobs, ct);
    })
    .MaxConcurrency(1)
    .EverySeconds(1);
});

await jobs.StartAsync();
Console.WriteLine($"[{sw.Elapsed.TotalSeconds,5:F2}s] [Config] Loaded tenant-alpha (1s) and tenant-beta (2s)");

// 3. Simulate runtime schedule mutations without restarting WJbHost
await Task.Delay(2300);
scheduleStore.SetEnabled("tenant-alpha", isEnabled: false);
scheduleStore.Upsert("tenant-gamma", "InventoryDigest", intervalSeconds: 1, firstRunUtc: DateTimeOffset.UtcNow.AddSeconds(1));
Console.WriteLine($"[{sw.Elapsed.TotalSeconds,5:F2}s] [Config] Paused tenant-alpha | Added tenant-gamma (1s)");

await Task.Delay(2200);

await jobs.StopAsync();
await jobs.DisposeAsync();
