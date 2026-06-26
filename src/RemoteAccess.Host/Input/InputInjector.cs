using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RemoteAccess.Common;
using RemoteAccess.Common.Messages;
using static RemoteAccess.Host.Input.Win32Input;

namespace RemoteAccess.Host.Input;

/// <summary>Injects received mouse/keyboard input into the local machine via SendInput.</summary>
[SupportedOSPlatform("windows")]
public sealed class InputInjector
{
    private readonly int _screenWidth;
    private readonly int _screenHeight;
    private MouseButtons _heldButtons = MouseButtons.None;

    public InputInjector(int screenWidth, int screenHeight)
    {
        _screenWidth = screenWidth;
        _screenHeight = screenHeight;
    }

    /// <summary>Converts a remote pixel to the 0..65535 absolute range SendInput expects.</summary>
    public static (int X, int Y) ToAbsolutePoint(int x, int y, int screenWidth, int screenHeight)
        => (RemoteCoordinates.ToAbsolute(x, screenWidth), RemoteCoordinates.ToAbsolute(y, screenHeight));

    public void Apply(MouseInputMessage msg)
    {
        var inputs = new List<INPUT>();

        var (ax, ay) = ToAbsolutePoint(msg.X, msg.Y, _screenWidth, _screenHeight);
        inputs.Add(MouseMove(ax, ay));

        // Compute button transitions vs the buttons currently held.
        AppendButtonTransitions(inputs, msg.Buttons);
        _heldButtons = msg.Buttons;

        if (msg.WheelDelta != 0)
            inputs.Add(MouseWheel(msg.WheelDelta));

        Send(inputs);
    }

    public void Apply(KeyInputMessage msg)
    {
        var input = new INPUT
        {
            type = INPUT_KEYBOARD,
            u = new InputUnion
            {
                ki = new KEYBDINPUT
                {
                    wVk = (ushort)msg.VirtualKey,
                    dwFlags = msg.IsDown ? 0 : KEYEVENTF_KEYUP,
                }
            }
        };
        Send(new List<INPUT> { input });
    }

    private void AppendButtonTransitions(List<INPUT> inputs, MouseButtons now)
    {
        AppendTransition(inputs, MouseButtons.Left, now, MOUSEEVENTF_LEFTDOWN, MOUSEEVENTF_LEFTUP);
        AppendTransition(inputs, MouseButtons.Right, now, MOUSEEVENTF_RIGHTDOWN, MOUSEEVENTF_RIGHTUP);
        AppendTransition(inputs, MouseButtons.Middle, now, MOUSEEVENTF_MIDDLEDOWN, MOUSEEVENTF_MIDDLEUP);
    }

    private void AppendTransition(List<INPUT> inputs, MouseButtons button, MouseButtons now, uint downFlag, uint upFlag)
    {
        bool wasDown = _heldButtons.HasFlag(button) && button != MouseButtons.None;
        bool isDown = now.HasFlag(button) && button != MouseButtons.None;
        if (isDown && !wasDown) inputs.Add(MouseFlags(downFlag));
        else if (!isDown && wasDown) inputs.Add(MouseFlags(upFlag));
    }

    private static INPUT MouseMove(int ax, int ay) => new()
    {
        type = INPUT_MOUSE,
        u = new InputUnion { mi = new MOUSEINPUT { dx = ax, dy = ay, dwFlags = MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK } }
    };

    private static INPUT MouseFlags(uint flags) => new()
    {
        type = INPUT_MOUSE,
        u = new InputUnion { mi = new MOUSEINPUT { dwFlags = flags } }
    };

    private static INPUT MouseWheel(int delta) => new()
    {
        type = INPUT_MOUSE,
        u = new InputUnion { mi = new MOUSEINPUT { mouseData = (uint)delta, dwFlags = MOUSEEVENTF_WHEEL } }
    };

    private static void Send(List<INPUT> inputs)
    {
        if (inputs.Count == 0) return;
        SendInput((uint)inputs.Count, inputs.ToArray(), Marshal.SizeOf<INPUT>());
    }
}
