using WJb;

var cleanupService = new CleanupService();

// 1. Configure WJbHost with fluent recurring schedules (zero IJob boilerplate)
await using var host = WJbHost.Create(wjb =>
{
    // Cron schedule (runs at the top of every hour, single instance at a time)
    wjb.Schedule(async (CancellationToken ct) =>
    {
        await cleanupService.PurgeExpiredTokensAsync(ct);
    })
    .MaxConcurrency(1)
    .WithRetry(maxRetries: 2, delay: TimeSpan.FromSeconds(10))
    .Cron("0 * * * *");

    // Fixed-interval schedule (runs every 5 seconds for quick demo verification)
    wjb.Schedule(async (CancellationToken ct) =>
    {
        await cleanupService.PingHealthAsync(ct);
    })
    .MaxConcurrency(1)
    .EverySeconds(5);
});

// 2. Start the scheduler and worker loop
await host.StartAsync();

await Task.Delay(TimeSpan.FromSeconds(6));
await host.StopAsync();

// --- Application Service ---

public sealed class CleanupService
{
    public Task PurgeExpiredTokensAsync(CancellationToken ct)
    {
        Console.WriteLine($"[WJb v2] Purged expired tokens at {DateTimeOffset.UtcNow:HH:mm:ss}");
        return Task.CompletedTask;
    }

    public Task PingHealthAsync(CancellationToken ct)
    {
        Console.WriteLine($"[WJb v2] Heartbeat OK at {DateTimeOffset.UtcNow:HH:mm:ss}");
        return Task.CompletedTask;
    }
}
