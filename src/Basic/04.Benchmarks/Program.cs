//dotnet publish src\Basic\04.Benchmarks -c Release -r win-x64 -p:PublishAot = true - o.\publish\bench
// .\publish\bench\04.Benchmarks.exe

using System.Diagnostics;
using WJb;

Console.OutputEncoding = System.Text.Encoding.UTF8;

const int messageCount = 1_000_000;
const int batchSize = 1_000;

Console.WriteLine("=== WJb v2 In-Memory Throughput Benchmark (.NET 11) ===\n");

// 1. Warmup run (JIT / channel stabilization)
await RunBenchmarkAsync(10_000, 500);

// Force clean GC state before measurement
GC.Collect();
GC.WaitForPendingFinalizers();
GC.Collect();

var allocBefore = GC.GetTotalAllocatedBytes(precise: true);
var elapsed = await RunBenchmarkAsync(messageCount, batchSize);
var allocAfter = GC.GetTotalAllocatedBytes(precise: true);

var totalBytes = allocAfter - allocBefore;
var throughput = messageCount / elapsed.TotalSeconds;
var bytesPerOp = (double)totalBytes / messageCount;

Console.WriteLine($"Messages   : {messageCount:N0}");
Console.WriteLine($"Batch Size : {batchSize:N0}");
Console.WriteLine($"Elapsed    : {elapsed.TotalMilliseconds:F2} ms");
Console.WriteLine($"Throughput : {throughput:N0} jobs/sec");
Console.WriteLine($"Allocated  : {totalBytes:N0} bytes ({bytesPerOp:F2} B/op)");

static async Task<TimeSpan> RunBenchmarkAsync(int totalMessages, int chunkSize)
{
    var processed = 0;
    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    await using var host = WJbHost.Create(builder =>
    {
        builder.UseMemoryStorage();
        builder.Map<BenchJob>((BenchJob _) =>
        {
            if (Interlocked.Increment(ref processed) == totalMessages)
                done.TrySetResult();

            return ValueTask.CompletedTask;
        });
    });

    var batch = new BenchJob[chunkSize];
    for (var i = 0; i < chunkSize; i++)
        batch[i] = new BenchJob(i);

    await host.StartAsync();

    var sw = Stopwatch.StartNew();

    var remaining = totalMessages;
    while (remaining > 0)
    {
        var count = Math.Min(chunkSize, remaining);
        await host.EnqueueBatchAsync<BenchJob>(batch.AsMemory(0, count));
        remaining -= count;
    }

    await done.Task;
    sw.Stop();

    await host.StopAsync();
    return sw.Elapsed;
}

public readonly record struct BenchJob(int Id);
