using System.Diagnostics;
using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

var feedSdk = new CatalogFeedSdk();
var catalogDbSdk = new CatalogDatabaseSdk();
var cacheSdk = new DistributedCacheSdk();

int processedCount = 0;

await using var app = WJbApp.Create();

// Step 1: Read external CSV/ERP feed and fan out individual product upsert jobs
app.Map<ImportCatalogBatchJob>(async (ImportCatalogBatchJob batch, CancellationToken ct) =>
{
    Console.WriteLine($"[Batch #{batch.BatchId}] Reading {batch.ItemCount} items from supplier feed...");

    var items = await feedSdk.ReadItemsAsync(batch.ItemCount, ct);

    foreach (var item in items)
    {
        await app.EnqueueAsync(new UpsertProductJob(item.Sku, item.Price), ct);
    }

    Console.WriteLine($"[Batch #{batch.BatchId}] Enqueued {items.Count} product upsert jobs.\n");
});

// Step 2: Upsert product in database -> chain cache invalidation
app.Map<UpsertProductJob>(async (UpsertProductJob job, CancellationToken ct) =>
{
    await catalogDbSdk.UpsertAsync(job.Sku, job.Price, ct);
    Interlocked.Increment(ref processedCount);

    await app.EnqueueAsync(new InvalidateProductCacheJob(job.Sku), ct);
});

// Step 3: Invalidate CDN / Redis cache key
app.Map<InvalidateProductCacheJob>(async (InvalidateProductCacheJob job, CancellationToken ct) =>
{
    await cacheSdk.EvictAsync($"product:{job.Sku}", ct);
});

Console.WriteLine("=== Pattern 10: Bulk Processing ===\n");

var sw = Stopwatch.StartNew();

await app.EnqueueAsync(new ImportCatalogBatchJob(BatchId: 1, ItemCount: 1_000));
await app.RunAsync();

sw.Stop();
Console.WriteLine($"[Summary] Processed {processedCount} products + cache invalidations in {sw.Elapsed.TotalMilliseconds:F2} ms");
Console.WriteLine("\n=== Bulk processing completed ===");

// ============================================================================
// Bulk Job Payloads
// ============================================================================
public readonly record struct ImportCatalogBatchJob(int BatchId, int ItemCount);
public readonly record struct UpsertProductJob(string Sku, decimal Price);
public readonly record struct InvalidateProductCacheJob(string Sku);

// ============================================================================
// External SDK Skeletons (Plug in your real SDK calls here)
// ============================================================================
public sealed class CatalogFeedSdk
{
    public async Task<IReadOnlyList<UpsertProductJob>> ReadItemsAsync(int count, CancellationToken ct)
    {
        // TODO: Read from CSV stream, S3 bucket, or supplier REST API
        await Task.Delay(1, ct);

        var list = new List<UpsertProductJob>(count);
        for (int i = 1; i <= count; i++)
        {
            list.Add(new UpsertProductJob($"SKU-{i:D5}", 19.99m + (i % 50)));
        }

        return list;
    }
}

public sealed class CatalogDatabaseSdk
{
    public async Task UpsertAsync(string sku, decimal price, CancellationToken ct)
    {
        // TODO: Execute database upsert via Dapper, EF Core, or SqlCommand
        await Task.CompletedTask;
    }
}

public sealed class DistributedCacheSdk
{
    public async Task EvictAsync(string cacheKey, CancellationToken ct)
    {
        // TODO: Call your Redis / HybridCache SDK here
        await Task.CompletedTask;
    }
}
