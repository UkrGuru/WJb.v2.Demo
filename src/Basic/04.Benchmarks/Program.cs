// dotnet publish src\Basic\04.Benchmarks -c Release -r win-x64 -p:PublishAot=true -o .\publish\bench
// .\publish\bench\04.Benchmarks.exe

using System.Diagnostics;
using Microsoft.Data.SqlClient;
using WJb;
using WJb.SqlServer;

Console.OutputEncoding = System.Text.Encoding.UTF8;

Console.WriteLine("=== WJb v2 Workflow & Continuation Benchmark (.NET 11 Native AOT) ===\n");

// -----------------------------------------------------------------------------
// 1. In-Memory 3-Step Workflow Benchmark (100,000 chains = 300,000 steps)
// -----------------------------------------------------------------------------
const int inMemoryChains = 10_000;
const int inMemoryStepsPerChain = 3;
const int totalInMemorySteps = inMemoryChains * inMemoryStepsPerChain;

await RunInMemoryWorkflowAsync(2_000, 200); // Warmup

GC.Collect();
GC.WaitForPendingFinalizers();
GC.Collect();

var memBefore = GC.GetTotalAllocatedBytes(precise: true);
var memElapsed = await RunInMemoryWorkflowAsync(inMemoryChains, 1_000);
var memAfter = GC.GetTotalAllocatedBytes(precise: true);

var memAllocated = memAfter - memBefore;
Console.WriteLine("[1] In-Memory 3-Step Workflow (Order -> Payment -> Ship)");
Console.WriteLine($"    Chains     : {inMemoryChains:N0} ({totalInMemorySteps:N0} total steps)");
Console.WriteLine($"    Elapsed    : {memElapsed.TotalMilliseconds:F2} ms");
Console.WriteLine($"    Throughput : {totalInMemorySteps / memElapsed.TotalSeconds:N0} steps/sec ({inMemoryChains / memElapsed.TotalSeconds:N0} workflows/sec)");
Console.WriteLine($"    Allocated  : {memAllocated:N0} bytes ({(double)memAllocated / totalInMemorySteps:F2} B/step)\n");

// -----------------------------------------------------------------------------
// 2. SQL Server Durable 3-Step Workflow Benchmark (Atomic Continuation Commit)
//    2,000 chains = 6,000 durable steps (4,000 atomic DELETE+INSERT commits)
// -----------------------------------------------------------------------------
var masterConnStr = Environment.GetEnvironmentVariable("WJB_TEST_SQL_CONN")
    ?? "Server=(localdb)\\MSSQLLocalDB2025;Database=master;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5;";

var dbName = $"WJbBench_{Guid.CreateVersion7():N}";
var benchConnStr = new SqlConnectionStringBuilder(masterConnStr) { InitialCatalog = dbName }.ConnectionString;

if (await TryCreateDatabaseAsync(masterConnStr, dbName))
{
    try
    {
        const int sqlChains = 2_000;
        const int sqlStepsPerChain = 3;
        const int totalSqlSteps = sqlChains * sqlStepsPerChain;

        // Warmup (creates schema + warms connection pool & execution plans)
        await RunSqlDurableWorkflowAsync(benchConnStr, 100, 50);

        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();

        var sqlAllocBefore = GC.GetTotalAllocatedBytes(precise: true);
        var sqlElapsed = await RunSqlDurableWorkflowAsync(benchConnStr, sqlChains, 250);
        var sqlAllocAfter = GC.GetTotalAllocatedBytes(precise: true);

        var sqlAllocated = sqlAllocAfter - sqlAllocBefore;
        Console.WriteLine("[2] SQL Server Durable 3-Step Workflow (Atomic Continuation Commit + Set-Based SQL)");
        Console.WriteLine($"    Chains     : {sqlChains:N0} ({totalSqlSteps:N0} durable steps)");
        Console.WriteLine($"    Elapsed    : {sqlElapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"    Throughput : {totalSqlSteps / sqlElapsed.TotalSeconds:N0} durable steps/sec ({sqlChains / sqlElapsed.TotalSeconds:N0} workflows/sec)");
        Console.WriteLine($"    Allocated  : {sqlAllocated:N0} bytes ({(double)sqlAllocated / totalSqlSteps:F2} B/step)");
    }
    finally
    {
        await DropDatabaseAsync(masterConnStr, dbName);
    }
}
else
{
    Console.WriteLine("[2] SQL Server benchmark skipped (LocalDB / SQL Server unavailable).");
}

static async Task<TimeSpan> RunInMemoryWorkflowAsync(int totalChains, int chunkSize)
{
    var completedChains = 0;
    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    await using var host = WJbHost.Create(builder =>
    {
        builder.Configure(o => o.DefaultChannelCapacity = 16_384);
        builder.UseMemoryStorage();

        builder.Map<WfStep1>((WfStep1 s) => new WfStep2(s.Id, s.Amount + 10m));
        builder.Map<WfStep2>((WfStep2 s) => new WfStep3(s.Id, s.Total));
        builder.Map<WfStep3>((WfStep3 _) =>
        {
            if (Interlocked.Increment(ref completedChains) == totalChains)
                done.TrySetResult();
        });
    });

    var batch = new WfStep1[chunkSize];
    for (var i = 0; i < chunkSize; i++)
        batch[i] = new WfStep1(i, 100m);

    await host.StartAsync();

    var sw = Stopwatch.StartNew();

    var remaining = totalChains;
    while (remaining > 0)
    {
        var count = Math.Min(chunkSize, remaining);
        await host.EnqueueBatchAsync<WfStep1>(batch.AsMemory(0, count));
        remaining -= count;
    }

    await done.Task;
    sw.Stop();

    await host.StopAsync();
    return sw.Elapsed;
}

static async Task<TimeSpan> RunSqlDurableWorkflowAsync(string connectionString, int totalChains, int chunkSize)
{
    var completedChains = 0;
    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    await using var host = WJbHost.Create(builder =>
    {
        builder
            .UseDeliveryMode(JobDeliveryMode.Durable)
            .UseSqlServer(connectionString);

        builder.Map<WfStep1>((WfStep1 s) => new WfStep2(s.Id, s.Amount + 10m));
        builder.Map<WfStep2>((WfStep2 s) => new WfStep3(s.Id, s.Total));
        builder.Map<WfStep3>((WfStep3 _) =>
        {
            if (Interlocked.Increment(ref completedChains) == totalChains)
                done.TrySetResult();
        });
    });


    var batch = new WfStep1[chunkSize];
    for (var i = 0; i < chunkSize; i++)
        batch[i] = new WfStep1(i, 100m);

    await host.StartAsync();

    var sw = Stopwatch.StartNew();

    var remaining = totalChains;
    while (remaining > 0)
    {
        var count = Math.Min(chunkSize, remaining);
        await host.EnqueueBatchAsync<WfStep1>(batch.AsMemory(0, count));
        remaining -= count;
    }

    await done.Task;
    sw.Stop();

    await host.StopAsync();
    return sw.Elapsed;
}

static async Task<bool> TryCreateDatabaseAsync(string masterConnStr, string dbName)
{
    try
    {
        await using var conn = new SqlConnection(masterConnStr);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"CREATE DATABASE [{dbName}];";
        await cmd.ExecuteNonQueryAsync();
        return true;
    }
    catch
    {
        return false;
    }
}

static async Task DropDatabaseAsync(string masterConnStr, string dbName)
{
    try
    {
        SqlConnection.ClearAllPools();
        await using var conn = new SqlConnection(masterConnStr);
        await conn.OpenAsync();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = $"""
            IF DB_ID(N'{dbName}') IS NOT NULL
            BEGIN
                ALTER DATABASE [{dbName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
                DROP DATABASE [{dbName}];
            END
            """;
        await cmd.ExecuteNonQueryAsync();
    }
    catch
    {
    }
}

public readonly record struct WfStep1(int Id, decimal Amount);
public readonly record struct WfStep2(int Id, decimal Total);
public readonly record struct WfStep3(int Id, decimal FinalTotal);
