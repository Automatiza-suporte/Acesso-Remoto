using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Threading;
using RemoteAccess.Common.ClipboardSync;

namespace RemoteAccess.Viewer.ClipboardSync;

[SupportedOSPlatform("windows")]
public sealed class WpfClipboardAccess : IClipboardAccess
{
    public string GetText() => OnUiThread(() => Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty);

    public void SetText(string text) => OnUiThread(() => { Clipboard.SetText(text); return true; });

    private static T OnUiThread<T>(Func<T> action)
    {
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is not null && !dispatcher.CheckAccess())
            return dispatcher.Invoke(action);
        return action();
    }
}
