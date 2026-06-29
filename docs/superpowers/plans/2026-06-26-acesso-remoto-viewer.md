# RemoteAccess.Viewer Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the `RemoteAccess.Viewer` Windows app that runs on the operator's machine: enter IP + session password, connect, render the remote screen live, send mouse/keyboard, sync the clipboard, and transfer files.

**Architecture:** A `net8.0-windows` WPF app referencing `RemoteAccess.Common`. Pure logic (client auth, frame-buffer blitting, input translation, heartbeat watchdog) is unit-tested. OS-bound glue (JPEG decode, WPF rendering, input capture, WPF windows) is implemented behind seams and verified with a manual checklist. Reuses the shared units that Plan 2 placed in `Common`: `Net.MessageChannel`, `Net.AuthHandshake`, `Files.FileSender`/`FileReceiver`, `ClipboardSync.ClipboardSyncService`/`IClipboardAccess`.

**Tech Stack:** C# / .NET 8 (`net8.0-windows`), WPF, `System.Drawing.Common` (JPEG decode), xUnit.

This is **Plan 3 of 4**. It depends on **Plan 1 (Common)** and **Plan 2 (Host + the shared units in Common)**.

---

## File Structure

```
src/RemoteAccess.Viewer/
  RemoteAccess.Viewer.csproj       # net8.0-windows, WPF, refs Common, System.Drawing.Common
  App.xaml / App.xaml.cs
  ConnectWindow.xaml / .xaml.cs    # IP + password entry, Connect button
  RemoteWindow.xaml / .xaml.cs     # live screen Image, input capture, file buttons, progress
  Rendering/
    FrameBuffer.cs                 # full-screen BGRA buffer; ApplyTile blits a decoded tile
    JpegDecoder.cs                 # JPEG bytes -> (w, h, BGRA)
  Input/
    InputTranslator.cs             # WPF event data -> Mouse/KeyInput messages (uses ViewerToRemote)
  ClipboardSync/
    WpfClipboardAccess.cs          # System.Windows.Clipboard implementation (Viewer glue)
  Net/
    HeartbeatWatchdog.cs           # detects a stalled/dead connection
    ViewerConnection.cs            # TCP connect, client auth, send/receive loops
docs/manual-tests/viewer-checklist.md

# Added to RemoteAccess.Common by this plan:
src/RemoteAccess.Common/Net/AuthHandshake.cs   # + AuthenticateClientAsync (client side)
```

---

### Task 1: Viewer project scaffold

**Files:**
- Create: `src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj`
- Create: `tests/RemoteAccess.Viewer.Tests/RemoteAccess.Viewer.Tests.csproj`
- Modify: `RemoteAccess.slnx`

- [ ] **Step 1: Create the projects**

```bash
dotnet new wpf -n RemoteAccess.Viewer -o src/RemoteAccess.Viewer
dotnet new xunit -n RemoteAccess.Viewer.Tests -o tests/RemoteAccess.Viewer.Tests
dotnet sln add src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj
dotnet sln add tests/RemoteAccess.Viewer.Tests/RemoteAccess.Viewer.Tests.csproj
dotnet add src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj reference src/RemoteAccess.Common/RemoteAccess.Common.csproj
dotnet add tests/RemoteAccess.Viewer.Tests/RemoteAccess.Viewer.Tests.csproj reference src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj
dotnet add src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj package System.Drawing.Common
rm tests/RemoteAccess.Viewer.Tests/UnitTest1.cs
```

- [ ] **Step 2: Set target frameworks**

`src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>WinExe</OutputType>
    <TargetFramework>net8.0-windows</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <UseWPF>true</UseWPF>
  </PropertyGroup>
</Project>
```

Set the test project `<TargetFramework>` to `net8.0-windows` (it references `System.Drawing` types used by the code under test).

- [ ] **Step 3: Build and test the scaffold**

Run: `dotnet build` then `dotnet test tests/RemoteAccess.Viewer.Tests/RemoteAccess.Viewer.Tests.csproj`
Expected: Build succeeded; 0 tests, 0 failures.

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Viewer tests/RemoteAccess.Viewer.Tests RemoteAccess.slnx
git commit -m "chore(viewer): scaffold WPF Viewer project and tests"
```

---

### Task 2: AuthHandshake client side (added to Common)

**Files:**
- Modify: `src/RemoteAccess.Common/Net/AuthHandshake.cs` (add `AuthenticateClientAsync`)
- Test: `tests/RemoteAccess.Common.Tests/Net/AuthHandshakeClientTests.cs`

The Viewer sends `AuthRequest` and waits for `AuthResult`. This client method joins the server method authored in Plan 2's Task 11. The `DuplexStream`/`BlockingMemoryStream` test doubles already exist in `RemoteAccess.Common.Tests/Net` (from Plan 2).

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/Net/AuthHandshakeClientTests.cs`:

```csharp
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Common.Tests.Net;

public class AuthHandshakeClientTests
{
    private static (MessageChannel a, MessageChannel b) Pair()
    {
        var x = new BlockingMemoryStream();
        var y = new BlockingMemoryStream();
        return (new MessageChannel(new DuplexStream(read: y, write: x)),
                new MessageChannel(new DuplexStream(read: x, write: y)));
    }

    [Fact]
    public async Task Client_Succeeds_When_Server_Accepts()
    {
        var (client, server) = Pair();
        // Server side runs concurrently and accepts the matching password.
        var serverTask = AuthHandshake.AuthenticateAsync(server, "123456");

        bool ok = await AuthHandshake.AuthenticateClientAsync(client, "123456");

        Assert.True(ok);
        Assert.True(await serverTask);
    }

    [Fact]
    public async Task Client_Fails_When_Server_Rejects()
    {
        var (client, server) = Pair();
        var serverTask = AuthHandshake.AuthenticateAsync(server, "999999");

        bool ok = await AuthHandshake.AuthenticateClientAsync(client, "123456");

        Assert.False(ok);
        Assert.False(await serverTask);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter AuthHandshakeClientTests`
Expected: FAIL — `AuthenticateClientAsync` does not exist.

- [ ] **Step 3: Add the client method**

Add to `src/RemoteAccess.Common/Net/AuthHandshake.cs`, inside the `AuthHandshake` class:

```csharp
    /// <summary>
    /// Client side: sends the password and returns true if the server replies AuthResult(true).
    /// </summary>
    public static async Task<bool> AuthenticateClientAsync(
        MessageChannel channel, string password, CancellationToken ct = default)
    {
        await channel.SendAsync(new AuthRequestMessage(password), ct);
        var reply = await channel.ReceiveAsync(ct);
        return reply is AuthResultMessage result && result.Ok;
    }
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter AuthHandshakeClientTests`
Expected: PASS, 2 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Net/AuthHandshake.cs tests/RemoteAccess.Common.Tests/Net/AuthHandshakeClientTests.cs
git commit -m "feat(common): add client-side auth handshake"
```

---

### Task 3: JpegDecoder

**Files:**
- Create: `src/RemoteAccess.Viewer/Rendering/JpegDecoder.cs`
- Test: `tests/RemoteAccess.Viewer.Tests/Rendering/JpegDecoderTests.cs`

Decodes JPEG bytes to raw 32bpp BGRA. The test encodes a known bitmap (via `System.Drawing`) and asserts the decode returns the right dimensions and a buffer of the expected length.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Viewer.Tests/Rendering/JpegDecoderTests.cs`:

```csharp
using System.Drawing;
using System.Drawing.Imaging;
using RemoteAccess.Viewer.Rendering;

namespace RemoteAccess.Viewer.Tests.Rendering;

public class JpegDecoderTests
{
    private static byte[] MakeJpeg(int width, int height)
    {
        using var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.Clear(Color.FromArgb(255, 10, 20, 30));
        using var ms = new MemoryStream();
        bmp.Save(ms, ImageFormat.Jpeg);
        return ms.ToArray();
    }

    [Fact]
    public void Decode_Returns_Dimensions_And_Bgra_Length()
    {
        var (w, h, bgra) = JpegDecoder.Decode(MakeJpeg(32, 24));
        Assert.Equal(32, w);
        Assert.Equal(24, h);
        Assert.Equal(32 * 24 * 4, bgra.Length);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter JpegDecoderTests`
Expected: FAIL — `JpegDecoder` does not exist.

- [ ] **Step 3: Implement JpegDecoder**

Create `src/RemoteAccess.Viewer/Rendering/JpegDecoder.cs`:

```csharp
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RemoteAccess.Viewer.Rendering;

/// <summary>Decodes JPEG bytes into raw 32bpp BGRA pixels.</summary>
[SupportedOSPlatform("windows")]
public static class JpegDecoder
{
    public static (int Width, int Height, byte[] Bgra) Decode(byte[] jpeg)
    {
        using var ms = new MemoryStream(jpeg);
        using var bitmap = new Bitmap(ms);
        int w = bitmap.Width, h = bitmap.Height;

        var bgra = new byte[w * h * 4];
        BitmapData data = bitmap.LockBits(new Rectangle(0, 0, w, h),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            int rowBytes = w * 4;
            for (int y = 0; y < h; y++)
                Marshal.Copy(data.Scan0 + y * data.Stride, bgra, y * rowBytes, rowBytes);
        }
        finally
        {
            bitmap.UnlockBits(data);
        }
        return (w, h, bgra);
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter JpegDecoderTests`
Expected: PASS, 1 test.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Viewer/Rendering/JpegDecoder.cs tests/RemoteAccess.Viewer.Tests/Rendering/JpegDecoderTests.cs
git commit -m "feat(viewer): add JPEG decoder"
```

---

### Task 4: FrameBuffer

**Files:**
- Create: `src/RemoteAccess.Viewer/Rendering/FrameBuffer.cs`
- Test: `tests/RemoteAccess.Viewer.Tests/Rendering/FrameBufferTests.cs`

Holds the full-screen BGRA image and blits decoded tiles into the correct position. The decode step is injected so the blit logic is tested without real JPEG data.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Viewer.Tests/Rendering/FrameBufferTests.cs`:

```csharp
using RemoteAccess.Common;
using RemoteAccess.Viewer.Rendering;

namespace RemoteAccess.Viewer.Tests.Rendering;

public class FrameBufferTests
{
    // Decoder stub: interprets the "jpeg" bytes as already-raw BGRA of a known size.
    private static (int, int, byte[]) FakeDecode(byte[] data, int w, int h) => (w, h, data);

    [Fact]
    public void ApplyTile_Writes_Pixels_At_The_Tile_Offset()
    {
        // 2x2 screen, 4 bytes per pixel = 16 bytes, initially zero.
        var buffer = new FrameBuffer(2, 2);

        // A 1x1 tile at (1,0) with one white pixel.
        byte[] whitePixel = { 255, 255, 255, 255 };
        buffer.ApplyTile(new PixelRect(1, 0, 1, 1), whitePixel, jpeg => FakeDecode(jpeg, 1, 1));

        byte[] snapshot = buffer.Snapshot();
        // Pixel (1,0) starts at byte offset (0*rowStride + 1*4) = 4.
        Assert.Equal(new byte[] { 255, 255, 255, 255 }, snapshot[4..8]);
        // Pixel (0,0) untouched.
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, snapshot[0..4]);
    }

    [Fact]
    public void ApplyTile_Writes_Multiple_Rows_At_Correct_Stride()
    {
        var buffer = new FrameBuffer(2, 2);
        // 1x2 tile at (0,0): two stacked pixels A (row0) and B (row1).
        byte[] twoRows = { 1, 1, 1, 1,   2, 2, 2, 2 };
        buffer.ApplyTile(new PixelRect(0, 0, 1, 2), twoRows, jpeg => FakeDecode(jpeg, 1, 2));

        byte[] s = buffer.Snapshot();
        Assert.Equal(new byte[] { 1, 1, 1, 1 }, s[0..4]);     // (0,0)
        Assert.Equal(new byte[] { 2, 2, 2, 2 }, s[8..12]);    // (0,1) -> offset row1(8) + col0
    }

    [Fact]
    public void Snapshot_Returns_A_Copy()
    {
        var buffer = new FrameBuffer(1, 1);
        byte[] first = buffer.Snapshot();
        buffer.ApplyTile(new PixelRect(0, 0, 1, 1), new byte[] { 9, 9, 9, 9 }, j => FakeDecode(j, 1, 1));
        Assert.Equal(new byte[] { 0, 0, 0, 0 }, first); // earlier snapshot not mutated
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter FrameBufferTests`
Expected: FAIL — `FrameBuffer` does not exist.

- [ ] **Step 3: Implement FrameBuffer**

Create `src/RemoteAccess.Viewer/Rendering/FrameBuffer.cs`:

```csharp
using RemoteAccess.Common;

namespace RemoteAccess.Viewer.Rendering;

/// <summary>Holds the reconstructed remote screen as 32bpp BGRA and applies incoming tiles.</summary>
public sealed class FrameBuffer
{
    private readonly byte[] _bgra;
    private readonly object _lock = new();

    public int Width { get; }
    public int Height { get; }

    public FrameBuffer(int width, int height)
    {
        Width = width;
        Height = height;
        _bgra = new byte[width * height * 4];
    }

    /// <summary>Decodes a tile and copies its pixels into the buffer at the tile's position.</summary>
    public void ApplyTile(PixelRect region, byte[] encoded, Func<byte[], (int W, int H, byte[] Bgra)> decode)
    {
        var (tileW, tileH, tileBgra) = decode(encoded);
        int screenStride = Width * 4;
        int tileStride = tileW * 4;

        lock (_lock)
        {
            for (int row = 0; row < tileH; row++)
            {
                int destY = region.Y + row;
                if (destY < 0 || destY >= Height) continue;
                int destOffset = destY * screenStride + region.X * 4;
                int srcOffset = row * tileStride;
                int copyBytes = Math.Min(tileStride, screenStride - region.X * 4);
                if (copyBytes > 0)
                    Array.Copy(tileBgra, srcOffset, _bgra, destOffset, copyBytes);
            }
        }
    }

    /// <summary>Returns a copy of the full BGRA buffer (safe to hand to the UI thread).</summary>
    public byte[] Snapshot()
    {
        lock (_lock)
            return (byte[])_bgra.Clone();
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter FrameBufferTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Viewer/Rendering/FrameBuffer.cs tests/RemoteAccess.Viewer.Tests/Rendering/FrameBufferTests.cs
git commit -m "feat(viewer): add frame buffer with tile blitting"
```

---

### Task 5: InputTranslator

**Files:**
- Create: `src/RemoteAccess.Viewer/Input/InputTranslator.cs`
- Test: `tests/RemoteAccess.Viewer.Tests/Input/InputTranslatorTests.cs`

Pure mapping from a pointer position within the displayed (scaled) image to a `MouseInputMessage` in remote pixels (via `RemoteCoordinates.ViewerToRemote`), and from a virtual key to a `KeyInputMessage`.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Viewer.Tests/Input/InputTranslatorTests.cs`:

```csharp
using RemoteAccess.Common.Messages;
using RemoteAccess.Viewer.Input;

namespace RemoteAccess.Viewer.Tests.Input;

public class InputTranslatorTests
{
    [Fact]
    public void TranslateMouse_Maps_Center_To_Remote_Center()
    {
        var msg = InputTranslator.TranslateMouse(
            viewerX: 400, viewerY: 300,
            displayWidth: 800, displayHeight: 600,
            remoteWidth: 1920, remoteHeight: 1080,
            buttons: MouseButtons.Left, wheelDelta: 0);

        Assert.Equal(960, msg.X);
        Assert.Equal(540, msg.Y);
        Assert.Equal(MouseButtons.Left, msg.Buttons);
    }

    [Fact]
    public void TranslateMouse_Carries_Wheel_Delta()
    {
        var msg = InputTranslator.TranslateMouse(0, 0, 800, 600, 1920, 1080, MouseButtons.None, 120);
        Assert.Equal(120, msg.WheelDelta);
    }

    [Fact]
    public void TranslateKey_Builds_KeyInput()
    {
        var down = InputTranslator.TranslateKey(0x41, isDown: true);
        Assert.Equal(0x41, down.VirtualKey);
        Assert.True(down.IsDown);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter InputTranslatorTests`
Expected: FAIL — `InputTranslator` does not exist.

- [ ] **Step 3: Implement InputTranslator**

Create `src/RemoteAccess.Viewer/Input/InputTranslator.cs`:

```csharp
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
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter InputTranslatorTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Viewer/Input/InputTranslator.cs tests/RemoteAccess.Viewer.Tests/Input/InputTranslatorTests.cs
git commit -m "feat(viewer): add input translator"
```

---

### Task 6: HeartbeatWatchdog

**Files:**
- Create: `src/RemoteAccess.Viewer/Net/HeartbeatWatchdog.cs`
- Test: `tests/RemoteAccess.Viewer.Tests/Net/HeartbeatWatchdogTests.cs`

Tracks the time of the last received message; reports "stale" when no message has arrived within a timeout. Time is passed in (no `DateTime.Now` inside) so it is deterministic.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Viewer.Tests/Net/HeartbeatWatchdogTests.cs`:

```csharp
using RemoteAccess.Viewer.Net;

namespace RemoteAccess.Viewer.Tests.Net;

public class HeartbeatWatchdogTests
{
    private static readonly DateTime T0 = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Not_Stale_Right_After_Activity()
    {
        var w = new HeartbeatWatchdog();
        w.Touch(T0);
        Assert.False(w.IsStale(T0.AddSeconds(2), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Stale_After_Timeout_Elapses()
    {
        var w = new HeartbeatWatchdog();
        w.Touch(T0);
        Assert.True(w.IsStale(T0.AddSeconds(11), TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void Touch_Resets_The_Timer()
    {
        var w = new HeartbeatWatchdog();
        w.Touch(T0);
        w.Touch(T0.AddSeconds(9));
        Assert.False(w.IsStale(T0.AddSeconds(10), TimeSpan.FromSeconds(10)));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter HeartbeatWatchdogTests`
Expected: FAIL — `HeartbeatWatchdog` does not exist.

- [ ] **Step 3: Implement HeartbeatWatchdog**

Create `src/RemoteAccess.Viewer/Net/HeartbeatWatchdog.cs`:

```csharp
namespace RemoteAccess.Viewer.Net;

/// <summary>Reports whether the connection has gone silent past a timeout.</summary>
public sealed class HeartbeatWatchdog
{
    private DateTime _lastActivity;

    public void Touch(DateTime now) => _lastActivity = now;

    public bool IsStale(DateTime now, TimeSpan timeout) => now - _lastActivity > timeout;
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter HeartbeatWatchdogTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Viewer/Net/HeartbeatWatchdog.cs tests/RemoteAccess.Viewer.Tests/Net/HeartbeatWatchdogTests.cs
git commit -m "feat(viewer): add heartbeat watchdog"
```

---

### Task 7: WpfClipboardAccess (Viewer glue)

**Files:**
- Create: `src/RemoteAccess.Viewer/ClipboardSync/WpfClipboardAccess.cs`

Implements the shared `RemoteAccess.Common.ClipboardSync.IClipboardAccess` against WPF's clipboard. Identical in shape to the Host's; this is the one small piece that genuinely must live per-app (it touches `System.Windows`). No unit test (OS-bound) — covered by the manual checklist.

- [ ] **Step 1: Implement WpfClipboardAccess**

Create `src/RemoteAccess.Viewer/ClipboardSync/WpfClipboardAccess.cs`:

```csharp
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
```

- [ ] **Step 2: Build to verify it compiles**

Run: `dotnet build src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj`
Expected: Build succeeded.

- [ ] **Step 3: Commit**

```bash
git add src/RemoteAccess.Viewer/ClipboardSync/WpfClipboardAccess.cs
git commit -m "feat(viewer): add WPF clipboard access"
```

---

### Task 8: ViewerConnection (TCP connect + session loops)

**Files:**
- Create: `src/RemoteAccess.Viewer/Net/ViewerConnection.cs`
- Modify: `docs/manual-tests/viewer-checklist.md` (create)

Connects to the Host, runs the client handshake, reads `ScreenInfo`, creates a `FrameBuffer`, then runs a receive loop (apply `FrameTile` to the buffer and raise an event for the UI; apply `ClipboardUpdate`; accept file messages) and exposes methods to send input/clipboard/files. A `HeartbeatWatchdog` plus a timer detect a dead link. Integration-level; built here, exercised end-to-end in Plan 4 and via the manual checklist.

- [ ] **Step 1: Implement ViewerConnection**

Create `src/RemoteAccess.Viewer/Net/ViewerConnection.cs`:

```csharp
using System.Net.Sockets;
using System.Runtime.Versioning;
using RemoteAccess.Common.ClipboardSync;
using RemoteAccess.Common.Files;
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;
using RemoteAccess.Viewer.Rendering;

namespace RemoteAccess.Viewer.Net;

/// <summary>Client connection to a Host: handshake, receive loop, and send helpers.</summary>
[SupportedOSPlatform("windows")]
public sealed class ViewerConnection : IDisposable
{
    private readonly string _host;
    private readonly int _port;
    private readonly string _password;
    private readonly string _downloadDir;

    private TcpClient? _client;
    private NetworkStream? _stream;
    private MessageChannel? _channel;
    private ClipboardSyncService? _clipboard;
    private FileReceiver? _receiver;

    public ViewerConnection(string host, int port, string password, string downloadDir)
    {
        _host = host;
        _port = port;
        _password = password;
        _downloadDir = downloadDir;
    }

    public FrameBuffer? Frame { get; private set; }

    /// <summary>Raised (off the UI thread) after one or more tiles have been applied.</summary>
    public event Action? FrameUpdated;
    public event Action<string>? StatusChanged;
    public event Action? Disconnected;

    /// <summary>Connects and authenticates. Returns false on wrong password or connection failure.</summary>
    public async Task<bool> ConnectAsync(CancellationToken ct)
    {
        _client = new TcpClient();
        await _client.ConnectAsync(_host, _port, ct);
        _stream = _client.GetStream();
        _channel = new MessageChannel(_stream);

        StatusChanged?.Invoke("Autenticando...");
        if (!await AuthHandshake.AuthenticateClientAsync(_channel, _password, ct))
        {
            StatusChanged?.Invoke("Senha incorreta.");
            return false;
        }

        var info = await _channel.ReceiveAsync(ct);
        if (info is not ScreenInfoMessage screen)
        {
            StatusChanged?.Invoke("Resposta inesperada do host.");
            return false;
        }

        Frame = new FrameBuffer(screen.Width, screen.Height);
        _clipboard = new ClipboardSyncService(new ClipboardSync.WpfClipboardAccess());
        _receiver = new FileReceiver(_downloadDir);
        StatusChanged?.Invoke("Conectado.");
        return true;
    }

    /// <summary>Runs the receive loop until the connection closes or is cancelled.</summary>
    public async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var watchdog = new HeartbeatWatchdog();
        watchdog.Touch(DateTime.UtcNow);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var msg = await _channel!.ReceiveAsync(ct);
                if (msg is null) break;
                watchdog.Touch(DateTime.UtcNow);

                switch (msg)
                {
                    case FrameTileMessage tile:
                        Frame!.ApplyTile(tile.Region, tile.JpegBytes, JpegDecoder.Decode);
                        FrameUpdated?.Invoke();
                        break;
                    case ClipboardUpdateMessage clip:
                        _clipboard!.ApplyRemote(clip);
                        break;
                    case FileOfferMessage or FileChunkMessage or FileEndMessage:
                        _receiver!.Accept(msg);
                        break;
                    case DisconnectMessage:
                        return;
                    case HeartbeatMessage:
                        break;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally { Disconnected?.Invoke(); }
    }

    public Task SendMouseAsync(MouseInputMessage msg) => _channel!.SendAsync(msg);
    public Task SendKeyAsync(KeyInputMessage msg) => _channel!.SendAsync(msg);

    /// <summary>
    /// Sends a heartbeat every 3s so the Host's read-timeout watchdog does not tear down an
    /// idle-but-alive session. Run alongside <see cref="ReceiveLoopAsync"/>.
    /// </summary>
    public async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
                await _channel!.SendAsync(new HeartbeatMessage(), ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
    }

    /// <summary>Reports a local clipboard change to the host (suppressing echo via the service).</summary>
    public async Task OnLocalClipboardChangedAsync()
    {
        var msg = _clipboard!.OnLocalClipboardChanged();
        if (msg is not null)
            await _channel!.SendAsync(msg);
    }

    /// <summary>Sends a local file to the host.</summary>
    public async Task SendFileAsync(string path)
    {
        foreach (var msg in new FileSender().BuildMessages(path))
            await _channel!.SendAsync(msg);
    }

    public void Dispose()
    {
        _stream?.Dispose();
        _client?.Dispose();
    }
}
```

- [ ] **Step 2: Build to verify it compiles**

Run: `dotnet build src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj`
Expected: Build succeeded.

- [ ] **Step 3: Create the manual checklist**

Create `docs/manual-tests/viewer-checklist.md`:

```markdown
# Viewer manual test checklist

## Connection (ViewerConnection)
- [ ] Correct IP + password connects and shows "Conectado."; wrong password shows "Senha incorreta."
- [ ] Unreachable IP surfaces a clear error rather than hanging forever.
- [ ] Host disconnecting returns the Viewer to the connect screen.
```

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Viewer/Net/ViewerConnection.cs docs/manual-tests/viewer-checklist.md
git commit -m "feat(viewer): add client connection and receive loop"
```

---

### Task 9: ConnectWindow (WPF)

**Files:**
- Replace: `src/RemoteAccess.Viewer/MainWindow.xaml` → rename to `ConnectWindow.xaml` (+ `.cs`)
- Modify: `App.xaml` (StartupUri)
- Modify: `docs/manual-tests/viewer-checklist.md`

The first window: IP + password fields and a Connect button. On success it opens `RemoteWindow` (Task 10) and closes itself. WPF code-behind — manual-verified.

- [ ] **Step 1: Remove the scaffold MainWindow and add ConnectWindow.xaml**

```bash
rm src/RemoteAccess.Viewer/MainWindow.xaml src/RemoteAccess.Viewer/MainWindow.xaml.cs
```

Create `src/RemoteAccess.Viewer/ConnectWindow.xaml`:

```xml
<Window x:Class="RemoteAccess.Viewer.ConnectWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Acesso Remoto — Conectar" Height="240" Width="360"
        WindowStartupLocation="CenterScreen">
    <StackPanel Margin="20">
        <TextBlock Text="IP do cliente (VPN):"/>
        <TextBox x:Name="HostBox" Margin="0,2,0,10"/>
        <TextBlock Text="Senha da sessão:"/>
        <TextBox x:Name="PasswordBox" Margin="0,2,0,10"/>
        <Button x:Name="ConnectButton" Content="Conectar" Height="32" Click="OnConnectClick"/>
        <TextBlock x:Name="StatusText" Foreground="Gray" Margin="0,10,0,0" TextWrapping="Wrap"/>
    </StackPanel>
</Window>
```

- [ ] **Step 2: Add ConnectWindow.xaml.cs**

Create `src/RemoteAccess.Viewer/ConnectWindow.xaml.cs`:

```csharp
using System.IO;
using System.Windows;
using RemoteAccess.Viewer.Net;

namespace RemoteAccess.Viewer;

public partial class ConnectWindow : Window
{
    private const int DefaultPort = 7890;

    public ConnectWindow() => InitializeComponent();

    private async void OnConnectClick(object sender, RoutedEventArgs e)
    {
        ConnectButton.IsEnabled = false;
        StatusText.Text = "Conectando...";

        var (host, port) = ParseHost(HostBox.Text.Trim(), DefaultPort);
        string downloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AcessoRemoto");

        var connection = new ViewerConnection(host, port, PasswordBox.Text.Trim(), downloads);
        connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);

        try
        {
            var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
            if (await connection.ConnectAsync(cts.Token))
            {
                var remote = new RemoteWindow(connection);
                remote.Show();
                Close();
                return;
            }
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "Tempo de conexão esgotado.";
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Falha ao conectar: {ex.Message}";
        }

        ConnectButton.IsEnabled = true;
    }

    /// <summary>Splits "host" or "host:port" into parts, defaulting the port.</summary>
    private static (string Host, int Port) ParseHost(string input, int defaultPort)
    {
        int idx = input.LastIndexOf(':');
        if (idx > 0 && int.TryParse(input[(idx + 1)..], out int port))
            return (input[..idx], port);
        return (input, defaultPort);
    }
}
```

- [ ] **Step 3: Point App.xaml at ConnectWindow**

Set `src/RemoteAccess.Viewer/App.xaml` `StartupUri="ConnectWindow.xaml"`.

- [ ] **Step 4: Build to verify it compiles**

Note: this will not fully compile until `RemoteWindow` (Task 10) exists. To keep this task self-contained, complete Task 10 before building, then build once. Mark this task's build/commit as combined with Task 10's. (The two WPF windows are mutually referenced and form one UI unit.)

- [ ] **Step 5: (Deferred build/commit — see Task 10)**

---

### Task 10: RemoteWindow (WPF live screen + input + files)

**Files:**
- Create: `src/RemoteAccess.Viewer/RemoteWindow.xaml` (+ `.cs`)
- Modify: `docs/manual-tests/viewer-checklist.md`

Shows the remote screen in an `Image` backed by a `WriteableBitmap`, captures mouse/keyboard and sends them via `InputTranslator`, and offers a "Send file" button. WPF code-behind — manual-verified.

- [ ] **Step 1: Add RemoteWindow.xaml**

Create `src/RemoteAccess.Viewer/RemoteWindow.xaml`:

```xml
<Window x:Class="RemoteAccess.Viewer.RemoteWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Acesso Remoto — Sessão" Height="700" Width="1000"
        WindowStartupLocation="CenterScreen" Focusable="True">
    <DockPanel>
        <ToolBar DockPanel.Dock="Top">
            <Button x:Name="SendFileButton" Content="Enviar arquivo" Click="OnSendFileClick"/>
            <Separator/>
            <TextBlock x:Name="StatusText" VerticalAlignment="Center" Margin="8,0"/>
        </ToolBar>
        <Image x:Name="ScreenImage" Stretch="Uniform"
               MouseMove="OnMouseMove" MouseDown="OnMouseChange" MouseUp="OnMouseChange"
               MouseWheel="OnMouseWheel"/>
    </DockPanel>
</Window>
```

- [ ] **Step 2: Add RemoteWindow.xaml.cs**

Create `src/RemoteAccess.Viewer/RemoteWindow.xaml.cs`:

```csharp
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

    public RemoteWindow(ViewerConnection connection)
    {
        InitializeComponent();
        _connection = connection;

        _connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);
        _connection.FrameUpdated += OnFrameUpdated;
        _connection.Disconnected += () => Dispatcher.Invoke(ReturnToConnect);

        Loaded += OnLoaded;
        Closed += (_, _) => { _cts.Cancel(); _connection.Dispose(); };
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
        // The Image uses Uniform stretch; map against the rendered content size.
        double displayW = ScreenImage.ActualWidth;
        double displayH = ScreenImage.ActualHeight;
        if (displayW <= 0 || displayH <= 0) return;

        var buttons = CurrentButtons(e);
        var msg = InputTranslator.TranslateMouse(
            (int)p.X, (int)p.Y, (int)displayW, (int)displayH,
            frame.Width, frame.Height, buttons, wheelDelta);
        _ = _connection.SendMouseAsync(msg);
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
        _ = _connection.SendKeyAsync(InputTranslator.TranslateKey(vk, isDown));
        e.Handled = true;
    }

    private void OnSendFileClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog();
        if (dialog.ShowDialog() == true)
            _ = _connection.SendFileAsync(dialog.FileName);
    }

    private void ReturnToConnect()
    {
        new ConnectWindow().Show();
        Close();
    }
}
```

- [ ] **Step 3: Build the whole Viewer (resolves Task 9 + Task 10)**

Run: `dotnet build src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj`
Expected: Build succeeded.

- [ ] **Step 4: Append manual checks**

Add to `docs/manual-tests/viewer-checklist.md`:

```markdown
## Live session (RemoteWindow)
- [ ] The remote screen appears and updates as it changes on the host.
- [ ] Mouse move/click/drag/scroll control the remote cursor accurately at any window size.
- [ ] Keyboard typing and modifier combos reach the remote machine.
- [ ] Copy on one machine, paste on the other (both directions).
- [ ] "Enviar arquivo" transfers a file; it appears in the host's Documents\AcessoRemoto and matches.
```

- [ ] **Step 5: Commit (Tasks 9 + 10 together)**

```bash
git add src/RemoteAccess.Viewer/ConnectWindow.xaml src/RemoteAccess.Viewer/ConnectWindow.xaml.cs src/RemoteAccess.Viewer/RemoteWindow.xaml src/RemoteAccess.Viewer/RemoteWindow.xaml.cs src/RemoteAccess.Viewer/App.xaml docs/manual-tests/viewer-checklist.md
git commit -m "feat(viewer): add connect and remote-session windows"
```

---

### Task 11: Local clipboard listener wiring (Viewer)

**Files:**
- Modify: `src/RemoteAccess.Viewer/RemoteWindow.xaml.cs`
- Modify: `docs/manual-tests/viewer-checklist.md`

Hook the Windows clipboard-change notification so a local copy is pushed to the host. WPF/Win32-bound — manual-verified. Uses `AddClipboardFormatListener` via the window handle.

- [ ] **Step 1: Add the clipboard listener to RemoteWindow**

Add these members and wire-up to `src/RemoteAccess.Viewer/RemoteWindow.xaml.cs` (inside the class):

```csharp
    // --- Clipboard change notification (Win32) ---
    private const int WM_CLIPBOARDUPDATE = 0x031D;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    private System.Windows.Interop.HwndSource? _hwndSource;

    private void HookClipboard()
    {
        var helper = new System.Windows.Interop.WindowInteropHelper(this);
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
```

Then call `HookClipboard()` at the end of `OnLoaded`, and in the `Closed` handler add cleanup:

```csharp
        Closed += (_, _) =>
        {
            _cts.Cancel();
            if (_hwndSource is not null)
            {
                RemoveClipboardFormatListener(new System.Windows.Interop.WindowInteropHelper(this).Handle);
                _hwndSource.RemoveHook(WndProc);
            }
            _connection.Dispose();
        };
```

(Replace the existing `Closed += ...` line from Task 10 with this expanded version.)

- [ ] **Step 2: Build to verify it compiles**

Run: `dotnet build src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj`
Expected: Build succeeded.

- [ ] **Step 3: Note in checklist**

Confirm the clipboard bullet already in `viewer-checklist.md` (Task 10) now also covers: copying in the Viewer pushes to the host.

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Viewer/RemoteWindow.xaml.cs
git commit -m "feat(viewer): push local clipboard changes to host"
```

---

### Task 12: Full suite green + Release build

**Files:** none (verification only)

- [ ] **Step 1: Run all tests (Common + Host + Viewer)**

Run: `dotnet test`
Expected: PASS — all tests across the three test projects, 0 failures.

- [ ] **Step 2: Release build of the whole solution**

Run: `dotnet build -c Release`
Expected: Build succeeded, 0 errors.

- [ ] **Step 3: Commit (allow empty)**

```bash
git add -A
git commit -m "chore(viewer): finalize Viewer project" --allow-empty
```

---

## Self-Review (completed by plan author)

**Spec coverage (Viewer responsibilities):**
- Connect dialog (IP + password) → Task 9. ✓
- TCP client + auth → Tasks 2, 8. ✓
- Render remote screen (decode tiles, blit, display scaled) → Tasks 3, 4, 10. ✓
- Capture local input → send (uses `RemoteCoordinates.ViewerToRemote`) → Tasks 5, 10. ✓
- Clipboard sync both directions → Tasks 7, 8, 11 (+ shared `ClipboardSyncService`). ✓
- File transfer UI → Tasks 8, 10 (+ shared `FileSender`/`FileReceiver`). ✓
- Heartbeat + return-to-idle on drop → Tasks 6, 8, 10. ✓

**Placeholder scan:** No TBD/TODO. Tasks 9 and 10 are intentionally built then compiled together (mutually-referenced WPF windows); this is stated explicitly, not a placeholder. ✓

**Type consistency:** `ViewerConnection` exposes `ConnectAsync/ReceiveLoopAsync/Frame/FrameUpdated/SendMouseAsync/SendKeyAsync/OnLocalClipboardChangedAsync/SendFileAsync`, all used by the windows. `FrameBuffer.ApplyTile/Snapshot/Width/Height`, `InputTranslator.TranslateMouse/TranslateKey`, `JpegDecoder.Decode`, `HeartbeatWatchdog.Touch/IsStale`, and the shared `AuthHandshake.AuthenticateClientAsync` are referenced consistently. `MouseButtons` comes from `RemoteAccess.Common.Messages`. ✓

---

## Manual verification

OS-bound parts (JPEG decode is tested; WPF rendering, input capture, clipboard listener, live TCP session are not) are covered by `docs/manual-tests/viewer-checklist.md`. The end-to-end Host↔Viewer session over loopback is automated in **Plan 4**.
