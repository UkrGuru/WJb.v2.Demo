using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var erpSdk = new ErpApiSdk();
var crmSdk = new CrmApiSdk();

// Runs out of the box in-memory; plug in WJb.SqlServer for durable multi-node clustering
await using var app = WJbApp.Create();

// Step 1: Domain change triggers external system synchronization chain
app.Map<CustomerUpdatedEvent>(async (CustomerUpdatedEvent evt, CancellationToken ct) =>
{
    Console.WriteLine($"[Outbox] Customer #{evt.CustomerId} ({evt.CompanyName}) updated -> starting sync chain...");

    await app.EnqueueAsync(new SyncErpCustomerJob(evt.CustomerId, evt.CompanyName), ct);
});

// Step 2: Push customer record to ERP -> chain CRM synchronization
app.Map<SyncErpCustomerJob>(async (SyncErpCustomerJob job, CancellationToken ct) =>
{
    var erpExternalId = await erpSdk.UpsertCustomerAsync(job.CustomerId, job.CompanyName, ct);
    Console.WriteLine($"[ERP] Synced Customer #{job.CustomerId} -> ExternalId: {erpExternalId}");

    await app.EnqueueAsync(new SyncCrmContactJob(job.CustomerId, erpExternalId), ct);
});

// Step 3: Link ERP external ID inside CRM
app.Map<SyncCrmContactJob>(async (SyncCrmContactJob job, CancellationToken ct) =>
{
    await crmSdk.LinkErpIdAsync(job.CustomerId, job.ErpExternalId, ct);
    Console.WriteLine($"[CRM] Linked Customer #{job.CustomerId} with {job.ErpExternalId}\n");
});

Console.WriteLine("=== Pattern 20: System Integration ===\n");

await app.EnqueueAsync(new CustomerUpdatedEvent(CustomerId: 301, CompanyName: "Northwind Logistics"));
await app.EnqueueAsync(new CustomerUpdatedEvent(CustomerId: 302, CompanyName: "Contoso Robotics"));

await app.RunAsync();

Console.WriteLine("=== All external systems synchronized ===");

// ============================================================================
// Integration Payloads
// ============================================================================
public readonly record struct CustomerUpdatedEvent(int CustomerId, string CompanyName);
public readonly record struct SyncErpCustomerJob(int CustomerId, string CompanyName);
public readonly record struct SyncCrmContactJob(int CustomerId, string ErpExternalId);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class ErpApiSdk
{
    public async Task<string> UpsertCustomerAsync(int customerId, string companyName, CancellationToken ct)
    {
        // TODO: Call your ERP REST/SOAP SDK here (e.g., SAP, Dynamics 365, NetSuite)
        await Task.Delay(1, ct);
        return $"ERP-{customerId}";
    }
}

public sealed class CrmApiSdk
{
    public async Task LinkErpIdAsync(int customerId, string erpExternalId, CancellationToken ct)
    {
        // TODO: Call your CRM SDK here (e.g., Salesforce, HubSpot, Pipedrive)
        await Task.Delay(1, ct);
    }
}
