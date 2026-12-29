using System.Collections.Concurrent;
using System.Text.Json.Serialization;
using WJb;
using WJb.UI;

var builder = WebApplication.CreateSlimBuilder(args);

// Configure Native AOT JSON serialization for Minimal API responses
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.TypeInfoResolverChain.Insert(0, AppJsonContext.Default);
});

var jobsState = new ConcurrentDictionary<Guid, JobProgressState>();

// 1. Register WJb v2 host, IWJbClient, and background worker lifecycle
builder.Services.AddWJb(wjb =>
{
    wjb.Map<DemoPayload, JobProgressReport>(async (DemoPayload input, IProgress<JobProgressReport>? progress, CancellationToken ct) =>
    {
        var delayMs = input.DelayMs > 0 ? input.DelayMs : 5000;

        for (var i = 0; i <= 100; i += 10)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(delayMs / 10, ct);
            progress?.Report(new JobProgressReport(i, i == 100 ? input.Text : $"Progress {i}%"));
        }
    });
});

var app = builder.Build();

// 2. Enqueue background job with live IProgress<T> tracking
app.MapPost("/jobs", async (IWJbClient client, CancellationToken ct) =>
{
    var jobId = Guid.NewGuid();
    jobsState[jobId] = new JobProgressState(jobId, 0, "Queued", IsCompleted: false);

    var reporter = new Progress<JobProgressReport>(report =>
    {
        jobsState[jobId] = new JobProgressState(
            jobId,
            report.Percent,
            report.Message,
            IsCompleted: report.Percent >= 100);
    });

    await client.EnqueueAsync(new DemoPayload(DelayMs: 5000, Text: "Done ✅"), reporter, ct);

    return TypedResults.Accepted($"/jobs/{jobId}", new EnqueueJobResponse(jobId));
});

// 3. Poll active and completed job progress
app.MapGet("/jobs", () => TypedResults.Ok(jobsState.Values.ToArray()));

app.MapGet("/jobs/{id:guid}", (Guid id) =>
    jobsState.TryGetValue(id, out var state)
        ? TypedResults.Ok(state)
        : Results.NotFound());

// 4. Built-in WJb v2 Admin Dashboard & Telemetry API
app.MapWJbDashboard("/wjb");

app.Run();

public readonly record struct DemoPayload(int DelayMs, string Text);
public readonly record struct JobProgressReport(int Percent, string Message);
public sealed record EnqueueJobResponse(Guid JobId);
public sealed record JobProgressState(Guid Id, int Percent, string Status, bool IsCompleted);

[JsonSerializable(typeof(EnqueueJobResponse))]
[JsonSerializable(typeof(JobProgressState))]
[JsonSerializable(typeof(JobProgressState[]))]
internal sealed partial class AppJsonContext : JsonSerializerContext;
