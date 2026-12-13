using System.Diagnostics;
using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var pdfSdk = new InvoicePdfSdk();
var emailSdk = new EmailProviderSdk();

await using var app = WJbApp.Create();

// Step 1: Heavy background work (PDF generation) -> chain next step
app.Map<GenerateInvoiceJob>(async (GenerateInvoiceJob job, CancellationToken ct) =>
{
    Console.WriteLine($"[Worker] Generating PDF invoice #{job.OrderId} for {job.CustomerEmail}...");

    var fileName = await pdfSdk.RenderInvoiceAsync(job.OrderId, ct);
    Console.WriteLine($"[Worker] PDF ready -> {fileName}");

    await app.EnqueueAsync(new SendInvoiceEmailJob(job.CustomerEmail, fileName), ct);
});

// Step 2: Light follow-up work (Email delivery)
app.Map<SendInvoiceEmailJob>(async (SendInvoiceEmailJob job, CancellationToken ct) =>
{
    await emailSdk.SendAttachmentAsync(job.CustomerEmail, job.AttachmentName, ct);
    Console.WriteLine($"[Mailer] Sent '{job.AttachmentName}' to {job.CustomerEmail}");
});

Console.WriteLine("=== Pattern 01: Job Queues ===\n");

var sw = Stopwatch.StartNew();

await app.EnqueueAsync(new GenerateInvoiceJob(1001, "alice@example.com"));
await app.EnqueueAsync(new GenerateInvoiceJob(1002, "bob@example.com"));
await app.EnqueueAsync(new GenerateInvoiceJob(1003, "charlie@example.com"));

sw.Stop();
Console.WriteLine($"[API] 3 jobs enqueued in {sw.Elapsed.TotalMicroseconds:F1} µs (API returned immediately)\n");

await app.RunAsync();

Console.WriteLine("\n=== All queued jobs processed ===");

// ============================================================================
// Job Payloads
// ============================================================================
public readonly record struct GenerateInvoiceJob(int OrderId, string CustomerEmail);
public readonly record struct SendInvoiceEmailJob(string CustomerEmail, string AttachmentName);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class InvoicePdfSdk
{
    public async Task<string> RenderInvoiceAsync(int orderId, CancellationToken ct)
    {
        // TODO: Call your PDF generation SDK here (e.g., QuestPDF, IronPDF, PlayWright)
        await Task.Delay(1, ct);
        return $"invoice-{orderId}.pdf";
    }
}

public sealed class EmailProviderSdk
{
    public async Task SendAttachmentAsync(string to, string fileName, CancellationToken ct)
    {
        // TODO: Call your Email SDK here (e.g., SendGrid, Postmark, Amazon SES, MailKit)
        await Task.Delay(1, ct);
    }
}
