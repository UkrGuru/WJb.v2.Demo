using WJb;
using WJb.SqlServer;

const string connectionString =
    "Server=(localdb)\\MSSQLLocalDB;Database=WJbDemo;Trusted_Connection=True;TrustServerCertificate=True;";

var billingService = new BillingService();

// 1. Configure WJbHost with SQL Server persistence (no RabbitMQ/Redis/Outbox needed)
await using var host = WJbHost.Create(wjb =>
{
    wjb.UseSqlServer(connectionString);

    wjb.Map<GenerateInvoice>(async (GenerateInvoice job, CancellationToken ct) =>
    {
        await billingService.CreatePdfAsync(job.InvoiceId, job.CustomerEmail, ct);
    });
});

// 2. Start durable worker processing with atomic lease fencing & heartbeats
await host.StartAsync();

// 3. Enqueue durable jobs directly into SQL Server
var invoiceId = Guid.NewGuid();
await host.EnqueueAsync(new GenerateInvoice(invoiceId, "billing@enterprise.com"));

await Task.Delay(TimeSpan.FromSeconds(2));
await host.StopAsync();

// --- Strongly-Typed Payload & Application Service ---

public readonly record struct GenerateInvoice(Guid InvoiceId, string CustomerEmail);

public sealed class BillingService
{
    public Task CreatePdfAsync(Guid invoiceId, string email, CancellationToken ct)
    {
        Console.WriteLine($"[WJb.SqlServer] Generated invoice {invoiceId} and sent to {email}");
        return Task.CompletedTask;
    }
}
