using System.Runtime.Versioning;
using System.Windows;
using RemoteAccess.Common.ClipboardSync;

namespace RemoteAccess.Viewer.ClipboardSync;

[SupportedOSPlatform("windows")]
public sealed class WpfClipboardAccess : IClipboardAccess
{
    public string GetText() => Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
    public void SetText(string text) => Clipboard.SetText(text);
}
