# RemoteAccess.Common Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Build the shared protocol library (`RemoteAccess.Common`) — message framing, message serialization, and pure utility logic — fully covered by unit tests, with no Windows dependencies.

**Architecture:** A `net8.0` class library holding the wire protocol used by both the Host and Viewer apps (built in later plans). All logic here is pure and deterministic, so it is exercised by xUnit tests against `MemoryStream` and plain values — no sockets, no screen, no OS APIs.

**Tech Stack:** C# / .NET 8, xUnit. Framing length is big-endian via `System.Buffers.Binary.BinaryPrimitives`. Payloads use `BinaryWriter`/`BinaryReader` (little-endian, UTF-8 strings).

This is **Plan 1 of 4**. It depends on nothing. Plans 2 (Host), 3 (Viewer) and 4 (Integration) build on this library.

---

## File Structure

```
RemoteAccess.sln
src/RemoteAccess.Common/
  RemoteAccess.Common.csproj
  MessageType.cs            # enum of wire message types
  PixelRect.cs              # OS-independent rectangle value type
  PayloadIo.cs              # internal BinaryWriter/Reader helpers (DRY)
  Protocol.cs               # length-prefixed framing: Encode + ReadAsync
  IMessage.cs               # interface: Type + Serialize()
  Messages/
    AuthRequestMessage.cs
    AuthResultMessage.cs
    ScreenInfoMessage.cs
    MouseInputMessage.cs
    KeyInputMessage.cs
    ClipboardUpdateMessage.cs
    FrameTileMessage.cs
    FileOfferMessage.cs
    FileChunkMessage.cs
    FileEndMessage.cs
    HeartbeatMessage.cs
    DisconnectMessage.cs
  MessageCodec.cs           # decode (MessageType, payload) -> IMessage
  RemoteCoordinates.cs      # viewer<->remote coordinate scaling
  Tiling.cs                 # dirty-rect -> grid tile rectangles
  ClipboardGuard.cs         # anti-echo for clipboard sync
  Hashing.cs                # SHA-256 hex for file integrity
tests/RemoteAccess.Common.Tests/
  RemoteAccess.Common.Tests.csproj
  (one test file per source unit, mirrored)
```

Each file has one responsibility. Messages are split one-per-file so each stays small and focused.

---

### Task 1: Solution and project scaffold

**Files:**
- Create: `RemoteAccess.sln`
- Create: `src/RemoteAccess.Common/RemoteAccess.Common.csproj`
- Create: `tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj`
- Create: `tests/RemoteAccess.Common.Tests/ScaffoldSmokeTest.cs`

- [ ] **Step 1: Create the solution and projects**

Run from the repo root (`C:\repos\acesso remoto`):

```bash
dotnet new sln -n RemoteAccess
dotnet new classlib -n RemoteAccess.Common -o src/RemoteAccess.Common -f net8.0
dotnet new xunit -n RemoteAccess.Common.Tests -o tests/RemoteAccess.Common.Tests -f net8.0
dotnet sln add src/RemoteAccess.Common/RemoteAccess.Common.csproj
dotnet sln add tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj
dotnet add tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj reference src/RemoteAccess.Common/RemoteAccess.Common.csproj
```

Delete the auto-generated placeholder files:

```bash
rm src/RemoteAccess.Common/Class1.cs
rm tests/RemoteAccess.Common.Tests/UnitTest1.cs
```

- [ ] **Step 2: Enable nullable + implicit usings in the library csproj**

Ensure `src/RemoteAccess.Common/RemoteAccess.Common.csproj` contains:

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
</Project>
```

- [ ] **Step 3: Write a smoke test to prove the test harness runs**

Create `tests/RemoteAccess.Common.Tests/ScaffoldSmokeTest.cs`:

```csharp
namespace RemoteAccess.Common.Tests;

public class ScaffoldSmokeTest
{
    [Fact]
    public void Harness_Runs()
    {
        Assert.True(true);
    }
}
```

- [ ] **Step 4: Run the test to verify the harness works**

Run: `dotnet test`
Expected: PASS, 1 test passed.

- [ ] **Step 5: Commit**

```bash
git add RemoteAccess.sln src tests
git commit -m "chore: scaffold RemoteAccess solution and Common library"
```

---

### Task 2: MessageType enum and PixelRect

**Files:**
- Create: `src/RemoteAccess.Common/MessageType.cs`
- Create: `src/RemoteAccess.Common/PixelRect.cs`
- Test: `tests/RemoteAccess.Common.Tests/PixelRectTests.cs`

- [ ] **Step 1: Write the failing test for PixelRect**

Create `tests/RemoteAccess.Common.Tests/PixelRectTests.cs`:

```csharp
using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class PixelRectTests
{
    [Fact]
    public void Stores_Components_And_Compares_By_Value()
    {
        var a = new PixelRect(10, 20, 100, 50);
        var b = new PixelRect(10, 20, 100, 50);

        Assert.Equal(10, a.X);
        Assert.Equal(20, a.Y);
        Assert.Equal(100, a.Width);
        Assert.Equal(50, a.Height);
        Assert.Equal(a, b);
    }
}
```

- [ ] **Step 2: Run the test to verify it fails**

Run: `dotnet test --filter PixelRectTests`
Expected: FAIL — `PixelRect` does not exist (compile error).

- [ ] **Step 3: Create the enum and the value type**

Create `src/RemoteAccess.Common/MessageType.cs`:

```csharp
namespace RemoteAccess.Common;

/// <summary>Wire identifier for each protocol message. Serialized as a single byte.</summary>
public enum MessageType : byte
{
    AuthRequest = 1,
    AuthResult = 2,
    ScreenInfo = 3,
    FrameTile = 4,
    MouseInput = 5,
    KeyInput = 6,
    ClipboardUpdate = 7,
    FileOffer = 8,
    FileChunk = 9,
    FileEnd = 10,
    Heartbeat = 11,
    Disconnect = 12,
}
```

Create `src/RemoteAccess.Common/PixelRect.cs`:

```csharp
namespace RemoteAccess.Common;

/// <summary>OS-independent rectangle in pixels. Used for screen regions and tiles.</summary>
public readonly record struct PixelRect(int X, int Y, int Width, int Height);
```

- [ ] **Step 4: Run the test to verify it passes**

Run: `dotnet test --filter PixelRectTests`
Expected: PASS.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/MessageType.cs src/RemoteAccess.Common/PixelRect.cs tests/RemoteAccess.Common.Tests/PixelRectTests.cs
git commit -m "feat(common): add MessageType enum and PixelRect"
```

---

### Task 3: Message framing (Protocol.Encode + ReadAsync)

**Files:**
- Create: `src/RemoteAccess.Common/Protocol.cs`
- Test: `tests/RemoteAccess.Common.Tests/ProtocolTests.cs`

The wire frame is `[4 bytes big-endian length][1 byte type][payload]`, where `length = 1 + payload.Length`.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/ProtocolTests.cs`:

```csharp
using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class ProtocolTests
{
    [Fact]
    public async Task Encode_Then_Read_RoundTrips_Type_And_Payload()
    {
        byte[] payload = { 0xDE, 0xAD, 0xBE, 0xEF };
        byte[] frame = Protocol.Encode(MessageType.ClipboardUpdate, payload);

        using var stream = new MemoryStream(frame);
        var result = await Protocol.ReadAsync(stream);

        Assert.NotNull(result);
        Assert.Equal(MessageType.ClipboardUpdate, result!.Value.Type);
        Assert.Equal(payload, result.Value.Payload);
    }

    [Fact]
    public async Task Read_Returns_Null_On_Clean_Eof()
    {
        using var stream = new MemoryStream(Array.Empty<byte>());
        var result = await Protocol.ReadAsync(stream);
        Assert.Null(result);
    }

    [Fact]
    public async Task Read_Handles_Two_Messages_In_Sequence()
    {
        using var stream = new MemoryStream();
        stream.Write(Protocol.Encode(MessageType.Heartbeat, Array.Empty<byte>()));
        stream.Write(Protocol.Encode(MessageType.Disconnect, new byte[] { 1 }));
        stream.Position = 0;

        var first = await Protocol.ReadAsync(stream);
        var second = await Protocol.ReadAsync(stream);

        Assert.Equal(MessageType.Heartbeat, first!.Value.Type);
        Assert.Empty(first.Value.Payload);
        Assert.Equal(MessageType.Disconnect, second!.Value.Type);
        Assert.Equal(new byte[] { 1 }, second.Value.Payload);
    }

    [Fact]
    public async Task Read_Throws_On_Truncated_Body()
    {
        // length says 5 bytes follow, but only 2 are present
        byte[] truncated = { 0, 0, 0, 5, (byte)MessageType.Heartbeat, 0x01 };
        using var stream = new MemoryStream(truncated);
        await Assert.ThrowsAsync<EndOfStreamException>(() => Protocol.ReadAsync(stream));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter ProtocolTests`
Expected: FAIL — `Protocol` does not exist.

- [ ] **Step 3: Implement Protocol**

Create `src/RemoteAccess.Common/Protocol.cs`:

```csharp
using System.Buffers.Binary;

namespace RemoteAccess.Common;

/// <summary>Length-prefixed message framing over a byte stream.</summary>
public static class Protocol
{
    /// <summary>Hard cap so a malformed length cannot allocate unbounded memory (64 MB).</summary>
    public const int MaxMessageSize = 64 * 1024 * 1024;

    /// <summary>Frames a message: [4-byte big-endian length][type byte][payload].</summary>
    public static byte[] Encode(MessageType type, ReadOnlySpan<byte> payload)
    {
        var buffer = new byte[4 + 1 + payload.Length];
        BinaryPrimitives.WriteInt32BigEndian(buffer, 1 + payload.Length);
        buffer[4] = (byte)type;
        payload.CopyTo(buffer.AsSpan(5));
        return buffer;
    }

    /// <summary>
    /// Reads one framed message. Returns null on a clean end-of-stream (no bytes left).
    /// Throws <see cref="EndOfStreamException"/> if the stream ends mid-message.
    /// </summary>
    public static async Task<(MessageType Type, byte[] Payload)?> ReadAsync(
        Stream stream, CancellationToken ct = default)
    {
        var lengthBuffer = new byte[4];
        if (!await ReadExactlyAsync(stream, lengthBuffer, ct))
            return null; // clean EOF before any byte of a new message

        int length = BinaryPrimitives.ReadInt32BigEndian(lengthBuffer);
        if (length < 1 || length > MaxMessageSize)
            throw new InvalidDataException($"Invalid message length: {length}");

        var body = new byte[length];
        if (!await ReadExactlyAsync(stream, body, ct))
            throw new EndOfStreamException("Stream ended mid-message.");

        var type = (MessageType)body[0];
        var payload = body.AsSpan(1).ToArray();
        return (type, payload);
    }

    /// <summary>Fills the buffer fully. Returns false only if zero bytes were read (clean EOF).</summary>
    private static async Task<bool> ReadExactlyAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await stream.ReadAsync(buffer.AsMemory(offset), ct);
            if (read == 0)
            {
                if (offset == 0) return false;        // nothing started: clean EOF
                throw new EndOfStreamException();      // partial message: corrupt
            }
            offset += read;
        }
        return true;
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter ProtocolTests`
Expected: PASS, 4 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Protocol.cs tests/RemoteAccess.Common.Tests/ProtocolTests.cs
git commit -m "feat(common): add length-prefixed message framing"
```

---

### Task 4: IMessage interface and PayloadIo helper

**Files:**
- Create: `src/RemoteAccess.Common/IMessage.cs`
- Create: `src/RemoteAccess.Common/PayloadIo.cs`

This task adds shared infrastructure used by every message in Tasks 5–10. No test of its own — it is exercised through the message round-trip tests that follow.

- [ ] **Step 1: Create the IMessage interface**

Create `src/RemoteAccess.Common/IMessage.cs`:

```csharp
namespace RemoteAccess.Common;

/// <summary>A protocol message that knows its wire type and can serialize its payload.</summary>
public interface IMessage
{
    MessageType Type { get; }

    /// <summary>Serializes only the payload (the frame header is added by <see cref="Protocol.Encode"/>).</summary>
    byte[] Serialize();
}
```

- [ ] **Step 2: Create the PayloadIo helper**

Create `src/RemoteAccess.Common/PayloadIo.cs`:

```csharp
using System.Text;

namespace RemoteAccess.Common;

/// <summary>
/// DRY helpers for payload (de)serialization with a fixed convention:
/// little-endian primitives, UTF-8 length-prefixed strings, int-length-prefixed byte blocks.
/// </summary>
internal static class PayloadIo
{
    public static byte[] Write(Action<BinaryWriter> write)
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true))
            write(w);
        return ms.ToArray();
    }

    public static T Read<T>(byte[] payload, Func<BinaryReader, T> read)
    {
        using var ms = new MemoryStream(payload);
        using var r = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);
        return read(r);
    }

    /// <summary>Writes an int length prefix followed by the raw bytes.</summary>
    public static void WriteBytes(this BinaryWriter w, byte[] data)
    {
        w.Write(data.Length);
        w.Write(data);
    }

    /// <summary>Reads an int length prefix and that many bytes.</summary>
    public static byte[] ReadBytes(this BinaryReader r)
    {
        int length = r.ReadInt32();
        return r.ReadBytes(length);
    }
}
```

- [ ] **Step 3: Add InternalsVisibleTo so tests can reach internal helpers if needed**

Add to `src/RemoteAccess.Common/RemoteAccess.Common.csproj` inside the `<Project>` element:

```xml
  <ItemGroup>
    <InternalsVisibleTo Include="RemoteAccess.Common.Tests" />
  </ItemGroup>
```

- [ ] **Step 4: Build to verify it compiles**

Run: `dotnet build`
Expected: Build succeeded.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/IMessage.cs src/RemoteAccess.Common/PayloadIo.cs src/RemoteAccess.Common/RemoteAccess.Common.csproj
git commit -m "feat(common): add IMessage interface and PayloadIo helpers"
```

---

### Task 5: Auth and ScreenInfo messages

**Files:**
- Create: `src/RemoteAccess.Common/Messages/AuthRequestMessage.cs`
- Create: `src/RemoteAccess.Common/Messages/AuthResultMessage.cs`
- Create: `src/RemoteAccess.Common/Messages/ScreenInfoMessage.cs`
- Test: `tests/RemoteAccess.Common.Tests/Messages/AuthAndScreenInfoTests.cs`

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/Messages/AuthAndScreenInfoTests.cs`:

```csharp
using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests.Messages;

public class AuthAndScreenInfoTests
{
    [Fact]
    public void AuthRequest_RoundTrips()
    {
        var msg = new AuthRequestMessage("hunter2");
        var back = AuthRequestMessage.Deserialize(msg.Serialize());
        Assert.Equal("hunter2", back.Password);
        Assert.Equal(MessageType.AuthRequest, msg.Type);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AuthResult_RoundTrips(bool ok)
    {
        var msg = new AuthResultMessage(ok);
        var back = AuthResultMessage.Deserialize(msg.Serialize());
        Assert.Equal(ok, back.Ok);
        Assert.Equal(MessageType.AuthResult, msg.Type);
    }

    [Fact]
    public void ScreenInfo_RoundTrips()
    {
        var msg = new ScreenInfoMessage(1920, 1080);
        var back = ScreenInfoMessage.Deserialize(msg.Serialize());
        Assert.Equal(1920, back.Width);
        Assert.Equal(1080, back.Height);
        Assert.Equal(MessageType.ScreenInfo, msg.Type);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter AuthAndScreenInfoTests`
Expected: FAIL — message types do not exist.

- [ ] **Step 3: Implement the three messages**

Create `src/RemoteAccess.Common/Messages/AuthRequestMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

public sealed record AuthRequestMessage(string Password) : IMessage
{
    public MessageType Type => MessageType.AuthRequest;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Password));

    public static AuthRequestMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new AuthRequestMessage(r.ReadString()));
}
```

Create `src/RemoteAccess.Common/Messages/AuthResultMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

public sealed record AuthResultMessage(bool Ok) : IMessage
{
    public MessageType Type => MessageType.AuthResult;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Ok));

    public static AuthResultMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new AuthResultMessage(r.ReadBoolean()));
}
```

Create `src/RemoteAccess.Common/Messages/ScreenInfoMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

public sealed record ScreenInfoMessage(int Width, int Height) : IMessage
{
    public MessageType Type => MessageType.ScreenInfo;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(Width);
        w.Write(Height);
    });

    public static ScreenInfoMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new ScreenInfoMessage(r.ReadInt32(), r.ReadInt32()));
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter AuthAndScreenInfoTests`
Expected: PASS, 4 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Messages tests/RemoteAccess.Common.Tests/Messages
git commit -m "feat(common): add AuthRequest, AuthResult, ScreenInfo messages"
```

---

### Task 6: Input messages (MouseInput, KeyInput)

**Files:**
- Create: `src/RemoteAccess.Common/Messages/MouseInputMessage.cs`
- Create: `src/RemoteAccess.Common/Messages/KeyInputMessage.cs`
- Test: `tests/RemoteAccess.Common.Tests/Messages/InputMessagesTests.cs`

`MouseButtons` is a `[Flags]` byte so multiple buttons can be held at once. Coordinates are the remote-screen pixel position (the Viewer converts before sending — see Task 11).

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/Messages/InputMessagesTests.cs`:

```csharp
using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests.Messages;

public class InputMessagesTests
{
    [Fact]
    public void MouseInput_RoundTrips_With_Multiple_Buttons()
    {
        var msg = new MouseInputMessage(
            X: 640, Y: 480,
            Buttons: MouseButtons.Left | MouseButtons.Right,
            WheelDelta: -120);

        var back = MouseInputMessage.Deserialize(msg.Serialize());

        Assert.Equal(640, back.X);
        Assert.Equal(480, back.Y);
        Assert.Equal(MouseButtons.Left | MouseButtons.Right, back.Buttons);
        Assert.Equal(-120, back.WheelDelta);
        Assert.Equal(MessageType.MouseInput, msg.Type);
    }

    [Fact]
    public void KeyInput_RoundTrips()
    {
        var msg = new KeyInputMessage(VirtualKey: 0x41, IsDown: true);
        var back = KeyInputMessage.Deserialize(msg.Serialize());

        Assert.Equal(0x41, back.VirtualKey);
        Assert.True(back.IsDown);
        Assert.Equal(MessageType.KeyInput, msg.Type);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter InputMessagesTests`
Expected: FAIL — types do not exist.

- [ ] **Step 3: Implement the input messages**

Create `src/RemoteAccess.Common/Messages/MouseInputMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

/// <summary>Mouse buttons held in a frame. Combine with bitwise OR.</summary>
[Flags]
public enum MouseButtons : byte
{
    None = 0,
    Left = 1,
    Right = 2,
    Middle = 4,
}

/// <summary>X/Y are absolute pixel coordinates on the remote screen.</summary>
public sealed record MouseInputMessage(int X, int Y, MouseButtons Buttons, int WheelDelta) : IMessage
{
    public MessageType Type => MessageType.MouseInput;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(X);
        w.Write(Y);
        w.Write((byte)Buttons);
        w.Write(WheelDelta);
    });

    public static MouseInputMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new MouseInputMessage(
            r.ReadInt32(),
            r.ReadInt32(),
            (MouseButtons)r.ReadByte(),
            r.ReadInt32()));
}
```

Create `src/RemoteAccess.Common/Messages/KeyInputMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

/// <summary>A single key transition. VirtualKey is a Win32 VK_* code.</summary>
public sealed record KeyInputMessage(int VirtualKey, bool IsDown) : IMessage
{
    public MessageType Type => MessageType.KeyInput;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(VirtualKey);
        w.Write(IsDown);
    });

    public static KeyInputMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new KeyInputMessage(r.ReadInt32(), r.ReadBoolean()));
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter InputMessagesTests`
Expected: PASS, 2 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Messages tests/RemoteAccess.Common.Tests/Messages
git commit -m "feat(common): add MouseInput and KeyInput messages"
```

---

### Task 7: ClipboardUpdate and FrameTile messages

**Files:**
- Create: `src/RemoteAccess.Common/Messages/ClipboardUpdateMessage.cs`
- Create: `src/RemoteAccess.Common/Messages/FrameTileMessage.cs`
- Test: `tests/RemoteAccess.Common.Tests/Messages/ClipboardAndFrameTileTests.cs`

`FrameTileMessage` carries the tile's rectangle plus its JPEG-encoded bytes.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/Messages/ClipboardAndFrameTileTests.cs`:

```csharp
using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests.Messages;

public class ClipboardAndFrameTileTests
{
    [Fact]
    public void ClipboardUpdate_RoundTrips_Unicode()
    {
        var msg = new ClipboardUpdateMessage("olá — café ☕");
        var back = ClipboardUpdateMessage.Deserialize(msg.Serialize());
        Assert.Equal("olá — café ☕", back.Text);
        Assert.Equal(MessageType.ClipboardUpdate, msg.Type);
    }

    [Fact]
    public void FrameTile_RoundTrips_Rect_And_Bytes()
    {
        byte[] jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10 };
        var msg = new FrameTileMessage(new PixelRect(256, 0, 256, 200), jpeg);

        var back = FrameTileMessage.Deserialize(msg.Serialize());

        Assert.Equal(new PixelRect(256, 0, 256, 200), back.Region);
        Assert.Equal(jpeg, back.JpegBytes);
        Assert.Equal(MessageType.FrameTile, msg.Type);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter ClipboardAndFrameTileTests`
Expected: FAIL — types do not exist.

- [ ] **Step 3: Implement the messages**

Create `src/RemoteAccess.Common/Messages/ClipboardUpdateMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

public sealed record ClipboardUpdateMessage(string Text) : IMessage
{
    public MessageType Type => MessageType.ClipboardUpdate;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Text));

    public static ClipboardUpdateMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new ClipboardUpdateMessage(r.ReadString()));
}
```

Create `src/RemoteAccess.Common/Messages/FrameTileMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

/// <summary>One changed screen tile: its position/size plus JPEG-compressed pixels.</summary>
public sealed record FrameTileMessage(PixelRect Region, byte[] JpegBytes) : IMessage
{
    public MessageType Type => MessageType.FrameTile;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(Region.X);
        w.Write(Region.Y);
        w.Write(Region.Width);
        w.Write(Region.Height);
        w.WriteBytes(JpegBytes);
    });

    public static FrameTileMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r =>
        {
            var region = new PixelRect(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32());
            var jpeg = r.ReadBytes();
            return new FrameTileMessage(region, jpeg);
        });
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter ClipboardAndFrameTileTests`
Expected: PASS, 2 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Messages tests/RemoteAccess.Common.Tests/Messages
git commit -m "feat(common): add ClipboardUpdate and FrameTile messages"
```

---

### Task 8: File transfer and control messages

**Files:**
- Create: `src/RemoteAccess.Common/Messages/FileOfferMessage.cs`
- Create: `src/RemoteAccess.Common/Messages/FileChunkMessage.cs`
- Create: `src/RemoteAccess.Common/Messages/FileEndMessage.cs`
- Create: `src/RemoteAccess.Common/Messages/HeartbeatMessage.cs`
- Create: `src/RemoteAccess.Common/Messages/DisconnectMessage.cs`
- Test: `tests/RemoteAccess.Common.Tests/Messages/FileAndControlMessagesTests.cs`

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/Messages/FileAndControlMessagesTests.cs`:

```csharp
using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests.Messages;

public class FileAndControlMessagesTests
{
    [Fact]
    public void FileOffer_RoundTrips()
    {
        var msg = new FileOfferMessage("relatorio.pdf", 1048576);
        var back = FileOfferMessage.Deserialize(msg.Serialize());
        Assert.Equal("relatorio.pdf", back.FileName);
        Assert.Equal(1048576, back.SizeBytes);
        Assert.Equal(MessageType.FileOffer, msg.Type);
    }

    [Fact]
    public void FileChunk_RoundTrips()
    {
        byte[] data = { 1, 2, 3, 4, 5 };
        var msg = new FileChunkMessage(Sequence: 7, Data: data);
        var back = FileChunkMessage.Deserialize(msg.Serialize());
        Assert.Equal(7, back.Sequence);
        Assert.Equal(data, back.Data);
        Assert.Equal(MessageType.FileChunk, msg.Type);
    }

    [Fact]
    public void FileEnd_RoundTrips()
    {
        var msg = new FileEndMessage("abc123def456");
        var back = FileEndMessage.Deserialize(msg.Serialize());
        Assert.Equal("abc123def456", back.Sha256Hex);
        Assert.Equal(MessageType.FileEnd, msg.Type);
    }

    [Fact]
    public void Heartbeat_Serializes_To_Empty_Payload()
    {
        var msg = new HeartbeatMessage();
        Assert.Empty(msg.Serialize());
        Assert.Equal(MessageType.Heartbeat, msg.Type);
    }

    [Fact]
    public void Disconnect_RoundTrips_Reason()
    {
        var msg = new DisconnectMessage("encerrado pelo cliente");
        var back = DisconnectMessage.Deserialize(msg.Serialize());
        Assert.Equal("encerrado pelo cliente", back.Reason);
        Assert.Equal(MessageType.Disconnect, msg.Type);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter FileAndControlMessagesTests`
Expected: FAIL — types do not exist.

- [ ] **Step 3: Implement the messages**

Create `src/RemoteAccess.Common/Messages/FileOfferMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

public sealed record FileOfferMessage(string FileName, long SizeBytes) : IMessage
{
    public MessageType Type => MessageType.FileOffer;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(FileName);
        w.Write(SizeBytes);
    });

    public static FileOfferMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new FileOfferMessage(r.ReadString(), r.ReadInt64()));
}
```

Create `src/RemoteAccess.Common/Messages/FileChunkMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

public sealed record FileChunkMessage(int Sequence, byte[] Data) : IMessage
{
    public MessageType Type => MessageType.FileChunk;

    public byte[] Serialize() => PayloadIo.Write(w =>
    {
        w.Write(Sequence);
        w.WriteBytes(Data);
    });

    public static FileChunkMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r =>
        {
            int seq = r.ReadInt32();
            byte[] data = r.ReadBytes();
            return new FileChunkMessage(seq, data);
        });
}
```

Create `src/RemoteAccess.Common/Messages/FileEndMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

public sealed record FileEndMessage(string Sha256Hex) : IMessage
{
    public MessageType Type => MessageType.FileEnd;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Sha256Hex));

    public static FileEndMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new FileEndMessage(r.ReadString()));
}
```

Create `src/RemoteAccess.Common/Messages/HeartbeatMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

public sealed record HeartbeatMessage : IMessage
{
    public MessageType Type => MessageType.Heartbeat;

    public byte[] Serialize() => Array.Empty<byte>();

    public static HeartbeatMessage Deserialize(byte[] payload) => new();
}
```

Create `src/RemoteAccess.Common/Messages/DisconnectMessage.cs`:

```csharp
namespace RemoteAccess.Common.Messages;

public sealed record DisconnectMessage(string Reason) : IMessage
{
    public MessageType Type => MessageType.Disconnect;

    public byte[] Serialize() => PayloadIo.Write(w => w.Write(Reason));

    public static DisconnectMessage Deserialize(byte[] payload) =>
        PayloadIo.Read(payload, r => new DisconnectMessage(r.ReadString()));
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter FileAndControlMessagesTests`
Expected: PASS, 5 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Messages tests/RemoteAccess.Common.Tests/Messages
git commit -m "feat(common): add file transfer and control messages"
```

---

### Task 9: MessageCodec (decode payload to typed message)

**Files:**
- Create: `src/RemoteAccess.Common/MessageCodec.cs`
- Test: `tests/RemoteAccess.Common.Tests/MessageCodecTests.cs`

The receive loop in Host/Viewer will call `Protocol.ReadAsync` to get `(type, payload)`, then `MessageCodec.Decode` to turn it into a typed `IMessage`. This central dispatcher keeps the mapping in one place.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/MessageCodecTests.cs`:

```csharp
using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common.Tests;

public class MessageCodecTests
{
    [Fact]
    public void Decode_Returns_Correct_Concrete_Type()
    {
        var original = new MouseInputMessage(100, 200, MouseButtons.Left, 0);
        IMessage decoded = MessageCodec.Decode(MessageType.MouseInput, original.Serialize());

        var mouse = Assert.IsType<MouseInputMessage>(decoded);
        Assert.Equal(100, mouse.X);
        Assert.Equal(200, mouse.Y);
    }

    [Fact]
    public void Decode_Handles_Every_Declared_MessageType()
    {
        foreach (MessageType type in Enum.GetValues<MessageType>())
        {
            byte[] payload = SamplePayloadFor(type);
            IMessage decoded = MessageCodec.Decode(type, payload);
            Assert.Equal(type, decoded.Type);
        }
    }

    [Fact]
    public void Decode_Throws_On_Unknown_Type()
    {
        Assert.Throws<NotSupportedException>(() => MessageCodec.Decode((MessageType)200, Array.Empty<byte>()));
    }

    private static byte[] SamplePayloadFor(MessageType type) => type switch
    {
        MessageType.AuthRequest => new AuthRequestMessage("p").Serialize(),
        MessageType.AuthResult => new AuthResultMessage(true).Serialize(),
        MessageType.ScreenInfo => new ScreenInfoMessage(1, 1).Serialize(),
        MessageType.FrameTile => new FrameTileMessage(new PixelRect(0, 0, 1, 1), new byte[] { 1 }).Serialize(),
        MessageType.MouseInput => new MouseInputMessage(0, 0, MouseButtons.None, 0).Serialize(),
        MessageType.KeyInput => new KeyInputMessage(65, true).Serialize(),
        MessageType.ClipboardUpdate => new ClipboardUpdateMessage("x").Serialize(),
        MessageType.FileOffer => new FileOfferMessage("f", 1).Serialize(),
        MessageType.FileChunk => new FileChunkMessage(0, new byte[] { 1 }).Serialize(),
        MessageType.FileEnd => new FileEndMessage("h").Serialize(),
        MessageType.Heartbeat => new HeartbeatMessage().Serialize(),
        MessageType.Disconnect => new DisconnectMessage("r").Serialize(),
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter MessageCodecTests`
Expected: FAIL — `MessageCodec` does not exist.

- [ ] **Step 3: Implement MessageCodec**

Create `src/RemoteAccess.Common/MessageCodec.cs`:

```csharp
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Common;

/// <summary>Maps a wire (type, payload) pair to its concrete <see cref="IMessage"/>.</summary>
public static class MessageCodec
{
    public static IMessage Decode(MessageType type, byte[] payload) => type switch
    {
        MessageType.AuthRequest => AuthRequestMessage.Deserialize(payload),
        MessageType.AuthResult => AuthResultMessage.Deserialize(payload),
        MessageType.ScreenInfo => ScreenInfoMessage.Deserialize(payload),
        MessageType.FrameTile => FrameTileMessage.Deserialize(payload),
        MessageType.MouseInput => MouseInputMessage.Deserialize(payload),
        MessageType.KeyInput => KeyInputMessage.Deserialize(payload),
        MessageType.ClipboardUpdate => ClipboardUpdateMessage.Deserialize(payload),
        MessageType.FileOffer => FileOfferMessage.Deserialize(payload),
        MessageType.FileChunk => FileChunkMessage.Deserialize(payload),
        MessageType.FileEnd => FileEndMessage.Deserialize(payload),
        MessageType.Heartbeat => HeartbeatMessage.Deserialize(payload),
        MessageType.Disconnect => DisconnectMessage.Deserialize(payload),
        _ => throw new NotSupportedException($"Unknown message type: {type}"),
    };
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter MessageCodecTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/MessageCodec.cs tests/RemoteAccess.Common.Tests/MessageCodecTests.cs
git commit -m "feat(common): add MessageCodec dispatcher"
```

---

### Task 10: Hashing (SHA-256 hex)

**Files:**
- Create: `src/RemoteAccess.Common/Hashing.cs`
- Test: `tests/RemoteAccess.Common.Tests/HashingTests.cs`

Used by file transfer to verify integrity (`FileEndMessage.Sha256Hex`).

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/HashingTests.cs`:

```csharp
using System.Text;
using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class HashingTests
{
    [Fact]
    public void Sha256Hex_Of_Empty_Input_Matches_Known_Vector()
    {
        Assert.Equal(
            "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855",
            Hashing.Sha256Hex(Array.Empty<byte>()));
    }

    [Fact]
    public void Sha256Hex_Of_Abc_Matches_Known_Vector()
    {
        Assert.Equal(
            "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad",
            Hashing.Sha256Hex(Encoding.ASCII.GetBytes("abc")));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter HashingTests`
Expected: FAIL — `Hashing` does not exist.

- [ ] **Step 3: Implement Hashing**

Create `src/RemoteAccess.Common/Hashing.cs`:

```csharp
using System.Security.Cryptography;

namespace RemoteAccess.Common;

public static class Hashing
{
    /// <summary>Lower-case hex SHA-256 of the given bytes.</summary>
    public static string Sha256Hex(ReadOnlySpan<byte> data)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(data, hash);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter HashingTests`
Expected: PASS, 2 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Hashing.cs tests/RemoteAccess.Common.Tests/HashingTests.cs
git commit -m "feat(common): add SHA-256 hashing helper"
```

---

### Task 11: RemoteCoordinates (viewer↔remote scaling)

**Files:**
- Create: `src/RemoteAccess.Common/RemoteCoordinates.cs`
- Test: `tests/RemoteAccess.Common.Tests/RemoteCoordinatesTests.cs`

The Viewer renders the remote screen scaled into its window. When the user moves the mouse to `(viewerX, viewerY)` inside the displayed image (of size `displayWidth × displayHeight`), we map it to the real remote pixel, then to the 0–65535 absolute range that `SendInput` uses on the Host (done in Plan 2).

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/RemoteCoordinatesTests.cs`:

```csharp
using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class RemoteCoordinatesTests
{
    [Fact]
    public void ViewerToRemote_Maps_Center_To_Center()
    {
        var (x, y) = RemoteCoordinates.ViewerToRemote(
            viewerX: 400, viewerY: 300,
            displayWidth: 800, displayHeight: 600,
            remoteWidth: 1920, remoteHeight: 1080);

        Assert.Equal(960, x);
        Assert.Equal(540, y);
    }

    [Fact]
    public void ViewerToRemote_Clamps_To_Screen_Bounds()
    {
        var (x, y) = RemoteCoordinates.ViewerToRemote(
            viewerX: 1000, viewerY: -50,
            displayWidth: 800, displayHeight: 600,
            remoteWidth: 1920, remoteHeight: 1080);

        Assert.Equal(1919, x);   // clamped to remoteWidth - 1
        Assert.Equal(0, y);      // clamped to 0
    }

    [Fact]
    public void ViewerToRemote_Returns_Origin_For_Zero_Display()
    {
        var (x, y) = RemoteCoordinates.ViewerToRemote(10, 10, 0, 0, 1920, 1080);
        Assert.Equal(0, x);
        Assert.Equal(0, y);
    }

    [Fact]
    public void ToAbsolute_Maps_Endpoints_And_Midpoint()
    {
        Assert.Equal(0, RemoteCoordinates.ToAbsolute(0, 1920));
        Assert.Equal(65535, RemoteCoordinates.ToAbsolute(1919, 1920));
        Assert.Equal(32785, RemoteCoordinates.ToAbsolute(960, 1920)); // round(960*65535/1919)
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter RemoteCoordinatesTests`
Expected: FAIL — `RemoteCoordinates` does not exist.

- [ ] **Step 3: Implement RemoteCoordinates**

Create `src/RemoteAccess.Common/RemoteCoordinates.cs`:

```csharp
namespace RemoteAccess.Common;

public static class RemoteCoordinates
{
    /// <summary>Maps a point in the displayed (scaled) image to a remote-screen pixel, clamped to bounds.</summary>
    public static (int X, int Y) ViewerToRemote(
        int viewerX, int viewerY,
        int displayWidth, int displayHeight,
        int remoteWidth, int remoteHeight)
    {
        if (displayWidth <= 0 || displayHeight <= 0)
            return (0, 0);

        int x = (int)Math.Round((double)viewerX / displayWidth * remoteWidth);
        int y = (int)Math.Round((double)viewerY / displayHeight * remoteHeight);

        x = Math.Clamp(x, 0, remoteWidth - 1);
        y = Math.Clamp(y, 0, remoteHeight - 1);
        return (x, y);
    }

    /// <summary>Maps a pixel coordinate to the 0–65535 absolute range used by SendInput.</summary>
    public static int ToAbsolute(int coordinate, int dimension)
    {
        if (dimension <= 1)
            return 0;
        return (int)Math.Round((double)coordinate * 65535 / (dimension - 1));
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter RemoteCoordinatesTests`
Expected: PASS, 4 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/RemoteCoordinates.cs tests/RemoteAccess.Common.Tests/RemoteCoordinatesTests.cs
git commit -m "feat(common): add viewer<->remote coordinate scaling"
```

---

### Task 12: Tiling (dirty rectangles → grid tiles)

**Files:**
- Create: `src/RemoteAccess.Common/Tiling.cs`
- Test: `tests/RemoteAccess.Common.Tests/TilingTests.cs`

The Host gets changed regions ("dirty rects") from screen capture. `Tiling` converts a region into the set of fixed grid cells (e.g. 256×256) it touches, clamped to the screen, and de-duplicates cells shared by multiple regions. The Host then JPEG-encodes one `FrameTileMessage` per distinct cell.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/TilingTests.cs`:

```csharp
using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class TilingTests
{
    [Fact]
    public void TilesForRegion_Covers_Region_With_Clamped_Edge_Tiles()
    {
        // A 300x300 region at origin on a 1920x1080 screen, tile size 256,
        // touches a 2x2 block of grid cells. The right/bottom cells are clamped.
        var tiles = Tiling.TilesForRegion(
            new PixelRect(0, 0, 300, 300), tileSize: 256, screenWidth: 1920, screenHeight: 1080);

        Assert.Equal(4, tiles.Count);
        Assert.Contains(new PixelRect(0, 0, 256, 256), tiles);
        Assert.Contains(new PixelRect(256, 0, 256, 256), tiles);
        Assert.Contains(new PixelRect(0, 256, 256, 256), tiles);
        Assert.Contains(new PixelRect(256, 256, 256, 256), tiles);
    }

    [Fact]
    public void TilesForRegion_Clamps_Tile_Size_At_Screen_Edge()
    {
        // Screen is 300x300, tile size 256 -> the second column/row tiles are only 44 wide/tall.
        var tiles = Tiling.TilesForRegion(
            new PixelRect(0, 0, 300, 300), tileSize: 256, screenWidth: 300, screenHeight: 300);

        Assert.Contains(new PixelRect(256, 0, 44, 256), tiles);
        Assert.Contains(new PixelRect(0, 256, 256, 44), tiles);
        Assert.Contains(new PixelRect(256, 256, 44, 44), tiles);
    }

    [Fact]
    public void DistinctTiles_Deduplicates_Cells_Shared_By_Two_Regions()
    {
        // Two overlapping regions that both touch the (0,0) tile.
        var regions = new[]
        {
            new PixelRect(0, 0, 100, 100),
            new PixelRect(50, 50, 100, 100),
        };

        var tiles = Tiling.DistinctTiles(regions, tileSize: 256, screenWidth: 1920, screenHeight: 1080);

        Assert.Single(tiles);
        Assert.Equal(new PixelRect(0, 0, 256, 256), tiles[0]);
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter TilingTests`
Expected: FAIL — `Tiling` does not exist.

- [ ] **Step 3: Implement Tiling**

Create `src/RemoteAccess.Common/Tiling.cs`:

```csharp
namespace RemoteAccess.Common;

/// <summary>Converts changed screen regions into fixed grid tiles for encoding.</summary>
public static class Tiling
{
    /// <summary>Returns the grid-aligned tiles a region overlaps, clamped to the screen bounds.</summary>
    public static IReadOnlyList<PixelRect> TilesForRegion(
        PixelRect region, int tileSize, int screenWidth, int screenHeight)
    {
        var result = new List<PixelRect>();
        if (region.Width <= 0 || region.Height <= 0 || tileSize <= 0)
            return result;

        int left = Math.Max(0, region.X);
        int top = Math.Max(0, region.Y);
        int right = Math.Min(screenWidth, region.X + region.Width);
        int bottom = Math.Min(screenHeight, region.Y + region.Height);
        if (right <= left || bottom <= top)
            return result;

        int startCol = left / tileSize;
        int endCol = (right - 1) / tileSize;
        int startRow = top / tileSize;
        int endRow = (bottom - 1) / tileSize;

        for (int row = startRow; row <= endRow; row++)
        {
            for (int col = startCol; col <= endCol; col++)
            {
                int x = col * tileSize;
                int y = row * tileSize;
                int w = Math.Min(tileSize, screenWidth - x);
                int h = Math.Min(tileSize, screenHeight - y);
                if (w > 0 && h > 0)
                    result.Add(new PixelRect(x, y, w, h));
            }
        }
        return result;
    }

    /// <summary>Union of tiles across many regions, with duplicate cells removed.</summary>
    public static IReadOnlyList<PixelRect> DistinctTiles(
        IEnumerable<PixelRect> regions, int tileSize, int screenWidth, int screenHeight)
    {
        var seen = new HashSet<(int X, int Y)>();
        var result = new List<PixelRect>();
        foreach (var region in regions)
        {
            foreach (var tile in TilesForRegion(region, tileSize, screenWidth, screenHeight))
            {
                if (seen.Add((tile.X, tile.Y)))
                    result.Add(tile);
            }
        }
        return result;
    }
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter TilingTests`
Expected: PASS, 3 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Tiling.cs tests/RemoteAccess.Common.Tests/TilingTests.cs
git commit -m "feat(common): add dirty-rect tiling"
```

---

### Task 13: ClipboardGuard (anti-echo)

**Files:**
- Create: `src/RemoteAccess.Common/ClipboardGuard.cs`
- Test: `tests/RemoteAccess.Common.Tests/ClipboardGuardTests.cs`

Both sides watch the OS clipboard and send `ClipboardUpdate` on change. Without a guard, applying an incoming update would fire the local change listener and echo it straight back, causing a loop. `ClipboardGuard` records the last text we sent or applied and suppresses re-sending identical text.

- [ ] **Step 1: Write the failing tests**

Create `tests/RemoteAccess.Common.Tests/ClipboardGuardTests.cs`:

```csharp
using RemoteAccess.Common;

namespace RemoteAccess.Common.Tests;

public class ClipboardGuardTests
{
    [Fact]
    public void Sends_New_Text_By_Default()
    {
        var guard = new ClipboardGuard();
        Assert.True(guard.ShouldSend("hello"));
    }

    [Fact]
    public void Does_Not_Echo_Text_That_Was_Just_Applied()
    {
        var guard = new ClipboardGuard();
        guard.MarkApplied("from remote");
        Assert.False(guard.ShouldSend("from remote"));
    }

    [Fact]
    public void Sends_Again_When_Text_Differs_From_Last()
    {
        var guard = new ClipboardGuard();
        guard.MarkApplied("from remote");
        Assert.True(guard.ShouldSend("something new"));
    }

    [Fact]
    public void Does_Not_Resend_Text_We_Already_Sent()
    {
        var guard = new ClipboardGuard();
        guard.MarkSent("local copy");
        Assert.False(guard.ShouldSend("local copy"));
    }
}
```

- [ ] **Step 2: Run the tests to verify they fail**

Run: `dotnet test --filter ClipboardGuardTests`
Expected: FAIL — `ClipboardGuard` does not exist.

- [ ] **Step 3: Implement ClipboardGuard**

Create `src/RemoteAccess.Common/ClipboardGuard.cs`:

```csharp
namespace RemoteAccess.Common;

/// <summary>
/// Prevents clipboard sync loops by remembering the last text sent or applied,
/// so an applied remote update is not echoed back to the sender.
/// </summary>
public sealed class ClipboardGuard
{
    private string? _last;

    /// <summary>True if this text differs from the last we sent or applied.</summary>
    public bool ShouldSend(string text) => !string.Equals(text, _last, StringComparison.Ordinal);

    /// <summary>Record text we received from the peer and wrote to the local clipboard.</summary>
    public void MarkApplied(string text) => _last = text;

    /// <summary>Record text we sent to the peer.</summary>
    public void MarkSent(string text) => _last = text;
}
```

- [ ] **Step 4: Run the tests to verify they pass**

Run: `dotnet test --filter ClipboardGuardTests`
Expected: PASS, 4 tests.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/ClipboardGuard.cs tests/RemoteAccess.Common.Tests/ClipboardGuardTests.cs
git commit -m "feat(common): add clipboard anti-echo guard"
```

---

### Task 14: Full suite green + final commit

**Files:** none (verification only)

- [ ] **Step 1: Run the entire test suite**

Run: `dotnet test`
Expected: PASS — all tests across every `*Tests` class green (35+ tests), 0 failures.

- [ ] **Step 2: Build in Release to confirm no warnings break the build**

Run: `dotnet build -c Release`
Expected: Build succeeded.

- [ ] **Step 3: Tag the milestone commit (if the working tree has any uncommitted formatting changes)**

```bash
git add -A
git commit -m "chore(common): finalize protocol library" --allow-empty
```

---

## Self-Review (completed by plan author)

**Spec coverage (Common-relevant items):**
- Wire framing `[length][type][payload]` → Task 3. ✓
- All 12 message types from the spec's protocol table → Tasks 5–8 (Auth, ScreenInfo, FrameTile, MouseInput, KeyInput, ClipboardUpdate, FileOffer/Chunk/End, Heartbeat, Disconnect). ✓
- Tile splitting → Task 12. ✓
- File chunking/reassembly checksum → `FileChunk`/`FileEnd` (Task 8) + `Hashing` (Task 10). Reassembly itself runs in Host/Viewer (Plans 2/3); Common provides the pieces. ✓
- Clipboard anti-echo → Task 13. ✓
- Coordinate scaling → Task 11. ✓
- Decode dispatcher for the receive loop → Task 9. ✓

Items deferred to later plans by design (not gaps in this plan): DXGI/GDI capture, SendInput, WPF UI, TCP listener/client, heartbeat timing loop, file read/write, loopback integration test. These appear in Plans 2–4.

**Placeholder scan:** No TBD/TODO; every code step contains complete, runnable code. ✓

**Type consistency:** Property/type names are consistent across tasks — `PixelRect(X,Y,Width,Height)`, `FrameTileMessage.Region`/`.JpegBytes`, `MouseButtons` flags, `MessageCodec.Decode`, `ClipboardGuard.ShouldSend/MarkApplied/MarkSent`, `RemoteCoordinates.ViewerToRemote/ToAbsolute`, `Tiling.TilesForRegion/DistinctTiles`. The `MessageCodec` test references every concrete message type defined in Tasks 5–8. ✓

---

## Roadmap (subsequent plans)

- **Plan 2 — `RemoteAccess.Host`:** TCP listener + auth handshake; DXGI Desktop Duplication capture with GDI fallback; JPEG encoding of full frame + dirty tiles (uses `Tiling`); `SendInput` mouse/keyboard injection (uses `ToAbsolute`); clipboard listener (uses `ClipboardGuard`); file receive/send (uses `Hashing`); heartbeat + disconnect; WPF status window (IP + session password + state).
- **Plan 3 — `RemoteAccess.Viewer`:** connect dialog (IP + password); TCP client + auth; frame rendering (apply tiles to a backing bitmap, display scaled); local input capture → send (uses `ViewerToRemote`); clipboard sync; file transfer UI with progress; heartbeat + return-to-idle on drop.
- **Plan 4 — Integration:** loopback integration test driving a full scripted session over `127.0.0.1`; manual test checklist for screen capture, `SendInput`, and a real two-machine session over the VPN.
