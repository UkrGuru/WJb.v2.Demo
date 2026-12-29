using WJb;

var orderService = new OrderService();

// 1. Create WJbHost with unified retry policy & built-in DLQ (replaces BackgroundService + Channel<T>)
await using var host = WJbHost.Create(wjb =>
{
    wjb.Map<ProcessOrder>(async (ProcessOrder job, CancellationToken ct) =>
    {
        await orderService.ProcessAsync(job.OrderId, ct);
    })
    .WithRetry(maxRetries: 3, delay: TimeSpan.FromMilliseconds(200), exponentialBackoff: true);
});

await host.StartAsync();

// 2. Enqueue items via IWJbClient (replaces channel.Writer.WriteAsync)
IWJbClient client = host;
for (int i = 1; i <= 5; i++)
{
    await client.EnqueueAsync(new ProcessOrder(i));
}

await Task.Delay(TimeSpan.FromMilliseconds(300));
await host.StopAsync();

// 3. Built-in DLQ inspection & recovery (impossible with raw Channel<T>)
var failed = await host.Admin.GetFailedAsync<ProcessOrder>();
Console.WriteLine($"[WJb v2] Completed batch. Failed items in DLQ: {failed.Length}");

// --- Payload & Application Service ---

public readonly record struct ProcessOrder(int OrderId);

public sealed class OrderService
{
    public Task ProcessAsync(int orderId, CancellationToken ct)
    {
        Console.WriteLine($"[WJb v2] Processed order #{orderId} on worker thread {Environment.CurrentManagedThreadId}");
        return Task.CompletedTask;
    }
}
