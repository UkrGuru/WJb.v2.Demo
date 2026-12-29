using System.Collections.Concurrent;

namespace BlazorDashboard;

public readonly record struct ImportCustomersInput(string Source, Guid CorrelationId, bool SimulateFailure = false);
public readonly record struct ReportInput(int ImportedCustomers, Guid CorrelationId);
public readonly record struct EmailInput(string To, string Subject, Guid CorrelationId);
public readonly record struct JobProgressUpdate(int Percent, string Message);

public sealed record TrackedJobRun(
    Guid Id,
    string Name,
    DateOnly RunDate,
    DateTimeOffset StartedUtc,
    DateTimeOffset? FinishedUtc,
    int Percent,
    string Status,
    string Message);

public sealed class JobTracker
{
    private readonly ConcurrentDictionary<Guid, TrackedJobRun> _runs = new();

    public event Action? OnChanged;

    public Guid TrackStarted(string name)
    {
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        _runs[id] = new TrackedJobRun(
            Id: id,
            Name: name,
            RunDate: DateOnly.FromDateTime(now.UtcDateTime),
            StartedUtc: now,
            FinishedUtc: null,
            Percent: 0,
            Status: "Running",
            Message: "Queued...");

        NotifyChanged();
        return id;
    }

    public void UpdateProgress(Guid id, int percent, string message)
    {
        if (!_runs.TryGetValue(id, out var existing))
            return;

        var isDone = percent >= 100;
        _runs[id] = existing with
        {
            Percent = percent,
            Status = isDone ? "Completed" : "Running",
            Message = message,
            FinishedUtc = isDone ? DateTimeOffset.UtcNow : null
        };

        NotifyChanged();
    }

    public void MarkFailed(Guid id, string error)
    {
        if (!_runs.TryGetValue(id, out var existing))
            return;

        _runs[id] = existing with
        {
            Status = "Failed",
            Message = error,
            FinishedUtc = DateTimeOffset.UtcNow
        };

        NotifyChanged();
    }


    public IReadOnlyList<TrackedJobRun> GetByDate(DateOnly date)
        => _runs.Values
            .Where(r => r.RunDate == date)
            .OrderByDescending(r => r.StartedUtc)
            .ToArray();

    private void NotifyChanged() => OnChanged?.Invoke();
}
