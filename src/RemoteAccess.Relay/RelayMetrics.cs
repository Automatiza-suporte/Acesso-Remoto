namespace RemoteAccess.Relay;

/// <summary>Contadores em memória para o endpoint /health.</summary>
public sealed class RelayMetrics
{
    private int _activeSessions;

    public int ActiveSessions => Volatile.Read(ref _activeSessions);

    public void IncrementSessions() => Interlocked.Increment(ref _activeSessions);
    public void DecrementSessions() => Interlocked.Decrement(ref _activeSessions);
}
