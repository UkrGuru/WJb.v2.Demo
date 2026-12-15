using System.Diagnostics;
using WJb;

public readonly record struct ExportBatchJob(int BatchId, int RowsCount);

internal static class Program
{
    private static async Task Main()
    {
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };

        await using var host = WJbHost.Create(builder =>
        {
            // Compile-time intercepted handler with opt-in IProgress<int>
            builder.Map<ExportBatchJob, int>(async (ExportBatchJob job, IProgress<int>? progress, CancellationToken ct) =>
            {
                if (progress is not null)
                {
                    // Tracked job: report step-by-step progress (25% -> 50% -> 75% -> 100%)
                    for (var step = 1; step <= 4; step++)
                    {
                        await Task.Delay(150, ct);
                        progress.Report(step * 25);
                    }
                }
                else
                {
                    // High-throughput fast path: zero progress overhead
                    await Task.Delay(5, ct);
                }

                return ActionResult.Success();
            });
        });

        await host.StartAsync(cts.Token);

        Console.WriteLine("=== WJb v2 Observability & Progress Demo ===");
        Console.WriteLine($"Process ID : {Environment.ProcessId}");
        Console.WriteLine("Run in another terminal to watch live metrics:");
        Console.WriteLine($"  dotnet-counters monitor -p {Environment.ProcessId} --counters WJb");
        Console.WriteLine();
        Console.WriteLine("Starting in 5 seconds (gives you time to attach dotnet-counters)...");

        await Task.Delay(TimeSpan.FromSeconds(5), cts.Token);

        // 1. Enqueue a single tracked job with live IProgress<int> updates
        Console.WriteLine("[Tracked Job] Enqueuing Batch #1 with IProgress<int>...");
        var progress = new Progress<int>(pct => Console.WriteLine($"  -> [Batch #1] Progress: {pct}%"));
        await host.EnqueueAsync(new ExportBatchJob(BatchId: 1, RowsCount: 10_000), progress, cts.Token);

        // 2. Stream 1,500 fast-path jobs without progress overhead for ~15 seconds
        Console.WriteLine("[Throughput Stream] Streaming 1,500 fast-path jobs (progress = null)...");
        var sw = Stopwatch.StartNew();

        for (var i = 2; i <= 1_501; i++)
        {
            await host.EnqueueAsync(new ExportBatchJob(BatchId: i, RowsCount: 100), cts.Token);

            if (i % 50 == 0)
            {
                await Task.Delay(250, cts.Token);
            }
        }

        // Wait for remaining queued jobs to drain
        await Task.Delay(TimeSpan.FromSeconds(2), cts.Token);
        sw.Stop();

        Console.WriteLine($"Done! Processed 1,501 jobs in {sw.Elapsed.TotalSeconds:F2}s.");
        await host.StopAsync(cts.Token);
    }
}
