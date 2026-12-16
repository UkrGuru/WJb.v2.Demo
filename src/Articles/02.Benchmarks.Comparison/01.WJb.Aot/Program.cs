//dotnet publish -c Release -r win-x64 -o ./publish
//./publish/01.WJb.Aot.exe

using System.Diagnostics;
using WJb;

const int JobCount = 10_000;
var batch = new WorkItemStruct[JobCount];
for (int i = 0; i < JobCount; i++)
    batch[i] = new WorkItemStruct(i, i * 2);

var coldSw = Stopwatch.StartNew();
var firstDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
int completed = 0;

await using var host = WJbHost.Create(wjb =>
{
    wjb.Configure(opt => opt.DefaultChannelCapacity = 32_768);
    wjb.Map<WorkItemStruct>((WorkItemStruct item, CancellationToken _) =>
    {
        if (Interlocked.Increment(ref completed) == 1)
            firstDone.TrySetResult();

        return ValueTask.CompletedTask;
    }, JobDeliveryMode.InMemory);
});

await host.StartAsync();
await host.EnqueueAsync(new WorkItemStruct(0, 0));
await firstDone.Task;
coldSw.Stop();

double coldStartMs = coldSw.Elapsed.TotalMilliseconds;

// Reset counter and measure pure throughput on 10,000 jobs
Volatile.Write(ref completed, 0);
long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
var runSw = Stopwatch.StartNew();

await host.EnqueueBatchAsync<WorkItemStruct>(batch);
while (Volatile.Read(ref completed) < JobCount)
    await Task.Yield();

runSw.Stop();
long allocAfter = GC.GetTotalAllocatedBytes(precise: true);

double jobsPerSec = JobCount / runSw.Elapsed.TotalSeconds;
double bytesPerOp = (double)(allocAfter - allocBefore) / JobCount;
double ramMb = Process.GetCurrentProcess().WorkingSet64 / 1024.0 / 1024.0;

Console.WriteLine($"[WJb v2] Cold Start + 1st Job : {coldStartMs:F2} ms");
Console.WriteLine($"[WJb v2] 10,000 Jobs Time      : {runSw.Elapsed.TotalMilliseconds:F2} ms ({jobsPerSec:N0} jobs/sec)");
Console.WriteLine($"[WJb v2] Allocated / Job       : {bytesPerOp:F2} B/op");
Console.WriteLine($"[WJb v2] Peak RAM (WorkingSet) : {ramMb:F2} MB");

public readonly record struct WorkItemStruct(long Id, int Value);
