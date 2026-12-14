using System.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using WJb;

var startTimestamp = Stopwatch.GetTimestamp();

// 1. Configure standard DI container (no assembly scanning)
var services = new ServiceCollection();
services.AddSingleton<IEmailSender, ConsoleEmailSender>();
services.AddSingleton<AppMetrics>();

await using var serviceProvider = services.BuildServiceProvider();

// 2. Configure WJb host — WJb.Generators intercepts .Map<T>() and .Schedule<T>() at compile time
var allJobsDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
const int ExpectedJobs = 3;

await using var host = WJbHost.Create(wjb =>
{
    wjb.UseServices(serviceProvider);

    // Intercepted by WJbInterceptors.Intercept_Map_SendEmailJob_0
    wjb.Map<SendEmailJob>(async (SendEmailJob job, IEmailSender sender, AppMetrics metrics, CancellationToken ct) =>
    {
        await sender.SendAsync(job.UserId, job.Template, ct);
        if (metrics.IncrementProcessed() >= ExpectedJobs)
            allJobsDone.TrySetResult();
    }, JobDeliveryMode.InMemory);

    // Intercepted by WJbInterceptors.Intercept_ScheduleTyped_CleanupJob_0
    wjb.Schedule<CleanupJob>().EverySeconds(1);
});

await host.StartAsync();

// 3. Enqueue zero-allocation struct payloads
await host.EnqueueAsync(new SendEmailJob(42, "welcome"));
await host.EnqueueAsync(new SendEmailJob(43, "onboarding"));
await host.EnqueueAsync(new SendEmailJob(44, "pro-tip"));

await allJobsDone.Task.WaitAsync(TimeSpan.FromSeconds(5));

var elapsed = Stopwatch.GetElapsedTime(startTimestamp);
Console.WriteLine($"[Done] Processed {ExpectedJobs} jobs in {elapsed.TotalMilliseconds:F2} ms (Native AOT: {!System.Runtime.CompilerServices.RuntimeFeature.IsDynamicCodeSupported})");

await host.StopAsync();

// --- Contracts & Services ---

public readonly record struct SendEmailJob(long UserId, string Template);

public interface IEmailSender
{
    ValueTask SendAsync(long userId, string template, CancellationToken ct);
}

public sealed class ConsoleEmailSender : IEmailSender
{
    public ValueTask SendAsync(long userId, string template, CancellationToken ct)
    {
        Console.WriteLine($"  -> Email sent to User #{userId} using template '{template}'");
        return ValueTask.CompletedTask;
    }
}

public sealed class AppMetrics
{
    private int _processed;
    public int IncrementProcessed() => Interlocked.Increment(ref _processed);
}

public sealed class CleanupJob(AppMetrics metrics) : IAsyncDisposable
{
    public ValueTask ExecuteAsync(CancellationToken ct)
    {
        Console.WriteLine("  -> [Scheduled] Cleanup tick executed");
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        // Automatically called by generated interceptor try/finally block
        _ = metrics;
        return ValueTask.CompletedTask;
    }
}
