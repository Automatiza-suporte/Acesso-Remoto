using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Viewer.Input;

/// <summary>Translates local pointer/key events into protocol input messages.</summary>
public static class InputTranslator
{
    public static MouseInputMessage TranslateMouse(
        int viewerX, int viewerY,
        int displayWidth, int displayHeight,
        int remoteWidth, int remoteHeight,
        MouseButtons buttons, int wheelDelta)
    {
        var (rx, ry) = RemoteCoordinates.ViewerToRemote(
            viewerX, viewerY, displayWidth, displayHeight, remoteWidth, remoteHeight);
        return new MouseInputMessage(rx, ry, buttons, wheelDelta);
    }

    public static KeyInputMessage TranslateKey(int virtualKey, bool isDown)
        => new(virtualKey, isDown);
}
