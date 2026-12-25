using WJb;

// 1. Create the WJb engine (In-Memory by default; swap to SQL Server with zero handler changes)
await using var app = WJbApp.Create();

var emailService = new EmailService();

// 2. Map strongly-typed payload to a handler (bound at compile time via Source Generators)
app.Map<SendReceiptJob>(async (SendReceiptJob job, CancellationToken ct) =>
{
    await emailService.SendReceiptAsync(job.OrderId, job.Email, ct);
})
.WithRetry(maxRetries: 3, delay: TimeSpan.FromSeconds(5), exponentialBackoff: true);

// 3. Enqueue jobs with zero reflection and minimal allocations
var orderId = Guid.NewGuid();
await app.EnqueueAsync(new SendReceiptJob(orderId, "customer@example.com"));

// 4. Run the background worker loop (stops gracefully on Ctrl+C / cancellation)
using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
await app.RunAsync(cts.Token);

// Optional: Inspect Dead-Letter Queue (DLQ) for jobs that exhausted all retries
var failed = await app.Admin.GetFailedAsync<SendReceiptJob>();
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
