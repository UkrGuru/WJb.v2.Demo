using System.Diagnostics;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Quartz;

if (args.Contains("--cold"))
{
    QuartzWorkJob.TargetCount = 1;
    QuartzWorkJob.Reset();

    await using var factory = QuartzSchedulerBuilder.Create().Build();
    var scheduler = await factory.GetScheduler();
    await scheduler.Start();

    var job = JobBuilder.Create<QuartzWorkJob>().UsingJobData("id", 1L).Build();
    await scheduler.ScheduleJob(job, TriggerBuilder.Create().StartNow().Build());
    await QuartzWorkJob.AllDone.Task;

    double peakRamMb = Process.GetCurrentProcess().PeakWorkingSet64 / 1024.0 / 1024.0;
    Console.WriteLine($"Peak RAM: {peakRamMb:F2} MB");
    return;
}

BenchmarkRunner.Run<QuartzBenchmarks>();

[MemoryDiagnoser]
[MinIterationCount(15), MaxIterationCount(30)]
public class QuartzBenchmarks
{
    private const int N = 10_000;
    private ISchedulerFactory _factory = default!;
    private IScheduler _scheduler = default!;

    [GlobalSetup]
    public async Task Setup()
    {
        QuartzWorkJob.TargetCount = N;
        _factory = QuartzSchedulerBuilder.Create().Build();
        _scheduler = await _factory.GetScheduler();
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
    public Task Cleanup() => _scheduler.Shutdown().AsTask();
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

    public ValueTask Execute(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        if (Interlocked.Increment(ref _done) == TargetCount)
            AllDone.TrySetResult();

        return ValueTask.CompletedTask;
    }
}
