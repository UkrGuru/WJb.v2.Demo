using System.Collections.Concurrent;
using Microsoft.Data.SqlClient;
using WJb;
using WJb.SqlServer;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var connectionString = Environment.GetEnvironmentVariable("WJB_SQL_CONNECTION")
    ?? "Server=(localdb)\\mssqllocaldb2025;Database=WJbV2Demo;Trusted_Connection=True;TrustServerCertificate=True;";

// Ensure clean demo table state before each interactive run
await ResetDemoQueueAsync(connectionString);

const int totalJobs = 20;
var processedCount = 0;
var nodeStats = new ConcurrentDictionary<string, int>();
var allDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

IWJbHost CreateClusterNode(string nodeName) => WJbHost.Create(builder =>
{
    builder
        .UseSqlServer(connectionString)
        .UseDeliveryMode(JobDeliveryMode.Durable)
        .Map<InvoiceJob>(async (InvoiceJob job) =>
        {
            await Task.Delay(40); // Simulate I/O work
            nodeStats.AddOrUpdate(nodeName, 1, static (_, count) => count + 1);
            var current = Interlocked.Increment(ref processedCount);

            Console.WriteLine($"[{nodeName}] Processed Invoice #{job.InvoiceId} (${job.Total:F2}) [{current}/{totalJobs}]");

            if (current >= totalJobs)
                allDone.TrySetResult();
        });
});

Console.WriteLine("=== WJb v2 SQL Server Multi-Node Cluster Demo ===\n");

await using var nodeA = CreateClusterNode("Node-A");
await using var nodeB = CreateClusterNode("Node-B");

await nodeA.StartAsync();
await nodeB.StartAsync();

Console.WriteLine($"[Producer] Enqueueing {totalJobs} durable jobs across competing nodes...\n");

// Enqueue in small waves so Node-A and Node-B visibly race for batches
for (var i = 0; i < totalJobs; i++)
{
    var id = 5001 + i;
    await nodeA.EnqueueAsync(new InvoiceJob(id, id * 1.25m));
    if (i % 4 == 3)
        await Task.Delay(60);
}

await allDone.Task.WaitAsync(TimeSpan.FromSeconds(15));

await nodeA.StopAsync();
await nodeB.StopAsync();

Console.WriteLine("\n=== Cluster Summary ===");
foreach (var (node, count) in nodeStats.OrderBy(kv => kv.Key))
{
    Console.WriteLine($"  {node}: {count} jobs");
}

static async Task ResetDemoQueueAsync(string connStr)
{
    await using var conn = new SqlConnection(connStr);
    await conn.OpenAsync();
    await using var cmd = new SqlCommand(
        "IF OBJECT_ID(N'[dbo].[WJb_PayloadQueue]', N'U') IS NOT NULL TRUNCATE TABLE [dbo].[WJb_PayloadQueue];",
        conn);
    await cmd.ExecuteNonQueryAsync();
}


public sealed record InvoiceJob(int InvoiceId, decimal Total);
