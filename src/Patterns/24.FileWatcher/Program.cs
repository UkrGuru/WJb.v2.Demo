using System.Diagnostics;
using WJb;
using WJb.Patterns.FileWatcher;

const int TotalFiles = 4;

// Prepare isolated temporary watch & archive folders for the demo
var rootDir = Path.Combine(Path.GetTempPath(), $"wjb-filewatcher-{Guid.NewGuid():N}");
var incomingDir = Path.Combine(rootDir, "incoming");
var processedDir = Path.Combine(rootDir, "processed");
Directory.CreateDirectory(incomingDir);
Directory.CreateDirectory(processedDir);

var tracker = new FileIngestionTracker();
var processedCount = 0;
var allDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
var sw = Stopwatch.StartNew();

try
{
    // 1. Initialize WJbHost worker for file ingestion
    await using var jobs = WJbHost.Create(wjb =>
    {
        wjb.Map<FileIngestJob>(async (FileIngestJob job, CancellationToken ct) =>
        {
            // Wait until the external writer closes its file handle
            var ready = await WaitUntilFileReadyAsync(job.FilePath, maxAttempts: 20, ct);
            if (!ready)
            {
                Console.WriteLine($"[{sw.Elapsed.TotalSeconds,5:F2}s] [Warning] File still locked or missing: {job.FileName}");
                return;
            }

            // Read & process the file safely
            var lines = await File.ReadAllLinesAsync(job.FilePath, ct);
            var recordCount = Math.Max(0, lines.Length - 1); // Exclude CSV header

            // Archive processed file
            var archivePath = Path.Combine(processedDir, job.FileName);
            File.Move(job.FilePath, archivePath, overwrite: true);
            tracker.Forget(job.FilePath);

            var done = Interlocked.Increment(ref processedCount);
            Console.WriteLine(
                $"[{sw.Elapsed.TotalSeconds,5:F2}s] [Worker] Imported {job.FileName} ({recordCount} rows) -> archived ({done}/{TotalFiles})");

            if (done == TotalFiles)
            {
                allDone.TrySetResult();
            }
        }, JobDeliveryMode.InMemory);
    });

    await jobs.StartAsync();

    // 2. Start FileSystemWatcher on the incoming folder
    using var watcher = new FileSystemWatcher(incomingDir, "*.csv")
    {
        NotifyFilter = NotifyFilters.FileName | NotifyFilters.CreationTime | NotifyFilters.LastWrite,
        EnableRaisingEvents = true
    };

    void OnFileDetected(object sender, FileSystemEventArgs e)
    {
        if (!tracker.TryTrack(e.FullPath))
        {
            return; // Ignore duplicate OS event
        }

        Console.WriteLine($"[{sw.Elapsed.TotalSeconds,5:F2}s] [Watcher] Detected {e.Name} -> enqueued");
        _ = jobs.EnqueueAsync(new FileIngestJob(e.FullPath, e.Name ?? Path.GetFileName(e.FullPath), DateTimeOffset.UtcNow));
    }

    watcher.Created += OnFileDetected;
    watcher.Renamed += OnFileDetected;

    // 3. Simulate external SFTP/ERP uploads (including a slow multi-chunk file write)
    for (var i = 1; i <= TotalFiles; i++)
    {
        var fileName = $"prices_batch_{i:00}.csv";
        var filePath = Path.Combine(incomingDir, fileName);

        // Hold an exclusive write lock briefly while writing chunks
        await using (var stream = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None))
        await using (var writer = new StreamWriter(stream))
        {
            await writer.WriteLineAsync("Sku,Price,Currency");
            await Task.Delay(60); // Simulate slow upload while file is locked
            for (var row = 1; row <= i * 10; row++)
            {
                await writer.WriteLineAsync($"SKU-{row:000},{19.99m + row},USD");
            }
        }

        await Task.Delay(80);
    }

    await allDone.Task.WaitAsync(TimeSpan.FromSeconds(15));
    await jobs.StopAsync();
}
finally
{
    if (Directory.Exists(rootDir))
    {
        Directory.Delete(rootDir, recursive: true);
    }
}

static async Task<bool> WaitUntilFileReadyAsync(string path, int maxAttempts, CancellationToken ct)
{
    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            await using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            return fs.Length > 0;
        }
        catch (IOException)
        {
            await Task.Delay(25, ct);
        }
    }

    return false;
}
