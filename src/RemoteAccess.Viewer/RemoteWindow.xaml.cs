using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using RemoteAccess.Common.Messages;
using RemoteAccess.Viewer.Input;
using RemoteAccess.Viewer.Net;

namespace RemoteAccess.Viewer;

public partial class RemoteWindow : Window
{
    private readonly ViewerConnection _connection;
    private WriteableBitmap? _bitmap;
    private readonly CancellationTokenSource _cts = new();

    // --- Clipboard change notification (Win32) ---
    private const int WM_CLIPBOARDUPDATE = 0x031D;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    private System.Windows.Interop.HwndSource? _hwndSource;
    private IntPtr _hwnd;

    public RemoteWindow(ViewerConnection connection)
    {
        InitializeComponent();
        _connection = connection;

        _connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);
        _connection.FrameUpdated += OnFrameUpdated;
        _connection.Disconnected += () => Dispatcher.Invoke(ReturnToConnect);

        Loaded += OnLoaded;
        Closed += (_, _) =>
        {
            _cts.Cancel();
            if (_hwndSource is not null)
            {
                RemoveClipboardFormatListener(_hwnd);
                _hwndSource.RemoveHook(WndProc);
            }
            _connection.Dispose();
        };
        KeyDown += (_, e) => SendKey(e, isDown: true);
        KeyUp += (_, e) => SendKey(e, isDown: false);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var frame = _connection.Frame!;
        _bitmap = new WriteableBitmap(frame.Width, frame.Height, 96, 96, PixelFormats.Bgra32, null);
        ScreenImage.Source = _bitmap;
        _ = _connection.ReceiveLoopAsync(_cts.Token);
        _ = _connection.HeartbeatLoopAsync(_cts.Token); // keeps the Host's read watchdog satisfied
        Focus();
        HookClipboard();
    }

    private void HookClipboard()
    {
        var helper = new System.Windows.Interop.WindowInteropHelper(this);
        _hwnd = helper.Handle;
        _hwndSource = System.Windows.Interop.HwndSource.FromHwnd(helper.Handle);
        _hwndSource?.AddHook(WndProc);
        AddClipboardFormatListener(helper.Handle);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WM_CLIPBOARDUPDATE)
            _ = _connection.OnLocalClipboardChangedAsync();
        return IntPtr.Zero;
    }

    private void OnFrameUpdated()
    {
        Dispatcher.InvokeAsync(() =>
        {
            var frame = _connection.Frame!;
            byte[] pixels = frame.Snapshot();
            _bitmap!.WritePixels(
                new Int32Rect(0, 0, frame.Width, frame.Height),
                pixels, frame.Width * 4, 0);
        });
    }

    private void OnMouseMove(object sender, MouseEventArgs e) => SendMouse(e, 0);
    private void OnMouseChange(object sender, MouseButtonEventArgs e) { Focus(); SendMouse(e, 0); }
    private void OnMouseWheel(object sender, MouseWheelEventArgs e) => SendMouse(e, e.Delta);

    private void SendMouse(MouseEventArgs e, int wheelDelta)
    {
        var frame = _connection.Frame;
        if (frame is null) return;

        Point p = e.GetPosition(ScreenImage);
        var msg = InputTranslator.TranslatePointer(
            p.X, p.Y, ScreenImage.ActualWidth, ScreenImage.ActualHeight,
            frame.Width, frame.Height, CurrentButtons(e), wheelDelta);
        if (msg is not null)
            FireAndForget(_connection.SendMouseAsync(msg));
    }

    private static MouseButtons CurrentButtons(MouseEventArgs e)
    {
        var b = MouseButtons.None;
        if (e.LeftButton == MouseButtonState.Pressed) b |= MouseButtons.Left;
        if (e.RightButton == MouseButtonState.Pressed) b |= MouseButtons.Right;
        if (e.MiddleButton == MouseButtonState.Pressed) b |= MouseButtons.Middle;
        return b;
    }

    private void SendKey(KeyEventArgs e, bool isDown)
    {
        int vk = KeyInterop.VirtualKeyFromKey(e.Key == Key.System ? e.SystemKey : e.Key);
        FireAndForget(_connection.SendKeyAsync(InputTranslator.TranslateKey(vk, isDown)));
        e.Handled = true;
    }

    private void OnSendFileClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog();
        if (dialog.ShowDialog() == true)
            FireAndForget(_connection.SendFileAsync(dialog.FileName));
    }

    private static void FireAndForget(Task task) =>
        task.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);

    private void ReturnToConnect()
    {
        new ConnectWindow().Show();
        Close();
    }
}
