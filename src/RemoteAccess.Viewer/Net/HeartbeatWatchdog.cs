namespace RemoteAccess.Viewer.Net;

/// <summary>Reports whether the connection has gone silent past a timeout.</summary>
public sealed class HeartbeatWatchdog
{
    private DateTime _lastActivity;

    public void Touch(DateTime now) => _lastActivity = now;

    public bool IsStale(DateTime now, TimeSpan timeout) => now - _lastActivity > timeout;
}
