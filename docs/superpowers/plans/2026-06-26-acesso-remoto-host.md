# RemoteAccess.Host Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the `RemoteAccess.Host` Windows app that runs on the client's machine: it shows the VPN IP + a session password, accepts one authenticated TCP connection, streams the screen, injects received mouse/keyboard input, syncs the clipboard, and transfers files.

**Architecture:** A `net8.0-windows` WPF app referencing `RemoteAccess.Common`. Pure/orchestration logic (password generation, change detection, frame streaming pipeline, file chunking/reassembly, auth handshake) is unit-tested. OS-bound glue (GDI screen capture, `SendInput`, clipboard listener, WPF window) is implemented behind interfaces and verified with a manual checklist.

**Tech Stack:** C# / .NET 8 (`net8.0-windows`), WPF, `System.Drawing.Common` (GDI capture + JPEG encoding), Win32 P/Invoke (`SendInput`, clipboard), xUnit (hand-written fakes — no mocking library needed).

This is **Plan 2 of 4**. It depends on **Plan 1 (`RemoteAccess.Common`)**, which is merged to `master` and provides: `Protocol.Encode/ReadAsync`, `MessageCodec.Decode`, all message records, `IMessage`, `MessageType`, `PixelRect`, `Tiling.TilesForRegion/DistinctTiles`, `RemoteCoordinates.ToAbsolute`, `ClipboardGuard`, `Hashing.Sha256Hex`.

> **Capture strategy note (deviation from spec, intentional):** The spec named DXGI Desktop Duplication as primary with GDI fallback. This plan ships **GDI capture first** (simple, reliable, works in VMs/RDP) behind an `IScreenCapturer` interface, with **per-tile hash diffing** for change detection (GDI gives no dirty rects). DXGI is a future drop-in implementation of the same interface. This gets a working Host sooner and puts the change-detection logic under unit test.

---

## File Structure

```
src/RemoteAccess.Host/
  RemoteAccess.Host.csproj         # net8.0-windows, WPF
  App.xaml / App.xaml.cs           # WPF entry
  MainWindow.xaml / .xaml.cs       # status UI: IP list, password, state, disconnect
  Session/
    SessionPassword.cs             # random session password generator
    LocalAddresses.cs              # enumerate local IPv4 addresses to display
  Capture/
    IScreenCapturer.cs             # ScreenInfo + CaptureTiles abstraction
    GdiScreenCapturer.cs           # GDI CopyFromScreen implementation
    CapturedTile.cs                # a tile rect + its raw BGRA pixels
    TileHasher.cs                  # fast hash of a tile's pixel bytes
    FrameDiffer.cs                 # previous-vs-current tile hashes -> changed indices
    JpegEncoder.cs                 # encode a CapturedTile to JPEG bytes
    FrameStreamer.cs               # orchestrates capture->diff->encode->FrameTileMessage
  Input/
    InputInjector.cs               # SendInput for mouse/keyboard (uses RemoteCoordinates)
    Win32Input.cs                  # P/Invoke definitions for SendInput
  ClipboardSync/
    WpfClipboardAccess.cs          # System.Windows.Clipboard implementation (Host-only glue)
  Net/
    HostConnection.cs              # TCP listener, accept, handshake, dispatch loop, heartbeat

# Shared units added to RemoteAccess.Common by this plan (used by Viewer too):
src/RemoteAccess.Common/
  Net/MessageChannel.cs            # send/receive IMessage over a Stream (wraps Protocol)
  Net/AuthHandshake.cs             # password validation (server side here; client added in Plan 3)
  Files/FileSender.cs              # chunk a file into FileOffer/FileChunk/FileEnd
  Files/FileReceiver.cs            # reassemble chunks to disk, verify checksum
  ClipboardSync/IClipboardAccess.cs    # get/set clipboard text abstraction
  ClipboardSync/ClipboardSyncService.cs # uses ClipboardGuard; emits/applies ClipboardUpdate
tests/RemoteAccess.Host.Tests/
  RemoteAccess.Host.Tests.csproj
  (mirrored test files for the unit-testable units)
docs/manual-tests/host-checklist.md  # manual verification for OS-bound parts
```

---

### Task 1: Host project scaffold

**Files:**
- Create: `src/RemoteAccess.Host/RemoteAccess.Host.csproj`
- Create: `tests/RemoteAccess.Host.Tests/RemoteAccess.Host.Tests.csproj`
- Modify: `RemoteAccess.slnx` (add both projects)

- [ ] **Step 1: Create the WPF app and test projects**

Run from repo root:

```bash
dotnet new wpf -n RemoteAccess.Host -o src/RemoteAccess.Host
dotnet new xunit -n RemoteAccess.Host.Tests -o tests/RemoteAccess.Host.Tests
dotnet sln add src/RemoteAccess.Host/RemoteAccess.Host.csproj
dotnet sln add tests/RemoteAccess.Host.Tests/RemoteAccess.Host.Tests.csproj
dotnet add src/RemoteAccess.Host/RemoteAccess.Host.csproj reference src/RemoteAccess.Common/RemoteAccess.Common.csproj
dotnet add tests/RemoteAccess.Host.Tests/RemoteAccess.Host.Tests.csproj reference src/RemoteAccess.Host/RemoteAccess.Host.csproj
dotnet add src/RemoteAccess.Host/RemoteAccess.Host.csproj package System.Drawing.Common
```

- [ ] **Step 2: Fix target frameworks**

Set `src/RemoteAccess.Host/RemoteAccess.Host.csproj` to:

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

Set the test project `<TargetFramework>` to `net8.0-windows` (it needs `System.Windows.Clipboard` and `System.Drawing` types referenced by the code under test).

- [ ] **Step 3: Delete the placeholder test**

```bash
rm tests/RemoteAccess.Host.Tests/UnitTest1.cs
```

- [ ] **Step 4: Build and test to verify the scaffold**

Run: `dotnet build` then `dotnet test tests/RemoteAccess.Host.Tests/RemoteAccess.Host.Tests.csproj`
Expected: Build succeeded; test run reports 0 tests (no failures).

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Host tests/RemoteAccess.Host.Tests RemoteAccess.slnx
git commit -m "chore(host): scaffold WPF Host project and tests"
```

---

### Task 2: SessionPassword generator

**Files:**
- Create: `src/RemoteAccess.Host/Session/SessionPassword.cs`
- Test: `tests/RemoteAccess.Host.Tests/Session/SessionPasswordTests.cs`

A session password is a fresh random string the client reads to the operator. Default: 6 digits (easy to read aloud), using a cryptographic RNG.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Host.Tests/Session/SessionPasswordTests.cs`:

```csharp
using RemoteAccess.Host.Session;

namespace RemoteAccess.Host.Tests.Session;

public class SessionPasswordTests
{
    [Fact]
    public void Generate_Returns_Requested_Length_Of_Digits()
    {
        string pwd = SessionPassword.Generate(6);
        Assert.Equal(6, pwd.Length);
        Assert.All(pwd, c => Assert.InRange(c, '0', '9'));
    }

    [Fact]
    public void Generate_Produces_Different_Values()
    {
        var values = new HashSet<string>();
        for (int i = 0; i < 50; i++)
            values.Add(SessionPassword.Generate(6));
        // Astronomically unlikely to collide into a tiny set if RNG works.
        Assert.True(values.Count > 40);
    }

    [Fact]
    public void Generate_Rejects_NonPositive_Length()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => SessionPassword.Generate(0));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter SessionPasswordTests`
Expected: FAIL — `SessionPassword` does not exist.

- [ ] **Step 3: Implement SessionPassword**

Create `src/RemoteAccess.Host/Session/SessionPassword.cs`:

```csharp
using System.Security.Cryptography;

namespace RemoteAccess.Host.Session;

/// <summary>Generates a fresh random numeric session password.</summary>
public static class SessionPassword
{
    public static string Generate(int length = 6)
    {
        if (length <= 0)
            throw new ArgumentOutOfRangeException(nameof(length));

        var chars = new char[length];
        for (int i = 0; i < length; i++)
            chars[i] = (char)('0' + RandomNumberGenerator.GetInt32(10));
        return new string(chars);
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter SessionPasswordTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Host/Session/SessionPassword.cs tests/RemoteAccess.Host.Tests/Session/SessionPasswordTests.cs
git commit -m "feat(host): add session password generator"
```

---

### Task 3: LocalAddresses (display VPN IPs)

**Files:**
- Create: `src/RemoteAccess.Host/Session/LocalAddresses.cs`
- Test: `tests/RemoteAccess.Host.Tests/Session/LocalAddressesTests.cs`

The UI shows the machine's IPv4 addresses so the client can read the VPN IP to the operator. The address-formatting/filtering logic is unit-tested; the OS call that lists interfaces is injected.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Host.Tests/Session/LocalAddressesTests.cs`:

```csharp
using System.Net;
using RemoteAccess.Host.Session;

namespace RemoteAccess.Host.Tests.Session;

public class LocalAddressesTests
{
    [Fact]
    public void FilterDisplayable_Keeps_Ipv4_Drops_Loopback()
    {
        var input = new[]
        {
            IPAddress.Parse("127.0.0.1"),
            IPAddress.Parse("10.8.0.3"),     // typical VPN
            IPAddress.Parse("192.168.1.5"),
            IPAddress.IPv6Loopback,
        };

        var result = LocalAddresses.FilterDisplayable(input);

        Assert.Equal(new[] { "10.8.0.3", "192.168.1.5" }, result);
    }

    [Fact]
    public void FilterDisplayable_Returns_Empty_When_Only_Loopback()
    {
        var result = LocalAddresses.FilterDisplayable(new[] { IPAddress.Loopback });
        Assert.Empty(result);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter LocalAddressesTests`
Expected: FAIL — `LocalAddresses` does not exist.

- [ ] **Step 3: Implement LocalAddresses**

Create `src/RemoteAccess.Host/Session/LocalAddresses.cs`:

```csharp
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace RemoteAccess.Host.Session;

/// <summary>Lists local IPv4 addresses for display so the client can read the VPN IP.</summary>
public static class LocalAddresses
{
    /// <summary>Keeps non-loopback IPv4 addresses, formatted as strings, in input order.</summary>
    public static IReadOnlyList<string> FilterDisplayable(IEnumerable<IPAddress> addresses)
    {
        var result = new List<string>();
        foreach (var addr in addresses)
        {
            if (addr.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(addr))
                result.Add(addr.ToString());
        }
        return result;
    }

    /// <summary>Reads the machine's current IPv4 addresses from active interfaces.</summary>
    public static IReadOnlyList<string> GetDisplayable()
    {
        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .Where(ni => ni.OperationalStatus == OperationalStatus.Up)
            .SelectMany(ni => ni.GetIPProperties().UnicastAddresses)
            .Select(ua => ua.Address);
        return FilterDisplayable(addresses);
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter LocalAddressesTests`
Expected: PASS, 2 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Host/Session/LocalAddresses.cs tests/RemoteAccess.Host.Tests/Session/LocalAddressesTests.cs
git commit -m "feat(host): add local IPv4 address listing"
```

---

### Task 4: Capture abstractions (IScreenCapturer, CapturedTile)

**Files:**
- Create: `src/RemoteAccess.Host/Capture/CapturedTile.cs`
- Create: `src/RemoteAccess.Host/Capture/IScreenCapturer.cs`

Infrastructure for the capture pipeline. No test of its own — exercised by Tasks 5–8.

- [ ] **Step 1: Create CapturedTile**

Create `src/RemoteAccess.Host/Capture/CapturedTile.cs`:

```csharp
using RemoteAccess.Common;

namespace RemoteAccess.Host.Capture;

/// <summary>A captured screen tile: its position/size and raw 32bpp BGRA pixels (row-major).</summary>
public sealed record CapturedTile(PixelRect Region, byte[] Bgra);
```

- [ ] **Step 2: Create IScreenCapturer**

Create `src/RemoteAccess.Host/Capture/IScreenCapturer.cs`:

```csharp
using RemoteAccess.Common;

namespace RemoteAccess.Host.Capture;

/// <summary>Captures the primary screen as a grid of tiles.</summary>
public interface IScreenCapturer
{
    /// <summary>Current primary screen size in pixels.</summary>
    (int Width, int Height) ScreenSize { get; }

    /// <summary>Captures the whole screen and returns it split into <paramref name="tileSize"/> tiles.</summary>
    IReadOnlyList<CapturedTile> CaptureTiles(int tileSize);
}
```

- [ ] **Step 3: Build to verify it compiles**

Run: `dotnet build src/RemoteAccess.Host/RemoteAccess.Host.csproj`
Expected: Build succeeded.

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Host/Capture/CapturedTile.cs src/RemoteAccess.Host/Capture/IScreenCapturer.cs
git commit -m "feat(host): add capture abstractions"
```

---

### Task 5: TileHasher

**Files:**
- Create: `src/RemoteAccess.Host/Capture/TileHasher.cs`
- Test: `tests/RemoteAccess.Host.Tests/Capture/TileHasherTests.cs`

A fast non-cryptographic hash (FNV-1a 64-bit) of a tile's pixels, used to detect whether a tile changed between frames.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Host.Tests/Capture/TileHasherTests.cs`:

```csharp
using RemoteAccess.Host.Capture;

namespace RemoteAccess.Host.Tests.Capture;

public class TileHasherTests
{
    [Fact]
    public void Identical_Bytes_Hash_Equal()
    {
        byte[] a = { 1, 2, 3, 4, 5 };
        byte[] b = { 1, 2, 3, 4, 5 };
        Assert.Equal(TileHasher.Hash(a), TileHasher.Hash(b));
    }

    [Fact]
    public void Different_Bytes_Hash_Different()
    {
        byte[] a = { 1, 2, 3, 4, 5 };
        byte[] b = { 1, 2, 3, 4, 6 };
        Assert.NotEqual(TileHasher.Hash(a), TileHasher.Hash(b));
    }

    [Fact]
    public void Empty_Is_Stable()
    {
        Assert.Equal(TileHasher.Hash(Array.Empty<byte>()), TileHasher.Hash(Array.Empty<byte>()));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter TileHasherTests`
Expected: FAIL — `TileHasher` does not exist.

- [ ] **Step 3: Implement TileHasher**

Create `src/RemoteAccess.Host/Capture/TileHasher.cs`:

```csharp
namespace RemoteAccess.Host.Capture;

/// <summary>FNV-1a 64-bit hash of a byte span. Fast, non-cryptographic; for change detection only.</summary>
public static class TileHasher
{
    private const ulong Offset = 14695981039346656037;
    private const ulong Prime = 1099511628211;

    public static ulong Hash(ReadOnlySpan<byte> data)
    {
        ulong hash = Offset;
        foreach (byte b in data)
        {
            hash ^= b;
            hash *= Prime;
        }
        return hash;
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter TileHasherTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Host/Capture/TileHasher.cs tests/RemoteAccess.Host.Tests/Capture/TileHasherTests.cs
git commit -m "feat(host): add FNV-1a tile hasher"
```

---

### Task 6: FrameDiffer

**Files:**
- Create: `src/RemoteAccess.Host/Capture/FrameDiffer.cs`
- Test: `tests/RemoteAccess.Host.Tests/Capture/FrameDifferTests.cs`

Tracks the previous frame's per-tile hashes (keyed by the tile's top-left X/Y) and returns which of the current tiles changed. A tile never seen before counts as changed (so the first frame sends everything).

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Host.Tests/Capture/FrameDifferTests.cs`:

```csharp
using RemoteAccess.Common;
using RemoteAccess.Host.Capture;

namespace RemoteAccess.Host.Tests.Capture;

public class FrameDifferTests
{
    private static CapturedTile Tile(int x, int y, params byte[] pixels) =>
        new(new PixelRect(x, y, 1, 1), pixels);

    [Fact]
    public void First_Frame_Reports_All_Tiles_Changed()
    {
        var differ = new FrameDiffer();
        var tiles = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };

        var changed = differ.ChangedTiles(tiles);

        Assert.Equal(2, changed.Count);
    }

    [Fact]
    public void Unchanged_Tiles_Are_Not_Reported_Second_Time()
    {
        var differ = new FrameDiffer();
        var frame1 = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };
        differ.ChangedTiles(frame1);

        // Same pixels => nothing changed.
        var frame2 = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };
        var changed = differ.ChangedTiles(frame2);

        Assert.Empty(changed);
    }

    [Fact]
    public void Only_The_Modified_Tile_Is_Reported()
    {
        var differ = new FrameDiffer();
        differ.ChangedTiles(new[] { Tile(0, 0, 1), Tile(256, 0, 2) });

        var changed = differ.ChangedTiles(new[] { Tile(0, 0, 1), Tile(256, 0, 99) });

        Assert.Single(changed);
        Assert.Equal(256, changed[0].Region.X);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter FrameDifferTests`
Expected: FAIL — `FrameDiffer` does not exist.

- [ ] **Step 3: Implement FrameDiffer**

Create `src/RemoteAccess.Host/Capture/FrameDiffer.cs`:

```csharp
namespace RemoteAccess.Host.Capture;

/// <summary>Returns the tiles whose pixels changed since the previous frame.</summary>
public sealed class FrameDiffer
{
    private readonly Dictionary<(int X, int Y), ulong> _previous = new();

    public IReadOnlyList<CapturedTile> ChangedTiles(IReadOnlyList<CapturedTile> current)
    {
        var changed = new List<CapturedTile>();
        foreach (var tile in current)
        {
            var key = (tile.Region.X, tile.Region.Y);
            ulong hash = TileHasher.Hash(tile.Bgra);
            if (!_previous.TryGetValue(key, out ulong prev) || prev != hash)
            {
                changed.Add(tile);
                _previous[key] = hash;
            }
        }
        return changed;
    }

    /// <summary>Forget all history so the next frame is treated as fully new (e.g. after a resolution change).</summary>
    public void Reset() => _previous.Clear();
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter FrameDifferTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Host/Capture/FrameDiffer.cs tests/RemoteAccess.Host.Tests/Capture/FrameDifferTests.cs
git commit -m "feat(host): add per-tile frame differ"
```

---

### Task 7: JpegEncoder

**Files:**
- Create: `src/RemoteAccess.Host/Capture/JpegEncoder.cs`
- Test: `tests/RemoteAccess.Host.Tests/Capture/JpegEncoderTests.cs`

Encodes a `CapturedTile`'s BGRA pixels to JPEG bytes via `System.Drawing`. The test builds a tile from a known bitmap and asserts the output is a valid JPEG that decodes back to the original dimensions.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Host.Tests/Capture/JpegEncoderTests.cs`:

```csharp
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using RemoteAccess.Common;
using RemoteAccess.Host.Capture;

namespace RemoteAccess.Host.Tests.Capture;

public class JpegEncoderTests
{
    private static CapturedTile MakeTile(int width, int height)
    {
        // Solid red BGRA buffer.
        var bgra = new byte[width * height * 4];
        for (int i = 0; i < bgra.Length; i += 4)
        {
            bgra[i + 0] = 0;     // B
            bgra[i + 1] = 0;     // G
            bgra[i + 2] = 255;   // R
            bgra[i + 3] = 255;   // A
        }
        return new CapturedTile(new PixelRect(0, 0, width, height), bgra);
    }

    [Fact]
    public void Encode_Produces_Jpeg_Magic_Bytes()
    {
        byte[] jpeg = JpegEncoder.Encode(MakeTile(32, 16), quality: 75);

        // JPEG starts with FF D8 FF.
        Assert.True(jpeg.Length > 3);
        Assert.Equal(0xFF, jpeg[0]);
        Assert.Equal(0xD8, jpeg[1]);
        Assert.Equal(0xFF, jpeg[2]);
    }

    [Fact]
    public void Encoded_Jpeg_Decodes_To_Original_Dimensions()
    {
        byte[] jpeg = JpegEncoder.Encode(MakeTile(40, 24), quality: 75);

        using var ms = new MemoryStream(jpeg);
        using var decoded = new Bitmap(ms);
        Assert.Equal(40, decoded.Width);
        Assert.Equal(24, decoded.Height);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter JpegEncoderTests`
Expected: FAIL — `JpegEncoder` does not exist.

- [ ] **Step 3: Implement JpegEncoder**

Create `src/RemoteAccess.Host/Capture/JpegEncoder.cs`:

```csharp
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace RemoteAccess.Host.Capture;

/// <summary>Encodes a captured tile's BGRA pixels to JPEG bytes.</summary>
[SupportedOSPlatform("windows")]
public static class JpegEncoder
{
    private static readonly ImageCodecInfo JpegCodec =
        ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

    public static byte[] Encode(CapturedTile tile, int quality)
    {
        int w = tile.Region.Width;
        int h = tile.Region.Height;

        using var bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        var rect = new Rectangle(0, 0, w, h);
        BitmapData data = bitmap.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try
        {
            // Copy BGRA rows into the bitmap, respecting its stride.
            int rowBytes = w * 4;
            for (int y = 0; y < h; y++)
            {
                Marshal.Copy(tile.Bgra, y * rowBytes, data.Scan0 + y * data.Stride, rowBytes);
            }
        }
        finally
        {
            bitmap.UnlockBits(data);
        }

        using var encoderParams = new EncoderParameters(1);
        encoderParams.Param[0] = new EncoderParameter(Encoder.Quality, (long)quality);

        using var ms = new MemoryStream();
        bitmap.Save(ms, JpegCodec, encoderParams);
        return ms.ToArray();
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter JpegEncoderTests`
Expected: PASS, 2 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Host/Capture/JpegEncoder.cs tests/RemoteAccess.Host.Tests/Capture/JpegEncoderTests.cs
git commit -m "feat(host): add JPEG tile encoder"
```

---

### Task 8: FrameStreamer (capture → diff → encode → messages)

**Files:**
- Create: `src/RemoteAccess.Host/Capture/FrameStreamer.cs`
- Test: `tests/RemoteAccess.Host.Tests/Capture/FrameStreamerTests.cs`

Orchestrates one frame: ask the capturer for tiles, ask the differ which changed, encode each changed tile, and return one `FrameTileMessage` per changed tile. The capturer and encoder are injected so the orchestration is testable with a fake capturer (no real screen).

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Host.Tests/Capture/FrameStreamerTests.cs`:

```csharp
using RemoteAccess.Common;
using RemoteAccess.Common.Messages;
using RemoteAccess.Host.Capture;

namespace RemoteAccess.Host.Tests.Capture;

public class FrameStreamerTests
{
    private sealed class FakeCapturer : IScreenCapturer
    {
        private readonly Queue<IReadOnlyList<CapturedTile>> _frames;
        public FakeCapturer(params IReadOnlyList<CapturedTile>[] frames) => _frames = new(frames);
        public (int Width, int Height) ScreenSize => (512, 256);
        public IReadOnlyList<CapturedTile> CaptureTiles(int tileSize) => _frames.Dequeue();
    }

    private static CapturedTile Tile(int x, int y, byte marker) =>
        new(new PixelRect(x, y, 2, 1), new byte[] { marker, marker, marker, marker, marker, marker, marker, marker });

    [Fact]
    public void First_Frame_Emits_A_Message_Per_Tile()
    {
        var capturer = new FakeCapturer(new[] { Tile(0, 0, 1), Tile(256, 0, 2) });
        // Encoder stub: returns the tile's first byte so we can identify it.
        var streamer = new FrameStreamer(capturer, tileSize: 256, quality: 75,
            encode: tile => new[] { tile.Bgra[0] });

        var messages = streamer.NextFrame();

        Assert.Equal(2, messages.Count);
        Assert.All(messages, m => Assert.Equal(MessageType.FrameTile, m.Type));
    }

    [Fact]
    public void Second_Identical_Frame_Emits_Nothing()
    {
        var frame = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };
        var same = new[] { Tile(0, 0, 1), Tile(256, 0, 2) };
        var capturer = new FakeCapturer(frame, same);
        var streamer = new FrameStreamer(capturer, 256, 75, tile => tile.Bgra);

        streamer.NextFrame();
        var second = streamer.NextFrame();

        Assert.Empty(second);
    }

    [Fact]
    public void Message_Carries_Tile_Region_And_Encoded_Bytes()
    {
        var capturer = new FakeCapturer(new[] { Tile(256, 0, 7) });
        var streamer = new FrameStreamer(capturer, 256, 75, tile => new byte[] { tile.Bgra[0], 0xAB });

        var msg = (FrameTileMessage)streamer.NextFrame().Single();

        Assert.Equal(new PixelRect(256, 0, 2, 1), msg.Region);
        Assert.Equal(new byte[] { 7, 0xAB }, msg.JpegBytes);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter FrameStreamerTests`
Expected: FAIL — `FrameStreamer` does not exist.

- [ ] **Step 3: Implement FrameStreamer**

Create `src/RemoteAccess.Host/Capture/FrameStreamer.cs`:

```csharp
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Host.Capture;

/// <summary>Turns one screen capture into FrameTile messages for the tiles that changed.</summary>
public sealed class FrameStreamer
{
    private readonly IScreenCapturer _capturer;
    private readonly int _tileSize;
    private readonly int _quality;
    private readonly Func<CapturedTile, byte[]> _encode;
    private readonly FrameDiffer _differ = new();

    /// <param name="encode">Encodes a tile to bytes. Defaults to JPEG; injectable for testing.</param>
    public FrameStreamer(IScreenCapturer capturer, int tileSize, int quality,
        Func<CapturedTile, byte[]>? encode = null)
    {
        _capturer = capturer;
        _tileSize = tileSize;
        _quality = quality;
        _encode = encode ?? (tile => JpegEncoder.Encode(tile, quality));
    }

    /// <summary>Captures, diffs, and returns one FrameTileMessage per changed tile.</summary>
    public IReadOnlyList<FrameTileMessage> NextFrame()
    {
        var tiles = _capturer.CaptureTiles(_tileSize);
        var changed = _differ.ChangedTiles(tiles);

        var messages = new List<FrameTileMessage>(changed.Count);
        foreach (var tile in changed)
            messages.Add(new FrameTileMessage(tile.Region, _encode(tile)));
        return messages;
    }

    /// <summary>Forces the next frame to be treated as fully new.</summary>
    public void ResetDiff() => _differ.Reset();
}
```

Note: the `JpegEncoder` default references a `[SupportedOSPlatform("windows")]` API; the Host project targets `net8.0-windows`, so this is fine.

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter FrameStreamerTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Host/Capture/FrameStreamer.cs tests/RemoteAccess.Host.Tests/Capture/FrameStreamerTests.cs
git commit -m "feat(host): add frame streamer orchestration"
```

---

### Task 9: GdiScreenCapturer (OS-bound, manual verify)

**Files:**
- Create: `src/RemoteAccess.Host/Capture/GdiScreenCapturer.cs`
- Modify: `docs/manual-tests/host-checklist.md` (create)

This is the GDI implementation of `IScreenCapturer`. It cannot be meaningfully unit-tested (it reads the real screen), so it is verified manually. Keep it small and rely on the tested pipeline around it.

- [ ] **Step 1: Implement GdiScreenCapturer**

Create `src/RemoteAccess.Host/Capture/GdiScreenCapturer.cs`:

```csharp
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using RemoteAccess.Common;

namespace RemoteAccess.Host.Capture;

/// <summary>Captures the primary screen with GDI (BitBlt via Graphics.CopyFromScreen).</summary>
[SupportedOSPlatform("windows")]
public sealed class GdiScreenCapturer : IScreenCapturer, IDisposable
{
    private Bitmap _bitmap;
    private Graphics _graphics;

    public GdiScreenCapturer()
    {
        var (w, h) = ReadPrimaryScreenSize();
        _bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        _graphics = Graphics.FromImage(_bitmap);
    }

    public (int Width, int Height) ScreenSize => (_bitmap.Width, _bitmap.Height);

    public IReadOnlyList<CapturedTile> CaptureTiles(int tileSize)
    {
        EnsureSizeCurrent();

        _graphics.CopyFromScreen(0, 0, 0, 0, _bitmap.Size, CopyPixelOperation.SourceCopy);

        int w = _bitmap.Width, h = _bitmap.Height;
        var tiles = Tiling.TilesForRegion(new PixelRect(0, 0, w, h), tileSize, w, h);

        BitmapData data = _bitmap.LockBits(new Rectangle(0, 0, w, h),
            ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            var result = new List<CapturedTile>(tiles.Count);
            foreach (var tile in tiles)
            {
                var bgra = new byte[tile.Width * tile.Height * 4];
                int rowBytes = tile.Width * 4;
                for (int row = 0; row < tile.Height; row++)
                {
                    IntPtr src = data.Scan0 + (tile.Y + row) * data.Stride + tile.X * 4;
                    Marshal.Copy(src, bgra, row * rowBytes, rowBytes);
                }
                result.Add(new CapturedTile(tile, bgra));
            }
            return result;
        }
        finally
        {
            _bitmap.UnlockBits(data);
        }
    }

    private void EnsureSizeCurrent()
    {
        var (w, h) = ReadPrimaryScreenSize();
        if (w == _bitmap.Width && h == _bitmap.Height)
            return;
        _graphics.Dispose();
        _bitmap.Dispose();
        _bitmap = new Bitmap(w, h, PixelFormat.Format32bppArgb);
        _graphics = Graphics.FromImage(_bitmap);
    }

    private static (int Width, int Height) ReadPrimaryScreenSize()
    {
        int w = GetSystemMetrics(SM_CXSCREEN);
        int h = GetSystemMetrics(SM_CYSCREEN);
        return (w, h);
    }

    public void Dispose()
    {
        _graphics.Dispose();
        _bitmap.Dispose();
    }

    private const int SM_CXSCREEN = 0;
    private const int SM_CYSCREEN = 1;

    [DllImport("user32.dll")]
    private static extern int GetSystemMetrics(int nIndex);
}
```

- [ ] **Step 2: Build to verify it compiles**

Run: `dotnet build src/RemoteAccess.Host/RemoteAccess.Host.csproj`
Expected: Build succeeded.

- [ ] **Step 3: Create the manual test checklist**

Create `docs/manual-tests/host-checklist.md`:

```markdown
# Host manual test checklist

OS-bound parts that unit tests cannot cover. Run on a real Windows machine.

## Screen capture (GdiScreenCapturer)
- [ ] A throwaway console/test harness constructs `GdiScreenCapturer`, calls `CaptureTiles(256)`,
      and saves a few tiles via `JpegEncoder.Encode` to disk. The saved tiles match the screen.
- [ ] After changing the primary monitor resolution, the next `CaptureTiles` reflects the new size
      (no crash, `ScreenSize` updates).
```

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Host/Capture/GdiScreenCapturer.cs docs/manual-tests/host-checklist.md
git commit -m "feat(host): add GDI screen capturer (manual-verified)"
```

---

### Task 10: MessageChannel (send/receive IMessage over a Stream)

**Files:**
- Create: `src/RemoteAccess.Common/Net/MessageChannel.cs`
- Test: `tests/RemoteAccess.Common.Tests/Net/MessageChannelTests.cs`

Wraps `Protocol`/`MessageCodec` for typed send/receive over any `Stream`, with a send lock so concurrent senders (frame loop + file transfer + heartbeat) don't interleave bytes. Testable over a `MemoryStream`.

> **Placement:** `MessageChannel` lives in **`RemoteAccess.Common`** (namespace `RemoteAccess.Common.Net`) because both the Host and the Viewer (Plan 3) use it. Putting it in Host would force the Viewer to depend on Host. This is a small, justified addition to the otherwise-finalized Common library.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/Net/MessageChannelTests.cs`:

```csharp
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Common.Tests.Net;

public class MessageChannelTests
{
    [Fact]
    public async Task Send_Then_Receive_RoundTrips_A_Message()
    {
        using var stream = new MemoryStream();
        var channel = new MessageChannel(stream);

        await channel.SendAsync(new ScreenInfoMessage(1920, 1080));
        stream.Position = 0;

        var received = await channel.ReceiveAsync();
        var info = Assert.IsType<ScreenInfoMessage>(received);
        Assert.Equal(1920, info.Width);
        Assert.Equal(1080, info.Height);
    }

    [Fact]
    public async Task Receive_Returns_Null_On_Clean_Eof()
    {
        using var stream = new MemoryStream();
        var channel = new MessageChannel(stream);
        Assert.Null(await channel.ReceiveAsync());
    }

    [Fact]
    public async Task Multiple_Messages_RoundTrip_In_Order()
    {
        using var stream = new MemoryStream();
        var channel = new MessageChannel(stream);
        await channel.SendAsync(new HeartbeatMessage());
        await channel.SendAsync(new DisconnectMessage("bye"));
        stream.Position = 0;

        Assert.IsType<HeartbeatMessage>(await channel.ReceiveAsync());
        var disc = Assert.IsType<DisconnectMessage>(await channel.ReceiveAsync());
        Assert.Equal("bye", disc.Reason);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter MessageChannelTests`
Expected: FAIL — `MessageChannel` does not exist.

- [ ] **Step 3: Implement MessageChannel**

Create `src/RemoteAccess.Common/Net/MessageChannel.cs`:

```csharp
namespace RemoteAccess.Common.Net;

/// <summary>Typed send/receive of protocol messages over a stream. Sends are serialized with a lock.</summary>
public sealed class MessageChannel
{
    private readonly Stream _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public MessageChannel(Stream stream) => _stream = stream;

    public async Task SendAsync(IMessage message, CancellationToken ct = default)
    {
        byte[] frame = Protocol.Encode(message.Type, message.Serialize());
        await _sendLock.WaitAsync(ct);
        try
        {
            await _stream.WriteAsync(frame, ct);
            await _stream.FlushAsync(ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    /// <summary>Reads one message, or null on a clean end-of-stream.</summary>
    public async Task<IMessage?> ReceiveAsync(CancellationToken ct = default)
    {
        var frame = await Protocol.ReadAsync(_stream, ct);
        if (frame is null)
            return null;
        return MessageCodec.Decode(frame.Value.Type, frame.Value.Payload);
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter MessageChannelTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Net/MessageChannel.cs tests/RemoteAccess.Common.Tests/Net/MessageChannelTests.cs
git commit -m "feat(common): add typed message channel over stream"
```

---

### Task 11: AuthHandshake (server-side)

**Files:**
- Create: `src/RemoteAccess.Common/Net/AuthHandshake.cs`
- Test: `tests/RemoteAccess.Common.Tests/Net/AuthHandshakeTests.cs`
- Test support: `tests/RemoteAccess.Common.Tests/Net/DuplexStream.cs`

Server side of the handshake: read the first message, require it to be `AuthRequest`, compare the password (constant-time), reply `AuthResult`, and report success. Operates over a `MessageChannel`, so it is tested with two channels joined by a duplex stream pair.

> **Placement:** `AuthHandshake` lives in **`RemoteAccess.Common`** (namespace `RemoteAccess.Common.Net`). Plan 3 adds the client-side method to this same class, so both sides share it. The test doubles (`DuplexStream`, `BlockingMemoryStream`) live in `RemoteAccess.Common.Tests` so both the server and client handshake tests can use them.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Host.Tests/Net/AuthHandshakeTests.cs`:

```csharp
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Common.Tests.Net;

public class AuthHandshakeTests
{
    // A simple in-memory bidirectional pipe: writes to one side are read on the other.
    private static (MessageChannel server, MessageChannel client) Pair()
    {
        var c2s = new BlockingMemoryStream();
        var s2c = new BlockingMemoryStream();
        var server = new MessageChannel(new DuplexStream(read: c2s, write: s2c));
        var client = new MessageChannel(new DuplexStream(read: s2c, write: c2s));
        return (server, client);
    }

    [Fact]
    public async Task Correct_Password_Succeeds_And_Replies_Ok()
    {
        var (server, client) = Pair();
        await client.SendAsync(new AuthRequestMessage("123456"));

        bool ok = await AuthHandshake.AuthenticateAsync(server, expectedPassword: "123456");

        Assert.True(ok);
        var reply = await client.ReceiveAsync();
        Assert.True(Assert.IsType<AuthResultMessage>(reply).Ok);
    }

    [Fact]
    public async Task Wrong_Password_Fails_And_Replies_NotOk()
    {
        var (server, client) = Pair();
        await client.SendAsync(new AuthRequestMessage("000000"));

        bool ok = await AuthHandshake.AuthenticateAsync(server, expectedPassword: "123456");

        Assert.False(ok);
        var reply = await client.ReceiveAsync();
        Assert.False(Assert.IsType<AuthResultMessage>(reply).Ok);
    }

    [Fact]
    public async Task NonAuth_First_Message_Fails()
    {
        var (server, client) = Pair();
        await client.SendAsync(new HeartbeatMessage());

        bool ok = await AuthHandshake.AuthenticateAsync(server, expectedPassword: "123456");

        Assert.False(ok);
    }
}
```

Also create the test doubles `tests/RemoteAccess.Common.Tests/Net/DuplexStream.cs`:

```csharp
namespace RemoteAccess.Common.Tests.Net;

/// <summary>A stream that reads from one underlying stream and writes to another.</summary>
public sealed class DuplexStream : Stream
{
    private readonly Stream _read;
    private readonly Stream _write;
    public DuplexStream(Stream read, Stream write) { _read = read; _write = write; }

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => _write.Flush();
    public override int Read(byte[] buffer, int offset, int count) => _read.Read(buffer, offset, count);
    public override void Write(byte[] buffer, int offset, int count) => _write.Write(buffer, offset, count);
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}

/// <summary>A FIFO memory stream where reads block until data is available (single producer/consumer).</summary>
public sealed class BlockingMemoryStream : Stream
{
    private readonly object _lock = new();
    private readonly Queue<byte> _buffer = new();
    private readonly SemaphoreSlim _available = new(0);

    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }

    public override void Write(byte[] buffer, int offset, int count)
    {
        lock (_lock)
            for (int i = 0; i < count; i++)
                _buffer.Enqueue(buffer[offset + i]);
        _available.Release(count);
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        int read = 0;
        for (; read < count; read++)
        {
            _available.Wait();
            lock (_lock)
                buffer[offset + read] = _buffer.Dequeue();
        }
        return read;
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter AuthHandshakeTests`
Expected: FAIL — `AuthHandshake` does not exist.

- [ ] **Step 3: Implement AuthHandshake**

Create `src/RemoteAccess.Host/Net/AuthHandshake.cs`:

```csharp
using System.Security.Cryptography;
using System.Text;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Net;

/// <summary>Password handshake. Server side here; client side added in Plan 3 (Viewer).</summary>
public static class AuthHandshake
{
    /// <summary>
    /// Reads the first message; if it is an AuthRequest with the expected password,
    /// replies AuthResult(true) and returns true. Otherwise replies AuthResult(false) and returns false.
    /// </summary>
    public static async Task<bool> AuthenticateAsync(
        MessageChannel channel, string expectedPassword, CancellationToken ct = default)
    {
        IMessageOrNull first = await channel.ReceiveAsync(ct);
        bool ok = first is AuthRequestMessage auth && FixedTimeEquals(auth.Password, expectedPassword);
        await channel.SendAsync(new AuthResultMessage(ok), ct);
        return ok;
    }

    private static bool FixedTimeEquals(string a, string b)
    {
        byte[] ba = Encoding.UTF8.GetBytes(a);
        byte[] bb = Encoding.UTF8.GetBytes(b);
        return CryptographicOperations.FixedTimeEquals(ba, bb);
    }
}
```

Note: `IMessageOrNull` is shorthand — use the actual type `RemoteAccess.Common.IMessage?`. Replace the line with:

```csharp
        RemoteAccess.Common.IMessage? first = await channel.ReceiveAsync(ct);
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter AuthHandshakeTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Net tests/RemoteAccess.Common.Tests/Net
git commit -m "feat(common): add server-side auth handshake"
```

---

### Task 12: FileSender and FileReceiver

**Files:**
- Create: `src/RemoteAccess.Common/Files/FileSender.cs`
- Create: `src/RemoteAccess.Common/Files/FileReceiver.cs`
- Test: `tests/RemoteAccess.Common.Tests/Files/FileTransferTests.cs`

`FileSender` reads a file and yields `FileOffer` → `FileChunk`* → `FileEnd` (with SHA-256). `FileReceiver` consumes those messages, writes to a destination directory, and verifies the checksum. Tested round-trip with temp files.

> **Placement:** in **`RemoteAccess.Common`** (namespace `RemoteAccess.Common.Files`) — pure file/IO logic shared by both apps (each side can send and receive files).

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Host.Tests/Files/FileTransferTests.cs`:

```csharp
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Files;

namespace RemoteAccess.Common.Tests.Files;

public class FileTransferTests
{
    [Fact]
    public void Sender_Emits_Offer_Then_Chunks_Then_End()
    {
        string path = Path.GetTempFileName();
        File.WriteAllBytes(path, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10 });
        try
        {
            var messages = new FileSender(chunkSize: 4).BuildMessages(path).ToList();

            Assert.IsType<FileOfferMessage>(messages[0]);
            Assert.Equal(3, messages.OfType<FileChunkMessage>().Count()); // 4 + 4 + 2
            Assert.IsType<FileEndMessage>(messages[^1]);
            Assert.Equal(10, ((FileOfferMessage)messages[0]).SizeBytes);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Receiver_Reassembles_Identical_File_And_Verifies_Checksum()
    {
        byte[] content = Enumerable.Range(0, 1000).Select(i => (byte)(i % 251)).ToArray();
        string src = Path.GetTempFileName();
        File.WriteAllBytes(src, content);
        string destDir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var messages = new FileSender(chunkSize: 64).BuildMessages(src);

            var receiver = new FileReceiver(destDir);
            string? savedPath = null;
            foreach (var msg in messages)
                savedPath = receiver.Accept(msg) ?? savedPath;

            Assert.NotNull(savedPath);
            Assert.True(receiver.LastTransferVerified);
            Assert.Equal(content, File.ReadAllBytes(savedPath!));
        }
        finally { File.Delete(src); Directory.Delete(destDir, recursive: true); }
    }

    [Fact]
    public void Receiver_Flags_Corrupted_Transfer_As_Unverified()
    {
        string destDir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var receiver = new FileReceiver(destDir);
            receiver.Accept(new FileOfferMessage("x.bin", 2));
            receiver.Accept(new FileChunkMessage(0, new byte[] { 1, 2 }));
            // Wrong checksum on purpose.
            receiver.Accept(new FileEndMessage("deadbeef"));

            Assert.False(receiver.LastTransferVerified);
        }
        finally { Directory.Delete(destDir, recursive: true); }
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter FileTransferTests`
Expected: FAIL — `FileSender`/`FileReceiver` do not exist.

- [ ] **Step 3: Implement FileSender and FileReceiver**

Create `src/RemoteAccess.Common/Files/FileSender.cs`:

```csharp
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Files;

/// <summary>Reads a file and produces the protocol messages to transfer it.</summary>
public sealed class FileSender
{
    private readonly int _chunkSize;
    public FileSender(int chunkSize = 64 * 1024) => _chunkSize = chunkSize;

    public IEnumerable<IMessage> BuildMessages(string filePath)
    {
        byte[] content = File.ReadAllBytes(filePath);
        yield return new FileOfferMessage(Path.GetFileName(filePath), content.Length);

        int seq = 0;
        for (int offset = 0; offset < content.Length; offset += _chunkSize)
        {
            int size = Math.Min(_chunkSize, content.Length - offset);
            var chunk = new byte[size];
            Array.Copy(content, offset, chunk, 0, size);
            yield return new FileChunkMessage(seq++, chunk);
        }

        yield return new FileEndMessage(Hashing.Sha256Hex(content));
    }
}
```

Create `src/RemoteAccess.Common/Files/FileReceiver.cs`:

```csharp
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Files;

/// <summary>Consumes file-transfer messages and writes the result to a destination directory.</summary>
public sealed class FileReceiver
{
    private readonly string _destinationDir;
    private string? _fileName;
    private readonly MemoryStream _buffer = new();

    public FileReceiver(string destinationDir) => _destinationDir = destinationDir;

    /// <summary>True if the most recently completed transfer matched its checksum.</summary>
    public bool LastTransferVerified { get; private set; }

    /// <summary>
    /// Feeds one message in. Returns the saved file path when a transfer completes
    /// (on FileEnd), otherwise null.
    /// </summary>
    public string? Accept(IMessage message)
    {
        switch (message)
        {
            case FileOfferMessage offer:
                _fileName = SanitizeName(offer.FileName);
                _buffer.SetLength(0);
                return null;

            case FileChunkMessage chunk:
                _buffer.Write(chunk.Data, 0, chunk.Data.Length);
                return null;

            case FileEndMessage end:
                return Complete(end.Sha256Hex);

            default:
                return null;
        }
    }

    private string? Complete(string expectedHash)
    {
        byte[] content = _buffer.ToArray();
        LastTransferVerified = string.Equals(
            Hashing.Sha256Hex(content), expectedHash, StringComparison.OrdinalIgnoreCase);

        if (!LastTransferVerified)
            return null; // discard corrupt transfer

        Directory.CreateDirectory(_destinationDir);
        string path = Path.Combine(_destinationDir, _fileName ?? "received.bin");
        File.WriteAllBytes(path, content);
        return path;
    }

    private static string SanitizeName(string name)
    {
        // Strip any path components and invalid chars to avoid path traversal.
        string baseName = Path.GetFileName(name);
        foreach (char c in Path.GetInvalidFileNameChars())
            baseName = baseName.Replace(c, '_');
        return string.IsNullOrWhiteSpace(baseName) ? "received.bin" : baseName;
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter FileTransferTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Files tests/RemoteAccess.Common.Tests/Files
git commit -m "feat(common): add file sender and receiver with checksum verify"
```

---

### Task 13: InputInjector (SendInput, OS-bound)

**Files:**
- Create: `src/RemoteAccess.Host/Input/Win32Input.cs`
- Create: `src/RemoteAccess.Host/Input/InputInjector.cs`
- Test: `tests/RemoteAccess.Host.Tests/Input/InputInjectorTests.cs`
- Modify: `docs/manual-tests/host-checklist.md`

The P/Invoke call (`SendInput`) is OS-bound, but the **coordinate conversion** (remote pixel → 0..65535 absolute, via `RemoteCoordinates.ToAbsolute`) is pure and tested. We isolate the conversion into a tested method and keep the `SendInput` call thin.

- [ ] **Step 1: Write the failing tests (coordinate conversion only)**

Create `tests/RemoteAccess.Host.Tests/Input/InputInjectorTests.cs`:

```csharp
using RemoteAccess.Host.Input;

namespace RemoteAccess.Host.Tests.Input;

public class InputInjectorTests
{
    [Fact]
    public void ToAbsolutePoint_Maps_Origin_To_Zero()
    {
        var (ax, ay) = InputInjector.ToAbsolutePoint(0, 0, screenWidth: 1920, screenHeight: 1080);
        Assert.Equal(0, ax);
        Assert.Equal(0, ay);
    }

    [Fact]
    public void ToAbsolutePoint_Maps_BottomRight_To_Max()
    {
        var (ax, ay) = InputInjector.ToAbsolutePoint(1919, 1079, 1920, 1080);
        Assert.Equal(65535, ax);
        Assert.Equal(65535, ay);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter InputInjectorTests`
Expected: FAIL — `InputInjector` does not exist.

- [ ] **Step 3: Implement Win32Input and InputInjector**

Create `src/RemoteAccess.Host/Input/Win32Input.cs`:

```csharp
using System.Runtime.InteropServices;

namespace RemoteAccess.Host.Input;

/// <summary>P/Invoke definitions for SendInput.</summary>
internal static class Win32Input
{
    public const int INPUT_MOUSE = 0;
    public const int INPUT_KEYBOARD = 1;

    public const uint MOUSEEVENTF_MOVE = 0x0001;
    public const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    public const uint MOUSEEVENTF_LEFTUP = 0x0004;
    public const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    public const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    public const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    public const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
    public const uint MOUSEEVENTF_WHEEL = 0x0800;
    public const uint MOUSEEVENTF_ABSOLUTE = 0x8000;
    public const uint MOUSEEVENTF_VIRTUALDESK = 0x4000;

    public const uint KEYEVENTF_KEYUP = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    public struct INPUT
    {
        public int type;
        public InputUnion u;
    }

    [StructLayout(LayoutKind.Explicit)]
    public struct InputUnion
    {
        [FieldOffset(0)] public MOUSEINPUT mi;
        [FieldOffset(0)] public KEYBDINPUT ki;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MOUSEINPUT
    {
        public int dx;
        public int dy;
        public uint mouseData;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT
    {
        public ushort wVk;
        public ushort wScan;
        public uint dwFlags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)]
    public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
}
```

Create `src/RemoteAccess.Host/Input/InputInjector.cs`:

```csharp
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
```

Add the missing `using System.Runtime.InteropServices;` at the top of `InputInjector.cs` (for `Marshal`).

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter InputInjectorTests`
Expected: PASS, 2 tests.

- [ ] **Step 5: Append manual checks to the checklist**

Add to `docs/manual-tests/host-checklist.md`:

```markdown
## Input injection (InputInjector)
- [ ] Mouse move places the cursor at the matching screen location.
- [ ] Left/right/middle click, drag (button held while moving), and wheel scroll all work.
- [ ] Keyboard: typing letters, and modifier combos (Ctrl+C, Alt+Tab, Shift) work.
```

- [ ] **Step 6: Commit**

```bash
git add src/RemoteAccess.Host/Input tests/RemoteAccess.Host.Tests/Input docs/manual-tests/host-checklist.md
git commit -m "feat(host): add SendInput injector with tested coordinate mapping"
```

---

### Task 14: ClipboardSyncService

**Files:**
- Create: `src/RemoteAccess.Common/ClipboardSync/IClipboardAccess.cs`
- Create: `src/RemoteAccess.Common/ClipboardSync/ClipboardSyncService.cs`
- Create: `src/RemoteAccess.Host/ClipboardSync/WpfClipboardAccess.cs`
- Test: `tests/RemoteAccess.Common.Tests/ClipboardSync/ClipboardSyncServiceTests.cs`

The service decides, using `ClipboardGuard`, when a local clipboard change should be sent and applies incoming updates without echoing. Clipboard access is abstracted so the logic is testable with a fake.

> **Placement:** `IClipboardAccess` and `ClipboardSyncService` are pure (no WPF) and go in **`RemoteAccess.Common`** (namespace `RemoteAccess.Common.ClipboardSync`), shared by both apps. Only `WpfClipboardAccess` (which calls `System.Windows.Clipboard`) stays in the Host project. The Viewer (Plan 3) provides its own `WpfClipboardAccess` against the same interface.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Host.Tests/ClipboardSync/ClipboardSyncServiceTests.cs`:

```csharp
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.ClipboardSync;

namespace RemoteAccess.Common.Tests.ClipboardSync;

public class ClipboardSyncServiceTests
{
    private sealed class FakeClipboard : IClipboardAccess
    {
        public string Current = "";
        public string GetText() => Current;
        public void SetText(string text) => Current = text;
    }

    [Fact]
    public void Local_Change_Produces_An_Update_Message()
    {
        var clip = new FakeClipboard { Current = "copied locally" };
        var service = new ClipboardSyncService(clip);

        var msg = service.OnLocalClipboardChanged();

        Assert.NotNull(msg);
        Assert.Equal("copied locally", msg!.Text);
    }

    [Fact]
    public void Applying_Remote_Update_Sets_Clipboard_And_Suppresses_Echo()
    {
        var clip = new FakeClipboard();
        var service = new ClipboardSyncService(clip);

        service.ApplyRemote(new ClipboardUpdateMessage("from operator"));
        Assert.Equal("from operator", clip.Current);

        // The local listener now fires for the text we just applied -> must NOT echo.
        var echo = service.OnLocalClipboardChanged();
        Assert.Null(echo);
    }

    [Fact]
    public void Distinct_Local_Change_After_Apply_Still_Sends()
    {
        var clip = new FakeClipboard();
        var service = new ClipboardSyncService(clip);
        service.ApplyRemote(new ClipboardUpdateMessage("from operator"));

        clip.Current = "newly copied";
        var msg = service.OnLocalClipboardChanged();

        Assert.NotNull(msg);
        Assert.Equal("newly copied", msg!.Text);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter ClipboardSyncServiceTests`
Expected: FAIL — types do not exist.

- [ ] **Step 3: Implement the clipboard units**

Create `src/RemoteAccess.Common/ClipboardSync/IClipboardAccess.cs`:

```csharp
namespace RemoteAccess.Common.ClipboardSync;

/// <summary>Abstraction over the OS clipboard (text only).</summary>
public interface IClipboardAccess
{
    string GetText();
    void SetText(string text);
}
```

Create `src/RemoteAccess.Host/ClipboardSync/WpfClipboardAccess.cs`:

```csharp
using System.Runtime.Versioning;
using System.Windows;
using RemoteAccess.Common.ClipboardSync;

namespace RemoteAccess.Host.ClipboardSync;

[SupportedOSPlatform("windows")]
public sealed class WpfClipboardAccess : IClipboardAccess
{
    public string GetText() => Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
    public void SetText(string text) => Clipboard.SetText(text);
}
```

Create `src/RemoteAccess.Common/ClipboardSync/ClipboardSyncService.cs`:

```csharp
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
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter ClipboardSyncServiceTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/ClipboardSync src/RemoteAccess.Host/ClipboardSync tests/RemoteAccess.Common.Tests/ClipboardSync
git commit -m "feat(common): add clipboard sync service (+ Host WPF clipboard access)"
```

---

### Task 15: HostConnection (TCP listener + session loop)

**Files:**
- Create: `src/RemoteAccess.Host/Net/HostConnection.cs`
- Modify: `docs/manual-tests/host-checklist.md`

Ties the pieces together: listen on a TCP port, accept one client, run `AuthHandshake`, send `ScreenInfo`, then run two loops — a send loop (frames at a capped FPS + periodic heartbeat) and a receive loop (dispatch `MouseInput`/`KeyInput`/`ClipboardUpdate`/file messages). This is integration-level; it is exercised end-to-end in Plan 4's loopback test. Here, build it and wire it for the manual checklist.

- [ ] **Step 1: Implement HostConnection**

Create `src/RemoteAccess.Host/Net/HostConnection.cs`:

```csharp
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using RemoteAccess.Common.ClipboardSync;
using RemoteAccess.Common.Files;
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;
using RemoteAccess.Host.Capture;
using RemoteAccess.Host.ClipboardSync; // WpfClipboardAccess
using RemoteAccess.Host.Input;

namespace RemoteAccess.Host.Net;

/// <summary>Accepts one authenticated session and runs the send/receive loops.</summary>
[SupportedOSPlatform("windows")]
public sealed class HostConnection
{
    private readonly int _port;
    private readonly string _password;
    private readonly int _tileSize;
    private readonly int _quality;
    private readonly int _targetFps;
    private readonly string _downloadDir;

    public HostConnection(int port, string password, string downloadDir,
        int tileSize = 256, int quality = 75, int targetFps = 15)
    {
        _port = port;
        _password = password;
        _downloadDir = downloadDir;
        _tileSize = tileSize;
        _quality = quality;
        _targetFps = targetFps;
    }

    public event Action<string>? StatusChanged;

    /// <summary>Listens, accepts one client, authenticates, and runs the session until disconnect or cancellation.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        var listener = new TcpListener(IPAddress.Any, _port);
        listener.Start();
        StatusChanged?.Invoke("Aguardando conexão...");
        try
        {
            using TcpClient client = await listener.AcceptTcpClientAsync(ct);
            listener.Stop();
            using NetworkStream stream = client.GetStream();
            var channel = new MessageChannel(stream);

            if (!await AuthHandshake.AuthenticateAsync(channel, _password, ct))
            {
                StatusChanged?.Invoke("Senha incorreta. Conexão recusada.");
                return;
            }

            using var capturer = new GdiScreenCapturer();
            var (w, h) = capturer.ScreenSize;
            await channel.SendAsync(new ScreenInfoMessage(w, h), ct);
            StatusChanged?.Invoke("Conectado.");

            var injector = new InputInjector(w, h);
            var clipboard = new ClipboardSyncService(new WpfClipboardAccess());
            var receiver = new FileReceiver(_downloadDir);

            using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Task sendLoop = SendLoopAsync(channel, capturer, sessionCts.Token);
            Task recvLoop = ReceiveLoopAsync(channel, injector, clipboard, receiver, sessionCts);

            await Task.WhenAny(sendLoop, recvLoop);
            sessionCts.Cancel();
            await Task.WhenAll(
                sendLoop.ContinueWith(_ => { }, TaskScheduler.Default),
                recvLoop.ContinueWith(_ => { }, TaskScheduler.Default));
        }
        finally
        {
            listener.Stop();
            StatusChanged?.Invoke("Sessão encerrada.");
        }
    }

    private async Task SendLoopAsync(MessageChannel channel, IScreenCapturer capturer, CancellationToken ct)
    {
        var streamer = new FrameStreamer(capturer, _tileSize, _quality);
        var frameDelay = TimeSpan.FromMilliseconds(1000.0 / _targetFps);
        var lastHeartbeat = DateTime.UtcNow;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                foreach (var tileMsg in streamer.NextFrame())
                    await channel.SendAsync(tileMsg, ct);

                if (DateTime.UtcNow - lastHeartbeat > TimeSpan.FromSeconds(3))
                {
                    await channel.SendAsync(new HeartbeatMessage(), ct);
                    lastHeartbeat = DateTime.UtcNow;
                }

                await Task.Delay(frameDelay, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { } // peer dropped
    }

    private async Task ReceiveLoopAsync(MessageChannel channel, InputInjector injector,
        ClipboardSyncService clipboard, FileReceiver receiver, CancellationTokenSource sessionCts)
    {
        var ct = sessionCts.Token;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var msg = await channel.ReceiveAsync(ct);
                if (msg is null) break; // clean EOF

                switch (msg)
                {
                    case MouseInputMessage mouse: injector.Apply(mouse); break;
                    case KeyInputMessage key: injector.Apply(key); break;
                    case ClipboardUpdateMessage clip: clipboard.ApplyRemote(clip); break;
                    case FileOfferMessage or FileChunkMessage or FileEndMessage: receiver.Accept(msg); break;
                    case DisconnectMessage: sessionCts.Cancel(); return;
                    case HeartbeatMessage: break;
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        finally { sessionCts.Cancel(); }
    }
}
```

- [ ] **Step 2: Build to verify it compiles**

Run: `dotnet build src/RemoteAccess.Host/RemoteAccess.Host.csproj`
Expected: Build succeeded.

- [ ] **Step 3: Append manual checks**

Add to `docs/manual-tests/host-checklist.md`:

```markdown
## Session (HostConnection)
- [ ] Start the Host; a test client connecting with the correct password gets ScreenInfo and frames.
- [ ] Wrong password is rejected and the connection closes.
- [ ] Killing the client mid-session returns the Host to "Sessão encerrada." without crashing.
```

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Host/Net/HostConnection.cs docs/manual-tests/host-checklist.md
git commit -m "feat(host): add TCP host connection and session loops"
```

---

### Task 16: WPF status window and app wiring

**Files:**
- Modify: `src/RemoteAccess.Host/App.xaml`, `App.xaml.cs` (default scaffold is fine; ensure StartupUri)
- Replace: `src/RemoteAccess.Host/MainWindow.xaml`, `MainWindow.xaml.cs`
- Modify: `docs/manual-tests/host-checklist.md`

The window shows the local IPv4 addresses and the session password, a status line, and starts listening on launch. WPF code-behind is OS-bound — verified manually.

- [ ] **Step 1: Replace MainWindow.xaml**

Set `src/RemoteAccess.Host/MainWindow.xaml`:

```xml
<Window x:Class="RemoteAccess.Host.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Acesso Remoto — Host" Height="320" Width="420"
        WindowStartupLocation="CenterScreen">
    <Grid Margin="20">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <TextBlock Grid.Row="0" Text="Passe estes dados ao seu suporte:" FontWeight="Bold" Margin="0,0,0,10"/>

        <TextBlock Grid.Row="1" Text="Endereço (VPN):"/>
        <ListBox Grid.Row="2" x:Name="AddressList" Height="70" Margin="0,2,0,10"/>

        <StackPanel Grid.Row="3" Orientation="Horizontal" Margin="0,0,0,10">
            <TextBlock Text="Senha da sessão: " VerticalAlignment="Center"/>
            <TextBlock x:Name="PasswordText" FontSize="22" FontWeight="Bold"/>
        </StackPanel>

        <TextBlock Grid.Row="5" x:Name="StatusText" Foreground="Gray"/>
    </Grid>
</Window>
```

- [ ] **Step 2: Replace MainWindow.xaml.cs**

Set `src/RemoteAccess.Host/MainWindow.xaml.cs`:

```csharp
using System.Windows;
using RemoteAccess.Host.Net;
using RemoteAccess.Host.Session;

namespace RemoteAccess.Host;

public partial class MainWindow : Window
{
    private const int Port = 7890;
    private readonly CancellationTokenSource _cts = new();

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += (_, _) => _cts.Cancel();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        foreach (var addr in LocalAddresses.GetDisplayable())
            AddressList.Items.Add($"{addr}:{Port}");

        string password = SessionPassword.Generate(6);
        PasswordText.Text = password;

        string downloads = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AcessoRemoto");

        var connection = new HostConnection(Port, password, downloads);
        connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);

        try
        {
            // Loop so a new session can start after one ends, with a fresh password.
            while (!_cts.IsCancellationRequested)
            {
                await connection.RunAsync(_cts.Token);
                if (_cts.IsCancellationRequested) break;

                string next = SessionPassword.Generate(6);
                PasswordText.Text = next;
                connection = new HostConnection(Port, next, downloads);
                connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);
            }
        }
        catch (OperationCanceledException) { }
    }
}
```

- [ ] **Step 3: Ensure App.xaml StartupUri**

Confirm `src/RemoteAccess.Host/App.xaml` has `StartupUri="MainWindow.xaml"` (the scaffold sets this by default — leave as is).

- [ ] **Step 4: Build to verify it compiles**

Run: `dotnet build src/RemoteAccess.Host/RemoteAccess.Host.csproj`
Expected: Build succeeded.

- [ ] **Step 5: Append manual checks**

Add to `docs/manual-tests/host-checklist.md`:

```markdown
## UI (MainWindow)
- [ ] On launch, the window lists the VPN IPv4 address(es) with :7890 and shows a 6-digit password.
- [ ] Status updates through "Aguardando conexão..." -> "Conectado." -> "Sessão encerrada."
- [ ] After a session ends, a new password is shown and the Host accepts a new connection.
```

- [ ] **Step 6: Commit**

```bash
git add src/RemoteAccess.Host/App.xaml src/RemoteAccess.Host/MainWindow.xaml src/RemoteAccess.Host/MainWindow.xaml.cs docs/manual-tests/host-checklist.md
git commit -m "feat(host): add status window and app wiring"
```

---

### Task 17: Full suite green + Release build

**Files:** none (verification only)

- [ ] **Step 1: Run all tests (Common + Host)**

Run: `dotnet test`
Expected: PASS — all Common tests (the original 40 plus the new channel/auth/file/clipboard tests added by this plan) and all new Host unit tests, 0 failures.

- [ ] **Step 2: Release build of the whole solution**

Run: `dotnet build -c Release`
Expected: Build succeeded, 0 errors.

- [ ] **Step 3: Commit (allow empty if tree clean)**

```bash
git add -A
git commit -m "chore(host): finalize Host project" --allow-empty
```

---

## Self-Review (completed by plan author)

**Spec coverage (Host responsibilities):**
- Session password shown + IP display → Tasks 2, 3, 16. ✓
- Accept one authenticated TCP connection → Tasks 10, 11, 15. ✓
- Stream the screen (capture + change detection + JPEG tiles, uses `Tiling`) → Tasks 4–9, 15. ✓
- Inject mouse/keyboard (`SendInput`, uses `RemoteCoordinates.ToAbsolute`) → Task 13. ✓
- Clipboard sync (uses `ClipboardGuard`) → Task 14. ✓
- File transfer with checksum (uses `Hashing`) → Task 12. ✓
- Heartbeat + disconnect handling → Task 15. ✓
- WPF status UI → Task 16. ✓
- DXGI capture is intentionally deferred (documented at top); GDI ships in MVP.

**Placeholder scan:** No TBD/TODO. The two inline "shorthand" notes (Task 8 platform note; Task 11 `IMessageOrNull` → `RemoteAccess.Common.IMessage?`) are explicit corrections, not placeholders — the corrected code is shown. ✓

**Type consistency:** `IScreenCapturer.CaptureTiles(int)`/`ScreenSize`, `CapturedTile(Region, Bgra)`, `FrameDiffer.ChangedTiles`, `FrameStreamer.NextFrame`, `MessageChannel.SendAsync/ReceiveAsync`, `AuthHandshake.AuthenticateAsync`, `FileReceiver.Accept/LastTransferVerified`, `InputInjector.Apply/ToAbsolutePoint`, `ClipboardSyncService.OnLocalClipboardChanged/ApplyRemote` are referenced consistently across tasks and in `HostConnection`. ✓

---

## Manual verification

OS-bound parts (GDI capture, `SendInput`, WPF clipboard, WPF window, live TCP session) are covered by `docs/manual-tests/host-checklist.md`. The full end-to-end session over loopback is automated in **Plan 4**.
