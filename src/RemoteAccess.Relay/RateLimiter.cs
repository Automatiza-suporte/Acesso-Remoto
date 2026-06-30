using System.Collections.Concurrent;

namespace RemoteAccess.Relay;

/// <summary>Limite de aquisições por chave (ex.: IP) em janela fixa.</summary>
public sealed class RateLimiter
{
    private readonly int _maxPerWindow;
    private readonly TimeSpan _window;
    private readonly Func<DateTimeOffset> _now;
    private readonly ConcurrentDictionary<string, (DateTimeOffset WindowStart, int Count)> _buckets = new();

    public RateLimiter(int maxPerWindow, TimeSpan window, Func<DateTimeOffset>? now = null)
    {
        _maxPerWindow = maxPerWindow;
        _window = window;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Devolve true se a aquisição é permitida (e a contabiliza).</summary>
    public bool TryAcquire(string key)
    {
        var now = _now();
        var updated = _buckets.AddOrUpdate(
            key,
            _ => (now, 1),
            (_, cur) => now - cur.WindowStart >= _window ? (now, 1) : (cur.WindowStart, cur.Count + 1));
        return updated.Count <= _maxPerWindow;
    }
}
