using WJb;

var orderService = new OrderService();

// 1. Create WJbApp (built-in high-throughput Channel<T> engine)
await using var app = WJbApp.Create();

// 2. Map payload with automatic retries (replaces BackgroundService loop)
app.Map<ProcessOrder>(async (ProcessOrder job, CancellationToken ct) =>
{
    await orderService.ProcessAsync(job.OrderId, ct);
})
.WithRetry(maxRetries: 3, delay: TimeSpan.FromMilliseconds(200), exponentialBackoff: true);

// 3. Enqueue items (replaces channel.Writer.WriteAsync)
for (int i = 1; i <= 5; i++)
{
    await app.EnqueueAsync(new ProcessOrder(i));
}

// 4. Run workers with graceful shutdown draining
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
await app.RunAsync(cts.Token);

// 5. Built-in DLQ inspection & recovery (impossible with raw Channel<T>)
var failed = await app.Admin.GetFailedAsync<ProcessOrder>();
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
