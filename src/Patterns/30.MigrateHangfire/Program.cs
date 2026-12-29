using WJb;

var emailService = new EmailService();

// 1. Create the WJb host (In-Memory by default; swap to SQL Server with zero handler changes)
await using var host = WJbHost.Create(wjb =>
{
    // 2. Map strongly-typed payload to a handler (bound at compile time via Source Generators)
    wjb.Map<SendReceiptJob>(async (SendReceiptJob job, CancellationToken ct) =>
    {
        await emailService.SendReceiptAsync(job.OrderId, job.Email, ct);
    })
    .WithRetry(maxRetries: 3, delay: TimeSpan.FromSeconds(5), exponentialBackoff: true);
});

await host.StartAsync();

// 3. Enqueue jobs with zero reflection and minimal allocations
var orderId = Guid.NewGuid();
await host.EnqueueAsync(new SendReceiptJob(orderId, "customer@example.com"));

await Task.Delay(TimeSpan.FromMilliseconds(300));
await host.StopAsync();

// Optional: Inspect Dead-Letter Queue (DLQ) for jobs that exhausted all retries
var failed = await host.Admin.GetFailedAsync<SendReceiptJob>();
Console.WriteLine($"Failed jobs in DLQ: {failed.Length}");

// --- Strongly-Typed Payload & Service ---

public readonly record struct SendReceiptJob(Guid OrderId, string Email);

public sealed class EmailService
{
    public Task SendReceiptAsync(Guid orderId, string email, CancellationToken ct)
    {
        Console.WriteLine($"[WJb v2] Sent receipt for order {orderId} to {email}");
        return Task.CompletedTask;
    }
}
