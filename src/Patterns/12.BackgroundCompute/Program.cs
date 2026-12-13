using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var computeSdk = new ReportRenderSdk();
var storageSdk = new BlobStorageSdk();

// Limit CPU-heavy workers to protect host responsiveness
using var cpuGate = new SemaphoreSlim(initialCount: Math.Max(1, Environment.ProcessorCount / 2));

await using var app = WJbApp.Create();

// Step 1: Execute bounded CPU-intensive rendering -> chain upload step
app.Map<RenderAnalyticsReportJob>(async (RenderAnalyticsReportJob job, CancellationToken ct) =>
{
    await cpuGate.WaitAsync(ct);
    try
    {
        Console.WriteLine($"[Compute] Rendering heavy report #{job.ReportId} ({job.RowsToAggregate:N0} rows)...");
        var artifactPath = await computeSdk.RenderHeavyReportAsync(job.ReportId, job.RowsToAggregate, ct);

        await app.EnqueueAsync(new UploadArtifactJob(job.ReportId, artifactPath), ct);
    }
    finally
    {
        cpuGate.Release();
    }
});

// Step 2: Upload finished artifact to cloud storage
app.Map<UploadArtifactJob>(async (UploadArtifactJob job, CancellationToken ct) =>
{
    var url = await storageSdk.UploadAsync(job.ArtifactPath, ct);
    Console.WriteLine($"[Storage] Report #{job.ReportId} uploaded -> {url}");
});

Console.WriteLine("=== Pattern 12: Background Compute ===\n");

// Queue 4 heavy compute jobs concurrently
for (int id = 1; id <= 4; id++)
{
    await app.EnqueueAsync(new RenderAnalyticsReportJob(ReportId: id, RowsToAggregate: id * 250_000));
}

await app.RunAsync();

Console.WriteLine("\n=== All compute jobs completed ===");

// ============================================================================
// Compute & Storage Payloads
// ============================================================================
public readonly record struct RenderAnalyticsReportJob(int ReportId, int RowsToAggregate);
public readonly record struct UploadArtifactJob(int ReportId, string ArtifactPath);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class ReportRenderSdk
{
    public async Task<string> RenderHeavyReportAsync(int reportId, int rows, CancellationToken ct)
    {
        // TODO: Run CPU-bound work (FFmpeg transcoding, ML.NET inference, SkiaSharp / PDF rendering)
        await Task.Delay(1, ct);
        return $"report-{reportId}-{rows}.parquet";
    }
}

public sealed class BlobStorageSdk
{
    public async Task<string> UploadAsync(string localPath, CancellationToken ct)
    {
        // TODO: Upload to Azure Blob Storage, AWS S3, or Cloudflare R2
        await Task.Delay(1, ct);
        return $"https://example.com{localPath}";
    }
}
