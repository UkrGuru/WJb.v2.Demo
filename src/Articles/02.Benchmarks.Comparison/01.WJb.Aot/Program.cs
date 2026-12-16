using System.Diagnostics;
using System.Threading.Channels;
using WJb;

#if !NATIVE_AOT
using BenchmarkDotNet.Attributes;
using BenchmarkDotNet.Running;
#endif

// Mode 1: External cold-start & peak RAM probe (Start -> 1st Job -> Exit)
if (args.Contains("--cold"))
{
    var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    await using var host = WJbHost.Create(wjb =>
    {
        wjb.Map<WorkItemStruct>((WorkItemStruct _, CancellationToken _) =>
        {
            done.TrySetResult();
            return ValueTask.CompletedTask;
        }, JobDeliveryMode.InMemory);
    });

    await host.StartAsync();
    await host.EnqueueAsync(new WorkItemStruct(1, 42));
    await done.Task;

    double peakRamMb = Process.GetCurrentProcess().PeakWorkingSet64 / 1024.0 / 1024.0;
    Console.WriteLine($"Peak RAM: {peakRamMb:F2} MB");
    return;
}

#if !NATIVE_AOT
// Mode 2: BenchmarkDotNet throughput & allocations (JIT)
BenchmarkRunner.Run<WJbBenchmarks>();

[MemoryDiagnoser]
[MinIterationCount(15), MaxIterationCount(30)]
public class WJbBenchmarks
{
    private const int N = 10_000;
    private static int _done;
    private static TaskCompletionSource _all = new();

    private IWJbHost _host = default!;
    private Channel<WorkItemStruct> _channel = default!;
    private Task _channelConsumer = default!;

    private static void Hit()
    {
        if (Interlocked.Increment(ref _done) == N)
            _all.TrySetResult();
    }

    [GlobalSetup]
    public async Task Setup()
    {
        // 1. Raw System.Threading.Channels baseline
        _channel = Channel.CreateBounded<WorkItemStruct>(new BoundedChannelOptions(32_768)
        {
            SingleReader = true,
            SingleWriter = false
        });
        _channelConsumer = Task.Run(async () =>
        {
            await foreach (var _ in _channel.Reader.ReadAllAsync())
                Hit();
        });

        // 2. WJb v2 Host
        _host = WJbHost.Create(wjb =>
        {
            wjb.Configure(o => o.DefaultChannelCapacity = 32_768);
            wjb.Map<WorkItemStruct>((WorkItemStruct _, CancellationToken _) =>
            {
                Hit();
                return ValueTask.CompletedTask;
            }, JobDeliveryMode.InMemory);
        });
        await _host.StartAsync();
    }

    [IterationSetup]
    public void Reset()
    {
        _done = 0;
        _all = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    [Benchmark(Baseline = true, Description = "Channel<T> (Raw Baseline, 10K)")]
    public async Task RawChannel_OneByOne()
    {
        for (int i = 0; i < N; i++)
            await _channel.Writer.WriteAsync(new WorkItemStruct(i, i * 2));

        await _all.Task;
    }

    [Benchmark(Description = "WJb v2 (OneByOne EnqueueAsync, 10K)")]
    public async Task WJb_OneByOne()
    {
        for (int i = 0; i < N; i++)
            await _host.EnqueueAsync(new WorkItemStruct(i, i * 2));

        await _all.Task;
    }

    [Benchmark(Description = "WJb v2 (Batch EnqueueBatchAsync, 10K)")]
    public async Task WJb_Batch()
    {
        var batch = new WorkItemStruct[N];
        for (int i = 0; i < N; i++)
            batch[i] = new WorkItemStruct(i, i * 2);

        await _host.EnqueueBatchAsync<WorkItemStruct>(batch);
        await _all.Task;
    }

    [GlobalCleanup]
    public async Task Cleanup()
    {
        _channel.Writer.Complete();
        await _channelConsumer;
        await _host.DisposeAsync();
    }
}
#endif

public readonly record struct WorkItemStruct(long Id, int Value);
