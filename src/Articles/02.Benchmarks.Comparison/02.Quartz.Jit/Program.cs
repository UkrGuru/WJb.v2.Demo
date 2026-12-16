using System.Diagnostics;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Quartz;
using Quartz.Impl;

if (args.Contains("--cold"))
{
    QuartzWorkJob.TargetCount = 1;
    QuartzWorkJob.Reset();

    var scheduler = await new StdSchedulerFactory().GetScheduler();
    await scheduler.Start();

    var job = JobBuilder.Create<QuartzWorkJob>().UsingJobData("id", 1L).Build();
    await scheduler.ScheduleJob(job, TriggerBuilder.Create().StartNow().Build());
    await QuartzWorkJob.AllDone.Task;

    double peakRamMb = Process.GetCurrentProcess().PeakWorkingSet64 / 1024.0 / 1024.0;
    Console.WriteLine($"Peak RAM: {peakRamMb:F2} MB");
    await scheduler.Shutdown();
    return;
}

BenchmarkRunner.Run<QuartzBenchmarks>();

[MemoryDiagnoser]
[MinIterationCount(15), MaxIterationCount(30)]
public class QuartzBenchmarks
{
    private const int N = 10_000;
    private IScheduler _scheduler = default!;

    [GlobalSetup]
    public async Task Setup()
    {
        QuartzWorkJob.TargetCount = N;
        _scheduler = await new StdSchedulerFactory().GetScheduler();
        await _scheduler.Start();
    }

    [IterationSetup]
    public void Reset() => QuartzWorkJob.Reset();

    [Benchmark(Description = "Quartz.NET (RAMJobStore, 10K)")]
    public async Task Quartz_OneByOne()
    {
        for (int i = 0; i < N; i++)
        {
            var job = JobBuilder.Create<QuartzWorkJob>().UsingJobData("id", (long)i).Build();
            await _scheduler.ScheduleJob(job, TriggerBuilder.Create().StartNow().Build());
        }

        await QuartzWorkJob.AllDone.Task;
    }

    [GlobalCleanup]
    public Task Cleanup() => _scheduler.Shutdown();
}

public sealed class QuartzWorkJob : IJob
{
    public static int TargetCount;
    private static int _done;
    public static TaskCompletionSource AllDone = new();

    public static void Reset()
    {
        _done = 0;
        AllDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public Task Execute(IJobExecutionContext context)
    {
        if (Interlocked.Increment(ref _done) == TargetCount)
            AllDone.TrySetResult();

        return Task.CompletedTask;
    }
}
