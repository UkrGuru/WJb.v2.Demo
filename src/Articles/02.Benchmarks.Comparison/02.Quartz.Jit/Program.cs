// dotnet run -c Release

using System.Diagnostics;
using Quartz;
using Quartz.Impl;

const int JobCount = 10_000;

var coldSw = Stopwatch.StartNew();
var scheduler = await new StdSchedulerFactory().GetScheduler();
await scheduler.Start();

var firstJob = JobBuilder.Create<QuartzWorkJob>().UsingJobData("id", 0L).Build();
await scheduler.ScheduleJob(firstJob, TriggerBuilder.Create().StartNow().Build());

while (Volatile.Read(ref QuartzWorkJob.Completed) == 0)
    await Task.Yield();

coldSw.Stop();
double coldStartMs = coldSw.Elapsed.TotalMilliseconds;

// Замер 10 000 задач
Volatile.Write(ref QuartzWorkJob.Completed, 0);
long allocBefore = GC.GetTotalAllocatedBytes(precise: true);
var runSw = Stopwatch.StartNew();

for (int i = 0; i < JobCount; i++)
{
    var job = JobBuilder.Create<QuartzWorkJob>().UsingJobData("id", (long)i).Build();
    await scheduler.ScheduleJob(job, TriggerBuilder.Create().StartNow().Build());
}

while (Volatile.Read(ref QuartzWorkJob.Completed) < JobCount)
    await Task.Yield();

runSw.Stop();
long allocAfter = GC.GetTotalAllocatedBytes(precise: true);

double jobsPerSec = JobCount / runSw.Elapsed.TotalSeconds;
double bytesPerOp = (double)(allocAfter - allocBefore) / JobCount;
double ramMb = Process.GetCurrentProcess().WorkingSet64 / 1024.0 / 1024.0;

Console.WriteLine($"[Quartz.NET] Cold Start + 1st Job : {coldStartMs:F2} ms");
Console.WriteLine($"[Quartz.NET] 10,000 Jobs Time      : {runSw.Elapsed.TotalMilliseconds:F2} ms ({jobsPerSec:N0} jobs/sec)");
Console.WriteLine($"[Quartz.NET] Allocated / Job       : {bytesPerOp:F2} B/op");
Console.WriteLine($"[Quartz.NET] Peak RAM (WorkingSet) : {ramMb:F2} MB");

await scheduler.Shutdown();

public sealed class QuartzWorkJob : IJob
{
    public static int Completed;
    public Task Execute(IJobExecutionContext context)
    {
        Interlocked.Increment(ref Completed);
        return Task.CompletedTask;
    }
}
