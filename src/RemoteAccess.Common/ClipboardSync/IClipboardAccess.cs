namespace RemoteAccess.Common.ClipboardSync;

/// <summary>Abstraction over the OS clipboard (text only).</summary>
public interface IClipboardAccess
{
    string GetText();
    void SetText(string text);
}
