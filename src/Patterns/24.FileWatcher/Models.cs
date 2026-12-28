using System.Collections.Concurrent;

namespace WJb.Patterns.FileWatcher;

// Strongly-typed job payload enqueued when a new file lands in the watch folder
public readonly record struct FileIngestJob(
    string FilePath,
    string FileName,
    DateTimeOffset DetectedAt);

// Deduplicates multiple OS events (Created + Changed) for the same file path
public sealed class FileIngestionTracker
{
    private readonly ConcurrentDictionary<string, byte> _seen = new(StringComparer.OrdinalIgnoreCase);

    public bool TryTrack(string fullPath) =>
        _seen.TryAdd(fullPath, 0);

    public void Forget(string fullPath) =>
        _seen.TryRemove(fullPath, out _);
}
