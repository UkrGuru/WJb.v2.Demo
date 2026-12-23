using System.Diagnostics;
using Microsoft.Data.SqlClient;
using WJb;
using WJb.SqlServer;

// Connection string (defaults to LocalDB; override via WJB_SQL_CONN env var)
var masterConnStr = Environment.GetEnvironmentVariable("WJB_SQL_CONN")
    ?? "Server=(localdb)\\MSSQLLocalDB2025;Database=master;Integrated Security=True;TrustServerCertificate=True;Connect Timeout=5;";

var dbName = $"WJbArticle03_{Guid.CreateVersion7():N}";
var dbConnStr = new SqlConnectionStringBuilder(masterConnStr) { InitialCatalog = dbName }.ConnectionString;

await CreateDatabaseAsync(masterConnStr, dbName);

try
{
    const int totalOrders = 1_000; // 1,000 workflows = 4,000 durable steps (1 -> 1 -> 2 fan-out)
    var completedReceipts = 0;
    var reservedStocks = 0;
    var remainingLeafSteps = 2; // 2 leaf branches for the warmup order
    var allDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    await using var host = WJbHost.Create(builder =>
    {
        builder
            .UseDeliveryMode(JobDeliveryMode.Durable)
            .UseSqlServer(dbConnStr);

        // Step 1: Validate order -> atomically transition to PaymentCharged
        builder.Map<OrderPlaced>((OrderPlaced cmd) =>
            new PaymentCharged(cmd.OrderId, cmd.Amount));

        // Step 2: Charge payment -> atomically fan-out to 2 parallel branches
        builder.Map<PaymentCharged>((PaymentCharged cmd) =>
            (new InventoryReserved(cmd.OrderId), new ReceiptSent(cmd.OrderId, cmd.Amount)));

        // Step 3a: Reserve stock
        builder.Map<InventoryReserved>((InventoryReserved _) =>
        {
            Interlocked.Increment(ref reservedStocks);
            if (Interlocked.Decrement(ref remainingLeafSteps) == 0)
                allDone.TrySetResult();
        });

        // Step 3b: Send receipt
        builder.Map<ReceiptSent>((ReceiptSent _) =>
        {
            Interlocked.Increment(ref completedReceipts);
            if (Interlocked.Decrement(ref remainingLeafSteps) == 0)
                allDone.TrySetResult();
        });
    });

    await host.StartAsync();

    // Warmup single workflow so schema & execution plans are ready
    await host.EnqueueAsync(new OrderPlaced(0, 10m));
    await allDone.Task;

    // Reset counters and completion signal for the main benchmark run
    Interlocked.Exchange(ref completedReceipts, 0);
    Interlocked.Exchange(ref reservedStocks, 0);
    Interlocked.Exchange(ref remainingLeafSteps, totalOrders * 2);
    allDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    // Measure 1,000 durable 4-step fan-out workflows
    const int batchSize = 250;
    var batch = new OrderPlaced[batchSize];
    var sw = Stopwatch.StartNew();

    for (var offset = 0; offset < totalOrders; offset += batchSize)
    {
        var count = Math.Min(batchSize, totalOrders - offset);
        for (var i = 0; i < count; i++)
            batch[i] = new OrderPlaced(offset + i + 1, 99.00m);

        await host.EnqueueBatchAsync<OrderPlaced>(batch.AsMemory(0, count));
    }

    await allDone.Task;
    await host.StopAsync();
    sw.Stop();

    const int totalSteps = totalOrders * 4;
    Console.WriteLine($"Workflows completed : {totalOrders:N0} ({totalSteps:N0} durable steps)");
    Console.WriteLine($"Stock reservations  : {reservedStocks:N0}");
    Console.WriteLine($"Receipts sent       : {completedReceipts:N0}");
    Console.WriteLine($"Elapsed             : {sw.Elapsed.TotalMilliseconds:F2} ms");
    Console.WriteLine($"Throughput          : {totalSteps / sw.Elapsed.TotalSeconds:N0} durable steps/sec ({totalOrders / sw.Elapsed.TotalSeconds:N0} workflows/sec)");
}
finally
{
    await DropDatabaseAsync(masterConnStr, dbName);
}

static async Task CreateDatabaseAsync(string masterConnStr, string dbName)
{
    await using var conn = new SqlConnection(masterConnStr);
    await conn.OpenAsync();
    await using var cmd = conn.CreateCommand();
    cmd.CommandText = $"CREATE DATABASE [{dbName}];";
    await cmd.ExecuteNonQueryAsync();
}

static async Task DropDatabaseAsync(string masterConnStr, string dbName)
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

public readonly record struct OrderPlaced(int OrderId, decimal Amount);
public readonly record struct PaymentCharged(int OrderId, decimal Amount);
public readonly record struct InventoryReserved(int OrderId);
public readonly record struct ReceiptSent(int OrderId, decimal Amount);
