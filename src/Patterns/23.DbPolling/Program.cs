using System.Diagnostics;
using WJb;
using WJb.Patterns.DbPolling;

const int TotalLegacyRows = 8;
const int PollBatchSize = 3;

var stagingTable = new LegacyStagingTable();
var allDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var sw = Stopwatch.StartNew();

// 1. Configure WJbHost with a single-concurrency DB poller and concurrent job workers
IWJbHost? jobs = null;
jobs = WJbHost.Create(wjb =>
{
    // Worker handler: processes individual rows concurrently
    wjb.Map<LegacyTaskJob>(async (LegacyTaskJob job, CancellationToken ct) =>
    {
        // Simulate downstream processing (e.g., syncing ERP invoice to CRM/API)
        await Task.Delay(80, ct);

        stagingTable.MarkCompleted(job.RowId);
        var done = stagingTable.CompletedCount;

        Console.WriteLine(
            $"[{sw.Elapsed.TotalSeconds,5:F2}s] [Worker] Completed Row #{job.RowId:00} ({job.TaskType}) | Progress: {done}/{TotalLegacyRows}");

        if (done == TotalLegacyRows)
        {
            allDone.TrySetResult();
        }
    }, JobDeliveryMode.InMemory);

    // Poller schedule: polls every 1 second; MaxConcurrency(1) prevents overlapping polls
    wjb.Schedule(async (CancellationToken ct) =>
    {
        var claimedRows = stagingTable.ClaimBatch(PollBatchSize);
        if (claimedRows.Length == 0)
        {
            return;
        }

        var batch = claimedRows
            .Select(r => new LegacyTaskJob(r.Id, r.TaskType, r.PayloadJson, r.CreatedAt))
            .ToArray();

        await jobs!.EnqueueBatchAsync<LegacyTaskJob>(batch, ct);

        Console.WriteLine(
            $"[{sw.Elapsed.TotalSeconds,5:F2}s] [Poller] Claimed {batch.Length} rows -> enqueued batch (Remaining pending: {stagingTable.PendingCount})");
    })
    .MaxConcurrency(1)
    .EverySeconds(1);
});

await jobs.StartAsync();

// 2. Simulate legacy ERP inserting rows in two waves
for (var i = 1; i <= 5; i++)
{
    stagingTable.Insert("erp.invoice.sync", $"{{\"invoiceId\":{500 + i}}}");
}
Console.WriteLine($"[{sw.Elapsed.TotalSeconds,5:F2}s] [Legacy ERP] Inserted initial 5 rows into LegacyPendingTasks");

await Task.Delay(1300);

for (var i = 6; i <= TotalLegacyRows; i++)
{
    stagingTable.Insert("erp.stock.adjust", $"{{\"sku\":\"SKU-{i:000}\"}}");
}
Console.WriteLine($"[{sw.Elapsed.TotalSeconds,5:F2}s] [Legacy ERP] Inserted 3 more rows into LegacyPendingTasks");

// Wait until all 8 rows are polled and processed
await allDone.Task.WaitAsync(TimeSpan.FromSeconds(15));

await jobs.StopAsync();
await jobs.DisposeAsync();
