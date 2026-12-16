using System.Diagnostics;
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
using Hangfire;
using Hangfire.MemoryStorage;

if (args.Contains("--cold"))
{
    HangfireWorkService.TargetCount = 1;
    HangfireWorkService.Reset();

    GlobalConfiguration.Configuration.UseMemoryStorage();
    using var server = new BackgroundJobServer();
    var client = new BackgroundJobClient();

    client.Enqueue<HangfireWorkService>(x => x.Process(1, 42));
    await HangfireWorkService.AllDone.Task;

    double peakRamMb = Process.GetCurrentProcess().PeakWorkingSet64 / 1024.0 / 1024.0;
    Console.WriteLine($"Peak RAM: {peakRamMb:F2} MB");
    return;
}

BenchmarkRunner.Run<HangfireBenchmarks>();

[MemoryDiagnoser]
[MinIterationCount(15), MaxIterationCount(30)]
public class HangfireBenchmarks
{
    private const int N = 10_000;
    private BackgroundJobServer _server = default!;
    private BackgroundJobClient _client = default!;

    [GlobalSetup]
    public void Setup()
    {
        HangfireWorkService.TargetCount = N;
        GlobalConfiguration.Configuration.UseMemoryStorage();
        _server = new BackgroundJobServer();
        _client = new BackgroundJobClient();
    }

    [IterationSetup]
    public void Reset() => HangfireWorkService.Reset();

    [Benchmark(Description = "Hangfire (MemoryStorage, 10K)")]
    public async Task Hangfire_OneByOne()
    {
        for (int i = 0; i < N; i++)
        {
            long id = i;
            int val = i * 2;
            _client.Enqueue<HangfireWorkService>(x => x.Process(id, val));
        }

        await HangfireWorkService.AllDone.Task;
    }

    [GlobalCleanup]
    public void Cleanup() => _server.Dispose();
}

public sealed class HangfireWorkService
{
    public static int TargetCount;
    private static int _done;
    public static TaskCompletionSource AllDone = new();

    public static void Reset()
    {
        _done = 0;
        AllDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public void Process(long id, int value)
    {
        if (Interlocked.Increment(ref _done) == TargetCount)
            AllDone.TrySetResult();
    }
}
