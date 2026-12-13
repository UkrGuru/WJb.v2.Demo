using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var sourceSdk = new SourceApiSdk();
var transformSdk = new DataTransformSdk();
var warehouseSdk = new WarehouseSdk();

await using var app = WJbApp.Create();

// Stage 1 (Extract): Pull raw records from external source -> enqueue transform jobs
app.Map<ExtractSourceFeedJob>(async (ExtractSourceFeedJob job, CancellationToken ct) =>
{
    Console.WriteLine($"[Extract] Pulling records from '{job.SourceName}'...");
    var rawRecords = await sourceSdk.FetchRawRecordsAsync(job.SourceName, ct);

    foreach (var raw in rawRecords)
    {
        await app.EnqueueAsync(new TransformRecordJob(raw.RecordId, raw.RawPayload), ct);
    }

    Console.WriteLine($"[Extract] Dispatched {rawRecords.Count} raw records to Transform stage.\n");
});

// Stage 2 (Transform): Validate & normalize payload -> enqueue load job
app.Map<TransformRecordJob>(async (TransformRecordJob job, CancellationToken ct) =>
{
    var cleanRecord = await transformSdk.NormalizeAsync(job.RecordId, job.RawPayload, ct);

    if (cleanRecord is null)
    {
        Console.WriteLine($"[Transform] Skipped malformed record #{job.RecordId}");
        return;
    }

    Console.WriteLine($"[Transform] Normalized record #{cleanRecord.Value.RecordId} -> score={cleanRecord.Value.Score:F2}");
    await app.EnqueueAsync(cleanRecord.Value, ct);
});

// Stage 3 (Load): Persist clean record into analytical warehouse
app.Map<LoadWarehouseJob>(async (LoadWarehouseJob job, CancellationToken ct) =>
{
    await warehouseSdk.InsertAsync(job, ct);
    Console.WriteLine($"[Load] Inserted record #{job.RecordId} ({job.Category}: {job.Score:F2}) into warehouse");
});

Console.WriteLine("=== Pattern 11: ETL Pipelines ===\n");

await app.EnqueueAsync(new ExtractSourceFeedJob("partner-telemetry-feed"));
await app.RunAsync();

Console.WriteLine("\n=== ETL pipeline completed ===");

// ============================================================================
// ETL Stage Payloads
// ============================================================================
public readonly record struct ExtractSourceFeedJob(string SourceName);
public readonly record struct TransformRecordJob(int RecordId, string RawPayload);
public readonly record struct LoadWarehouseJob(int RecordId, string Category, double Score);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class SourceApiSdk
{
    public async Task<IReadOnlyList<(int RecordId, string RawPayload)>> FetchRawRecordsAsync(string source, CancellationToken ct)
    {
        // TODO: Fetch raw records from REST API, Kafka topic, or blob storage
        await Task.Delay(1, ct);
        return
        [
            (101, "sales|94.5"),
            (102, "INVALID_ROW"),
            (103, "retention|88.2"),
            (104, "latency|12.7")
        ];
    }
}

public sealed class DataTransformSdk
{
    public async Task<LoadWarehouseJob?> NormalizeAsync(int recordId, string rawPayload, CancellationToken ct)
    {
        // TODO: Parse, clean, and enrich payload
        await Task.Delay(1, ct);

        var parts = rawPayload.Split('|');
        if (parts.Length != 2 || !double.TryParse(parts[1], System.Globalization.CultureInfo.InvariantCulture, out var score))
        {
            return null;
        }

        return new LoadWarehouseJob(recordId, parts[0].ToUpperInvariant(), score);
    }
}

public sealed class WarehouseSdk
{
    public async Task InsertAsync(LoadWarehouseJob record, CancellationToken ct)
    {
        // TODO: Insert into ClickHouse, Snowflake, BigQuery, or SQL Server columnstore
        await Task.Delay(1, ct);
    }
}
