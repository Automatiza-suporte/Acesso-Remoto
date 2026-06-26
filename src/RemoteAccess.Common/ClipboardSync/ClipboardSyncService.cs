using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.ClipboardSync;

/// <summary>Bridges the OS clipboard and the protocol, using ClipboardGuard to avoid echo loops.</summary>
public sealed class ClipboardSyncService
{
    private readonly IClipboardAccess _clipboard;
    private readonly ClipboardGuard _guard = new();

    public ClipboardSyncService(IClipboardAccess clipboard) => _clipboard = clipboard;

    /// <summary>Call when the local clipboard changes. Returns a message to send, or null to suppress.</summary>
    public ClipboardUpdateMessage? OnLocalClipboardChanged()
    {
        string text = _clipboard.GetText();
        if (string.IsNullOrEmpty(text) || !_guard.ShouldSend(text))
            return null;
        _guard.MarkSent(text);
        return new ClipboardUpdateMessage(text);
    }

    /// <summary>Apply an update received from the peer to the local clipboard without echoing it.</summary>
    public void ApplyRemote(ClipboardUpdateMessage message)
    {
        _guard.MarkApplied(message.Text);
        _clipboard.SetText(message.Text);
    }
}
