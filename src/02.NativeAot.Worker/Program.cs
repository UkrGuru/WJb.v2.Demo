using System.Diagnostics;
using WJb;

var bootTimer = Stopwatch.StartNew();
Console.OutputEncoding = System.Text.Encoding.UTF8;

var processedOrders = 0;
var heartbeats = 0;
var ordersDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var heartbeatDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

await using var host = WJbHost.Create(builder =>
{
    builder.UseMemoryStorage();

    // Periodic scheduled job (AOT-intercepted delegate)
    builder.Schedule(() =>
    {
        var beat = Interlocked.Increment(ref heartbeats);
        Console.WriteLine($"[Schedule] Worker heartbeat #{beat}");
        heartbeatDone.TrySetResult();
    })
    .EverySeconds(1);

    // High-throughput payload handler (AOT-intercepted with generated UTF-8 JSON serializer)
    builder.Map<OrderCreated>((OrderCreated order) =>
    {
        var count = Interlocked.Increment(ref processedOrders);
        Console.WriteLine($"[Map] Processed order #{order.OrderId} (${order.Amount:F2}) [{count}/3]");

        if (count >= 3)
            ordersDone.TrySetResult();

        return ValueTask.CompletedTask;
    });
});

await host.StartAsync();
bootTimer.Stop();

Console.WriteLine($"=== WJb v2 Native AOT Worker (Booted in {bootTimer.Elapsed.TotalMilliseconds:F2} ms) ===\n");

await host.EnqueueAsync(new OrderCreated(1001, 49.90m));
await host.EnqueueAsync(new OrderCreated(1002, 129.00m));
await host.EnqueueAsync(new OrderCreated(1003, 19.50m));

await Task.WhenAll(ordersDone.Task, heartbeatDone.Task).WaitAsync(TimeSpan.FromSeconds(5));
await host.StopAsync();

Console.WriteLine($"\n=== Done: {processedOrders} orders, {heartbeats} heartbeats ===");

public sealed record OrderCreated(int OrderId, decimal Amount);
