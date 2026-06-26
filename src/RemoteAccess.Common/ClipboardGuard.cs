namespace RemoteAccess.Common;

/// <summary>
/// Prevents clipboard sync loops by remembering the last text sent or applied,
/// so an applied remote update is not echoed back to the sender.
/// </summary>
public sealed class ClipboardGuard
{
    private string? _last;

    /// <summary>True if this text differs from the last we sent or applied.</summary>
    public bool ShouldSend(string text) => !string.Equals(text, _last, StringComparison.Ordinal);

    /// <summary>Record text we received from the peer and wrote to the local clipboard.</summary>
    public void MarkApplied(string text) => _last = text;

    /// <summary>Record text we sent to the peer.</summary>
    public void MarkSent(string text) => _last = text;
}
