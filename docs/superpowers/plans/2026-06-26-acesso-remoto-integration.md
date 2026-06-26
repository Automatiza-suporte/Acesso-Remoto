# RemoteAccess Integration Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Prove the protocol/networking/auth/file-transfer stack works end-to-end over a **real TCP loopback** connection, and document the manual end-to-end test for a true two-machine session over the VPN.

**Architecture:** A `net8.0` integration test project that opens a real `TcpListener`/`TcpClient` pair on `127.0.0.1`, runs the shared `RemoteAccess.Common` stack (`MessageChannel`, `AuthHandshake`, `FileSender`/`FileReceiver`, message framing) across the socket, and asserts on the results. The OS-bound pieces (real screen capture, `SendInput`, WPF) are out of scope for automation and are covered by a consolidated manual checklist.

**Tech Stack:** C# / .NET 8, xUnit, `System.Net.Sockets`.

This is **Plan 4 of 4**. It depends on **Plan 1 (Common)** and the shared units added in **Plan 2**.

> **Scope note:** A fully automated test that drives `HostConnection`/`ViewerConnection` would pull in GDI capture, `SendInput`, and WPF — none of which run reliably headless/in CI. So automation targets the deterministic networked core (auth + framing + file transfer over real sockets). Whole-app behaviour (live screen, real input injection, clipboard, the WPF windows) is verified by the manual checklists from Plans 2 and 3, consolidated here.

---

## File Structure

```
tests/RemoteAccess.Integration.Tests/
  RemoteAccess.Integration.Tests.csproj   # net8.0, refs Common
  LoopbackHarness.cs                       # spins up a TcpListener + connected client pair
  AuthOverTcpTests.cs                      # handshake over a real socket
  FileTransferOverTcpTests.cs              # FileSender -> sockets -> FileReceiver
  FramingOverTcpTests.cs                   # many messages stream intact over a socket
docs/manual-tests/end-to-end-checklist.md  # two-machine VPN session test plan
```

---

### Task 1: Integration test project + loopback harness

**Files:**
- Create: `tests/RemoteAccess.Integration.Tests/RemoteAccess.Integration.Tests.csproj`
- Create: `tests/RemoteAccess.Integration.Tests/LoopbackHarness.cs`
- Modify: `RemoteAccess.slnx`

- [ ] **Step 1: Create the project**

```bash
dotnet new xunit -n RemoteAccess.Integration.Tests -o tests/RemoteAccess.Integration.Tests -f net8.0
dotnet sln add tests/RemoteAccess.Integration.Tests/RemoteAccess.Integration.Tests.csproj
dotnet add tests/RemoteAccess.Integration.Tests/RemoteAccess.Integration.Tests.csproj reference src/RemoteAccess.Common/RemoteAccess.Common.csproj
rm tests/RemoteAccess.Integration.Tests/UnitTest1.cs
```

If `dotnet new -f net8.0` is rejected by the SDK, create with the default TFM and edit the csproj `<TargetFramework>` to `net8.0`.

- [ ] **Step 2: Write the harness**

Create `tests/RemoteAccess.Integration.Tests/LoopbackHarness.cs`:

```csharp
using System.Net;
using System.Net.Sockets;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Integration.Tests;

/// <summary>A connected pair of MessageChannels over a real localhost TCP socket.</summary>
public sealed class LoopbackHarness : IAsyncDisposable
{
    private readonly TcpListener _listener;
    private readonly TcpClient _serverClient;
    private readonly TcpClient _clientClient;

    public MessageChannel Server { get; }
    public MessageChannel Client { get; }

    private LoopbackHarness(TcpListener listener, TcpClient serverSide, TcpClient clientSide)
    {
        _listener = listener;
        _serverClient = serverSide;
        _clientClient = clientSide;
        Server = new MessageChannel(serverSide.GetStream());
        Client = new MessageChannel(clientSide.GetStream());
    }

    public static async Task<LoopbackHarness> CreateAsync()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0); // OS-assigned free port
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;

        var client = new TcpClient();
        Task connect = client.ConnectAsync(IPAddress.Loopback, port);
        TcpClient server = await listener.AcceptTcpClientAsync();
        await connect;

        return new LoopbackHarness(listener, server, client);
    }

    public ValueTask DisposeAsync()
    {
        _serverClient.Dispose();
        _clientClient.Dispose();
        _listener.Stop();
        return ValueTask.CompletedTask;
    }
}
```

- [ ] **Step 3: Build to verify it compiles**

Run: `dotnet build tests/RemoteAccess.Integration.Tests/RemoteAccess.Integration.Tests.csproj`
Expected: Build succeeded.

- [ ] **Step 4: Commit**

```bash
git add tests/RemoteAccess.Integration.Tests RemoteAccess.slnx
git commit -m "chore(integration): add integration test project and loopback harness"
```

---

### Task 2: Auth + ScreenInfo over real TCP

**Files:**
- Create: `tests/RemoteAccess.Integration.Tests/AuthOverTcpTests.cs`

Drives the real handshake across a socket: client authenticates, server sends `ScreenInfo`, client reads it.

- [ ] **Step 1: Write the test**

Create `tests/RemoteAccess.Integration.Tests/AuthOverTcpTests.cs`:

```csharp
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;

namespace RemoteAccess.Integration.Tests;

public class AuthOverTcpTests
{
    [Fact]
    public async Task Correct_Password_Then_ScreenInfo_Flows_To_Client()
    {
        await using var harness = await LoopbackHarness.CreateAsync();

        // Server side: authenticate then announce screen size.
        Task serverSide = Task.Run(async () =>
        {
            bool ok = await AuthHandshake.AuthenticateAsync(harness.Server, "424242");
            Assert.True(ok);
            await harness.Server.SendAsync(new ScreenInfoMessage(1366, 768));
        });

        bool clientOk = await AuthHandshake.AuthenticateClientAsync(harness.Client, "424242");
        Assert.True(clientOk);

        var info = Assert.IsType<ScreenInfoMessage>(await harness.Client.ReceiveAsync());
        Assert.Equal(1366, info.Width);
        Assert.Equal(768, info.Height);

        await serverSide;
    }

    [Fact]
    public async Task Wrong_Password_Is_Rejected_Over_Tcp()
    {
        await using var harness = await LoopbackHarness.CreateAsync();

        Task<bool> serverSide = AuthHandshake.AuthenticateAsync(harness.Server, "111111");
        bool clientOk = await AuthHandshake.AuthenticateClientAsync(harness.Client, "999999");

        Assert.False(clientOk);
        Assert.False(await serverSide);
    }
}
```

- [ ] **Step 2: Run the test to verify it passes**

Run: `dotnet test --filter AuthOverTcpTests`
Expected: PASS, 2 tests.

- [ ] **Step 3: Commit**

```bash
git add tests/RemoteAccess.Integration.Tests/AuthOverTcpTests.cs
git commit -m "test(integration): auth and ScreenInfo over real TCP"
```

---

### Task 3: File transfer over real TCP

**Files:**
- Create: `tests/RemoteAccess.Integration.Tests/FileTransferOverTcpTests.cs`

Sends a file with `FileSender` through the socket and reassembles it with `FileReceiver` on the other end, asserting byte-equality and checksum verification.

- [ ] **Step 1: Write the test**

Create `tests/RemoteAccess.Integration.Tests/FileTransferOverTcpTests.cs`:

```csharp
using RemoteAccess.Common.Files;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Integration.Tests;

public class FileTransferOverTcpTests
{
    [Fact]
    public async Task File_Sent_Over_Tcp_Is_Reassembled_Intact()
    {
        byte[] content = Enumerable.Range(0, 5000).Select(i => (byte)(i * 7 % 256)).ToArray();
        string src = Path.GetTempFileName();
        File.WriteAllBytes(src, content);
        string destDir = Directory.CreateTempSubdirectory().FullName;

        await using var harness = await LoopbackHarness.CreateAsync();
        try
        {
            // Sender pushes all file messages through the socket.
            Task sender = Task.Run(async () =>
            {
                foreach (var msg in new FileSender(chunkSize: 512).BuildMessages(src))
                    await harness.Client.SendAsync(msg);
            });

            // Receiver consumes until FileEnd yields a saved path.
            var receiver = new FileReceiver(destDir);
            string? savedPath = null;
            while (savedPath is null)
            {
                var msg = await harness.Server.ReceiveAsync();
                Assert.NotNull(msg);
                savedPath = receiver.Accept(msg!);
            }

            await sender;

            Assert.True(receiver.LastTransferVerified);
            Assert.Equal(content, File.ReadAllBytes(savedPath!));
        }
        finally
        {
            File.Delete(src);
            Directory.Delete(destDir, recursive: true);
        }
    }
}
```

- [ ] **Step 2: Run the test to verify it passes**

Run: `dotnet test --filter FileTransferOverTcpTests`
Expected: PASS, 1 test.

- [ ] **Step 3: Commit**

```bash
git add tests/RemoteAccess.Integration.Tests/FileTransferOverTcpTests.cs
git commit -m "test(integration): file transfer over real TCP"
```

---

### Task 4: Mixed message stream integrity over TCP

**Files:**
- Create: `tests/RemoteAccess.Integration.Tests/FramingOverTcpTests.cs`

Sends a burst of interleaved frame tiles, input, and heartbeats and asserts every message arrives intact and in order — the property the framing layer guarantees on a real stream (where reads can split mid-message).

- [ ] **Step 1: Write the test**

Create `tests/RemoteAccess.Integration.Tests/FramingOverTcpTests.cs`:

```csharp
using RemoteAccess.Common;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Integration.Tests;

public class FramingOverTcpTests
{
    [Fact]
    public async Task Many_Interleaved_Messages_Arrive_Intact_And_In_Order()
    {
        await using var harness = await LoopbackHarness.CreateAsync();

        var sent = new List<IMessage>();
        for (int i = 0; i < 100; i++)
        {
            sent.Add(new FrameTileMessage(new PixelRect(i, 0, 16, 16), new byte[] { (byte)i, 0xFF }));
            sent.Add(new MouseInputMessage(i, i * 2, MouseButtons.Left, 0));
            sent.Add(new HeartbeatMessage());
        }

        Task sender = Task.Run(async () =>
        {
            foreach (var msg in sent)
                await harness.Server.SendAsync(msg);
        });

        for (int i = 0; i < sent.Count; i++)
        {
            var received = await harness.Client.ReceiveAsync();
            Assert.NotNull(received);
            Assert.Equal(sent[i].Type, received!.Type);
        }

        await sender;
    }

    [Fact]
    public async Task FrameTile_Bytes_Survive_The_Socket()
    {
        await using var harness = await LoopbackHarness.CreateAsync();
        var original = new FrameTileMessage(new PixelRect(256, 128, 64, 64),
            Enumerable.Range(0, 4096).Select(i => (byte)(i % 256)).ToArray());

        await harness.Server.SendAsync(original);
        var received = Assert.IsType<FrameTileMessage>(await harness.Client.ReceiveAsync());

        Assert.Equal(original.Region, received.Region);
        Assert.Equal(original.JpegBytes, received.JpegBytes);
    }
}
```

- [ ] **Step 2: Run the test to verify it passes**

Run: `dotnet test --filter FramingOverTcpTests`
Expected: PASS, 2 tests.

- [ ] **Step 3: Commit**

```bash
git add tests/RemoteAccess.Integration.Tests/FramingOverTcpTests.cs
git commit -m "test(integration): message stream integrity over real TCP"
```

---

### Task 5: End-to-end manual test plan (two machines over VPN)

**Files:**
- Create: `docs/manual-tests/end-to-end-checklist.md`

The single source of truth for the real-world acceptance test, drawing together the Host and Viewer checklists.

- [ ] **Step 1: Write the checklist**

Create `docs/manual-tests/end-to-end-checklist.md`:

```markdown
# End-to-end manual test (two machines over the VPN)

Run with two Windows machines (or two VMs) both joined to the VPN. One runs the Host, the other the Viewer.

## Setup
- [ ] Both machines are on the VPN and can ping each other's VPN IP.
- [ ] TCP port 7890 is allowed through the Windows firewall on the Host machine.

## Connect
- [ ] Host shows its VPN IPv4 (with :7890) and a 6-digit session password.
- [ ] Viewer: enter the Host's VPN IP and the password -> connects; status reaches "Conectado." on both.
- [ ] Viewer: enter a wrong password -> rejected; Host stays waiting (with a fresh password after the failed attempt closes).

## Screen
- [ ] The remote screen renders in the Viewer and updates as content changes on the Host.
- [ ] Latency is acceptable for support use; no runaway memory growth over several minutes.

## Mouse & keyboard
- [ ] Cursor moves to the correct location regardless of the Viewer window size.
- [ ] Left/right/middle click, drag, and wheel scroll work.
- [ ] Typing and modifier combos (Ctrl+C, Alt+Tab, Shift) work on the Host.

## Clipboard
- [ ] Copy text on the Host -> paste on the Viewer.
- [ ] Copy text on the Viewer -> paste on the Host.
- [ ] No copy/paste echo loop.

## File transfer
- [ ] Viewer "Enviar arquivo" -> file arrives in the Host's Documents\AcessoRemoto and is byte-identical.
- [ ] A large file (e.g. 50+ MB) transfers without freezing the screen stream.

## Disconnect / recovery
- [ ] Closing the Viewer returns the Host to "Sessão encerrada." and it accepts a new connection with a new password.
- [ ] Pulling the VPN/network on either side ends the session cleanly on both (no hang, no crash).
```

- [ ] **Step 2: Commit**

```bash
git add docs/manual-tests/end-to-end-checklist.md
git commit -m "docs(integration): add end-to-end manual test checklist"
```

---

### Task 6: Full suite green + Release build

**Files:** none (verification only)

- [ ] **Step 1: Run the entire solution's tests**

Run: `dotnet test`
Expected: PASS — Common, Host, Viewer, and Integration tests all green, 0 failures.

- [ ] **Step 2: Release build of the whole solution**

Run: `dotnet build -c Release`
Expected: Build succeeded, 0 errors.

- [ ] **Step 3: Commit (allow empty)**

```bash
git add -A
git commit -m "chore(integration): finalize integration test suite" --allow-empty
```

---

## Self-Review (completed by plan author)

**Spec coverage (integration/testing requirements from the design):**
- Loopback integration test of a scripted session (connect, authenticate, send a known frame, transfer a file) → Tasks 2, 3, 4. The "send input" part is represented at the protocol level (MouseInput flows intact in Task 4); actual injection is OS-bound and manual. ✓
- Manual test plan for screen capture, `SendInput`, and a real two-machine VPN session → Task 5 (plus the per-app checklists from Plans 2 and 3). ✓

**Placeholder scan:** No TBD/TODO; every test contains complete, runnable code. ✓

**Type consistency:** Uses the exact shared APIs — `MessageChannel.SendAsync/ReceiveAsync`, `AuthHandshake.AuthenticateAsync/AuthenticateClientAsync`, `FileSender.BuildMessages`, `FileReceiver.Accept/LastTransferVerified`, message records and `PixelRect`. ✓

---

## Project status after this plan

All four plans complete: a tested protocol library (`Common`), a Host app, a Viewer app, and an integration suite. Remaining future work (explicitly out of scope for the MVP): DXGI capture, multi-monitor selection, app-level AES encryption, unattended (service) mode, and clipboard image/file formats.
