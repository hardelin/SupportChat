using System.Collections.Concurrent;

namespace ChatApi.Application;

/// <summary>
///  In-memory ограничитель частоты по фиксированному окну.
/// </summary>
public sealed class RateLimiter
{
    private static readonly TimeSpan WindowLifetime = TimeSpan.FromMinutes(10);
    private readonly ConcurrentDictionary<string, Window> _windows = new(StringComparer.Ordinal);

    public bool TryAcquire(string key, int limit, TimeSpan window, out int retryAfterSeconds)
    {
        DateTimeOffset now = DateTimeOffset.UtcNow;
        Window entry = _windows.GetOrAdd(key, static _ => new Window(DateTimeOffset.UtcNow));
        lock (entry.Sync)
        {
            if (now - entry.StartedAt >= window)
            {
                entry.StartedAt = now;
                entry.Count = 0;
            }

            if (entry.Count >= limit)
            {
                TimeSpan remaining = (entry.StartedAt + window) - now;
                retryAfterSeconds = Math.Max(1, (int)Math.Ceiling(remaining.TotalSeconds));
                return false;
            }

            entry.Count++;
            retryAfterSeconds = 0;
            return true;
        }
    }

    public void Cleanup()
    {
        DateTimeOffset threshold = DateTimeOffset.UtcNow - WindowLifetime;
        foreach (KeyValuePair<string, Window> pair in _windows)
        {
            if (pair.Value.StartedAt < threshold)
            {
                _windows.TryRemove(pair.Key, out _);
            }
        }
    }

    private sealed class Window(DateTimeOffset startedAt)
    {
        public object Sync { get; } = new();

        public DateTimeOffset StartedAt { get; set; } = startedAt;

        public int Count { get; set; }
    }
}