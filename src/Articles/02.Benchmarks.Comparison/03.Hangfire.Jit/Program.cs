// dotnet run -c Release

using System.Diagnostics;
using Hangfire;
using Hangfire.MemoryStorage;

const int JobCount = 10_000;

var coldSw = Stopwatch.StartNew();
GlobalConfiguration.Configuration.UseMemoryStorage();

using var server = new BackgroundJobServer(new BackgroundJobServerOptions
{
    SchedulePollingInterval = TimeSpan.FromMilliseconds(1),
    WorkerCount = Environment.ProcessorCount
});

var client = new BackgroundJobClient();
client.Enqueue<HangfireWorkService>(x => x.Process(0, 0));

while (Volatile.Read(ref HangfireWorkService.Completed) == 0)
    await Task.Yield();

coldSw.Stop();
double coldStartMs = coldSw.Elapsed.TotalMilliseconds;

// Замер 10 000 задач
Volatile.Write(ref HangfireWorkService.Completed, 0);
long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
var runSw = Stopwatch.StartNew();

for (int i = 0; i < JobCount; i++)
{
    long id = i;
    int val = i * 2;
    client.Enqueue<HangfireWorkService>(x => x.Process(id, val));
}

while (Volatile.Read(ref HangfireWorkService.Completed) < JobCount)
    await Task.Yield();

runSw.Stop();
long allocAfter = GC.GetTotalAllocatedBytes(precise: true);

double jobsPerSec = JobCount / runSw.Elapsed.TotalSeconds;
double bytesPerOp = (double)(allocAfter - allocBefore) / JobCount;
double ramMb = Process.GetCurrentProcess().WorkingSet64 / 1024.0 / 1024.0;

Console.WriteLine($"[Hangfire] Cold Start + 1st Job : {coldStartMs:F2} ms");
Console.WriteLine($"[Hangfire] 10,000 Jobs Time      : {runSw.Elapsed.TotalMilliseconds:F2} ms ({jobsPerSec:N0} jobs/sec)");
Console.WriteLine($"[Hangfire] Allocated / Job       : {bytesPerOp:F2} B/op");
Console.WriteLine($"[Hangfire] Peak RAM (WorkingSet) : {ramMb:F2} MB");

public sealed class HangfireWorkService
{
    public static int Completed;
    public void Process(long id, int value)
    {
        Interlocked.Increment(ref Completed);
    }
}
