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

    /// <summary>
    /// Maps a pointer position within a Uniform-stretched image element to a remote MouseInput,
    /// accounting for letterbox/pillarbox bars. Returns null if the pointer is on a bar (outside content).
    /// </summary>
    public static MouseInputMessage? TranslatePointer(
        double pointerX, double pointerY,
        double elementWidth, double elementHeight,
        int remoteWidth, int remoteHeight,
        MouseButtons buttons, int wheelDelta)
    {
        if (elementWidth <= 0 || elementHeight <= 0 || remoteWidth <= 0 || remoteHeight <= 0)
            return null;

        double imgAspect = (double)remoteWidth / remoteHeight;
        double elemAspect = elementWidth / elementHeight;

        double contentW, contentH, offsetX, offsetY;
        if (imgAspect >= elemAspect) // bars on top/bottom; content spans full width
        {
            contentW = elementWidth;
            contentH = elementWidth / imgAspect;
            offsetX = 0;
            offsetY = (elementHeight - contentH) / 2;
        }
        else // bars on left/right
        {
            contentH = elementHeight;
            contentW = elementHeight * imgAspect;
            offsetX = (elementWidth - contentW) / 2;
            offsetY = 0;
        }

        double relX = pointerX - offsetX;
        double relY = pointerY - offsetY;
        if (relX < 0 || relX > contentW || relY < 0 || relY > contentH)
            return null; // pointer is on a letterbox bar

        return TranslateMouse(
            (int)Math.Round(relX), (int)Math.Round(relY),
            (int)Math.Round(contentW), (int)Math.Round(contentH),
            remoteWidth, remoteHeight, buttons, wheelDelta);
    }
}
