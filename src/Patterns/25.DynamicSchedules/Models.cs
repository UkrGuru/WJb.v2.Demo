using System.Collections.Concurrent;

namespace WJb.Patterns.DynamicSchedules;

// Strongly-typed job payload dispatched when a tenant's dynamic schedule becomes due
public readonly record struct TenantSyncJob(
    string TenantId,
    string JobType,
    int IntervalSeconds,
    DateTimeOffset ScheduledForUtc);

public sealed class TenantScheduleRecord
{
    public required string TenantId { get; init; }
    public required string JobType { get; init; }
    public int IntervalSeconds { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset NextRunUtc { get; set; }
}

// Simulates a database table storing per-tenant dynamic schedule configurations
public sealed class TenantScheduleStore
{
    private readonly ConcurrentDictionary<string, TenantScheduleRecord> _records = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _lock = new();

    public void Upsert(string tenantId, string jobType, int intervalSeconds, DateTimeOffset firstRunUtc, bool isEnabled = true)
    {
        lock (_lock)
        {
            _records[tenantId] = new TenantScheduleRecord
            {
                TenantId = tenantId,
                JobType = jobType,
                IntervalSeconds = intervalSeconds,
                IsEnabled = isEnabled,
                NextRunUtc = firstRunUtc
            };
        }
    }

    public void UpdateInterval(string tenantId, int newIntervalSeconds)
    {
        lock (_lock)
        {
            if (_records.TryGetValue(tenantId, out var rec))
            {
                rec.IntervalSeconds = newIntervalSeconds;
                rec.NextRunUtc = DateTimeOffset.UtcNow.AddSeconds(newIntervalSeconds);
            }
        }
    }

    public void SetEnabled(string tenantId, bool isEnabled)
    {
        lock (_lock)
        {
            if (_records.TryGetValue(tenantId, out var rec))
            {
                rec.IsEnabled = isEnabled;
            }
        }
    }

    public TenantSyncJob[] ClaimDueSchedules(DateTimeOffset nowUtc)
    {
        lock (_lock)
        {
            var due = new List<TenantSyncJob>();

            foreach (var rec in _records.Values)
            {
                if (!rec.IsEnabled || rec.NextRunUtc > nowUtc)
                {
                    continue;
                }

                due.Add(new TenantSyncJob(
                    TenantId: rec.TenantId,
                    JobType: rec.JobType,
                    IntervalSeconds: rec.IntervalSeconds,
                    ScheduledForUtc: rec.NextRunUtc));

                // Advance NextRunUtc in DB
                rec.NextRunUtc = nowUtc.AddSeconds(rec.IntervalSeconds);
            }

            return due.ToArray();
        }
    }
}
