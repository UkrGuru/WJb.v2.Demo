using System.Collections.Concurrent;

namespace WJb.Patterns.DbPolling;

// Strongly-typed job payload dispatched into WJb for each claimed DB row
public readonly record struct LegacyTaskJob(
    long RowId,
    string TaskType,
    string PayloadJson,
    DateTimeOffset CreatedAt);

public sealed class LegacyTableRow
{
    public required long Id { get; init; }
    public required string TaskType { get; init; }
    public required string PayloadJson { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public string Status { get; set; } = "Pending"; // Pending -> Claimed -> Completed
}

// Simulates an external SQL staging table (e.g., UPDATE TOP(@n) ... WITH (READPAST, UPDLOCK))
public sealed class LegacyStagingTable
{
    private readonly ConcurrentDictionary<long, LegacyTableRow> _rows = new();
    private readonly Lock _claimLock = new();
    private long _nextId;

    public int PendingCount => _rows.Values.Count(r => r.Status == "Pending");
    public int CompletedCount => _rows.Values.Count(r => r.Status == "Completed");

    public void Insert(string taskType, string payloadJson)
    {
        var id = Interlocked.Increment(ref _nextId);
        _rows[id] = new LegacyTableRow
        {
            Id = id,
            TaskType = taskType,
            PayloadJson = payloadJson,
            CreatedAt = DateTimeOffset.UtcNow
        };
    }

    public LegacyTableRow[] ClaimBatch(int maxBatchSize)
    {
        lock (_claimLock)
        {
            var claimed = _rows.Values
                .Where(r => r.Status == "Pending")
                .OrderBy(r => r.Id)
                .Take(maxBatchSize)
                .ToArray();

            foreach (var row in claimed)
            {
                row.Status = "Claimed";
            }

            return claimed;
        }
    }

    public void MarkCompleted(long rowId)
    {
        if (_rows.TryGetValue(rowId, out var row))
        {
            row.Status = "Completed";
        }
    }
}
