# Relay v2 — Plano 1: Common (transporte, pareamento, cripto E2E)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Adicionar ao `RemoteAccess.Common` toda a lógica OS-independente do relay v2 — transporte de frames opacos, protocolo de pareamento, handshake ECDH+SAS e canal cifrado AES-256-GCM — tudo testável por unidade sem servidor WebSocket.

**Architecture:** Uma única costura, `IFrameTransport` (envia/recebe frames binários opacos), isola tudo do WebSocket. Por cima dela: `PairingClient` (handshake de pareamento com o relay), `SessionHandshake` (commit-reveal ECDH → chaves + SAS) e `EncryptedChannel` (sela/abre mensagens do protocolo existente). O `WebSocketFrameTransport` é a única peça que toca WebSocket e é fina (coberta na integração, Plano 4). Tudo o mais é testado com um par in-memory.

**Tech Stack:** C#/.NET 8 (`net8.0`), xUnit 2.9.3, `System.Security.Cryptography` do BCL (`ECDiffieHellman`, `HKDF`, `AesGcm`), `System.Threading.Channels` (test double), `System.Net.WebSockets`.

---

## Estrutura de arquivos

Criar em `src/RemoteAccess.Common/`:
- `Net/IMessageChannel.cs` — interface comum de canal de mensagens (extraída de `MessageChannel`).
- `Relay/IFrameTransport.cs` — transporte de frames binários opacos.
- `Relay/PairingProtocol.cs` — formato de fio dos frames de controle.
- `Relay/PairingClient.cs` — lado cliente do pareamento (Register/Join/WaitPaired).
- `Relay/PairingException.cs` — erro de pareamento.
- `Relay/WebSocketFrameTransport.cs` — `IFrameTransport` sobre `System.Net.WebSockets.WebSocket`.
- `Crypto/SessionCrypto.cs` — derivação de chaves + SAS + transcript (puro, sem I/O).
- `Crypto/AeadCipher.cs` — AES-256-GCM com nonce de contador monotônico.
- `Crypto/SessionHandshake.cs` — handshake commit-reveal ECDH sobre `IFrameTransport`.
- `Crypto/EncryptedChannel.cs` — `IMessageChannel` cifrado sobre `IFrameTransport`.

Modificar:
- `Net/MessageChannel.cs` — implementar `IMessageChannel` (apenas adicionar a interface; assinaturas já batem).

Criar em `tests/RemoteAccess.Common.Tests/`:
- `Relay/InMemoryFrameTransport.cs` — par de transportes ligados (test double).
- `Relay/PairingProtocolTests.cs`
- `Relay/PairingClientTests.cs`
- `Crypto/SessionCryptoTests.cs`
- `Crypto/AeadCipherTests.cs`
- `Crypto/SessionHandshakeTests.cs`
- `Crypto/EncryptedChannelTests.cs`

---

## Task 1: `IMessageChannel` e `MessageChannel` implementa

**Files:**
- Create: `src/RemoteAccess.Common/Net/IMessageChannel.cs`
- Modify: `src/RemoteAccess.Common/Net/MessageChannel.cs`

- [ ] **Step 1: Criar a interface**

`src/RemoteAccess.Common/Net/IMessageChannel.cs`:

```csharp
namespace RemoteAccess.Common.Net;

/// <summary>Canal capaz de enviar e receber mensagens do protocolo.</summary>
public interface IMessageChannel
{
    Task SendAsync(IMessage message, CancellationToken ct = default);
    Task<IMessage?> ReceiveAsync(CancellationToken ct = default);
}
```

- [ ] **Step 2: `MessageChannel` implementa a interface**

Em `src/RemoteAccess.Common/Net/MessageChannel.cs`, mudar a declaração da classe:

```csharp
public sealed class MessageChannel : IMessageChannel
```

As assinaturas de `SendAsync`/`ReceiveAsync` já são idênticas — nenhuma outra mudança.

- [ ] **Step 3: Compilar**

Run: `dotnet build src/RemoteAccess.Common/RemoteAccess.Common.csproj`
Expected: build sucesso.

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Common/Net/IMessageChannel.cs src/RemoteAccess.Common/Net/MessageChannel.cs
git commit -m "feat(common): extrai IMessageChannel de MessageChannel"
```

---

## Task 2: `IFrameTransport` + test double in-memory

**Files:**
- Create: `src/RemoteAccess.Common/Relay/IFrameTransport.cs`
- Create: `tests/RemoteAccess.Common.Tests/Relay/InMemoryFrameTransport.cs`

- [ ] **Step 1: Criar a interface de transporte**

`src/RemoteAccess.Common/Relay/IFrameTransport.cs`:

```csharp
namespace RemoteAccess.Common.Relay;

/// <summary>
/// Transporte de frames binários opacos. Cada frame é uma unidade atômica
/// (uma mensagem WebSocket binária). <see cref="ReceiveAsync"/> devolve null
/// quando o outro lado fecha a conexão de forma limpa.
/// </summary>
public interface IFrameTransport
{
    Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct = default);
    Task<byte[]?> ReceiveAsync(CancellationToken ct = default);
}
```

- [ ] **Step 2: Criar o par in-memory (test double)**

`tests/RemoteAccess.Common.Tests/Relay/InMemoryFrameTransport.cs`:

```csharp
using System.Threading.Channels;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Tests.Relay;

/// <summary>Dois transportes ligados: o que A envia, B recebe e vice-versa.</summary>
internal sealed class InMemoryFrameTransport : IFrameTransport
{
    private readonly ChannelReader<byte[]> _inbound;
    private readonly ChannelWriter<byte[]> _outbound;

    private InMemoryFrameTransport(ChannelReader<byte[]> inbound, ChannelWriter<byte[]> outbound)
    {
        _inbound = inbound;
        _outbound = outbound;
    }

    public static (InMemoryFrameTransport A, InMemoryFrameTransport B) CreatePair()
    {
        var a2b = Channel.CreateUnbounded<byte[]>();
        var b2a = Channel.CreateUnbounded<byte[]>();
        var a = new InMemoryFrameTransport(b2a.Reader, a2b.Writer);
        var b = new InMemoryFrameTransport(a2b.Reader, b2a.Writer);
        return (a, b);
    }

    public Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct = default)
    {
        // Copia defensiva: o chamador pode reusar o buffer.
        _outbound.TryWrite(frame.ToArray());
        return Task.CompletedTask;
    }

    public async Task<byte[]?> ReceiveAsync(CancellationToken ct = default)
    {
        try
        {
            return await _inbound.ReadAsync(ct);
        }
        catch (ChannelClosedException)
        {
            return null;
        }
    }

    public void Close() => _outbound.TryComplete();
}
```

- [ ] **Step 3: Teste de fumaça do par**

`tests/RemoteAccess.Common.Tests/Relay/InMemoryFrameTransportTests.cs`:

```csharp
using RemoteAccess.Common.Tests.Relay;

namespace RemoteAccess.Common.Tests.Relay;

public class InMemoryFrameTransportTests
{
    [Fact]
    public async Task Frame_Sent_On_A_Arrives_On_B()
    {
        var (a, b) = InMemoryFrameTransport.CreatePair();
        await a.SendAsync(new byte[] { 1, 2, 3 });
        var received = await b.ReceiveAsync(CancellationToken.None);
        Assert.Equal(new byte[] { 1, 2, 3 }, received);
    }

    [Fact]
    public async Task Close_Makes_Receive_Return_Null()
    {
        var (a, b) = InMemoryFrameTransport.CreatePair();
        a.Close();
        var received = await b.ReceiveAsync(CancellationToken.None);
        Assert.Null(received);
    }
}
```

- [ ] **Step 4: Rodar os testes**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter InMemoryFrameTransport`
Expected: 2 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Relay/IFrameTransport.cs tests/RemoteAccess.Common.Tests/Relay/
git commit -m "feat(common): IFrameTransport + par in-memory para testes"
```

---

## Task 3: `PairingProtocol` (formato de fio dos frames de controle)

**Files:**
- Create: `src/RemoteAccess.Common/Relay/PairingProtocol.cs`
- Test: `tests/RemoteAccess.Common.Tests/Relay/PairingProtocolTests.cs`

Formato do frame: `[1 byte op][payload UTF-8]`. O payload é o texto (código ou
motivo) quando aplicável; vazio caso contrário.

- [ ] **Step 1: Teste primeiro (round-trip de cada op)**

`tests/RemoteAccess.Common.Tests/Relay/PairingProtocolTests.cs`:

```csharp
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Tests.Relay;

public class PairingProtocolTests
{
    [Fact]
    public void Register_RoundTrips()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodeRegister());
        Assert.Equal(PairingOp.Register, op);
        Assert.Equal("", text);
    }

    [Fact]
    public void Registered_CarriesCode()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodeRegistered("482915"));
        Assert.Equal(PairingOp.Registered, op);
        Assert.Equal("482915", text);
    }

    [Fact]
    public void Join_CarriesCode()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodeJoin("482915"));
        Assert.Equal(PairingOp.Join, op);
        Assert.Equal("482915", text);
    }

    [Fact]
    public void Paired_RoundTrips()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodePaired());
        Assert.Equal(PairingOp.Paired, op);
        Assert.Equal("", text);
    }

    [Fact]
    public void Error_CarriesReason()
    {
        var (op, text) = PairingProtocol.Decode(PairingProtocol.EncodeError("NoSuchSession"));
        Assert.Equal(PairingOp.Error, op);
        Assert.Equal("NoSuchSession", text);
    }

    [Fact]
    public void Decode_Empty_Throws()
    {
        Assert.Throws<FormatException>(() => PairingProtocol.Decode(Array.Empty<byte>()));
    }
}
```

- [ ] **Step 2: Rodar para ver falhar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter PairingProtocol`
Expected: FAIL — `PairingProtocol`/`PairingOp` não existem.

- [ ] **Step 3: Implementar**

`src/RemoteAccess.Common/Relay/PairingProtocol.cs`:

```csharp
using System.Text;

namespace RemoteAccess.Common.Relay;

public enum PairingOp : byte
{
    Register = 1,
    Registered = 2,
    Join = 3,
    Paired = 4,
    Error = 5,
}

/// <summary>Frames de controle do pareamento: [1 byte op][texto UTF-8].</summary>
public static class PairingProtocol
{
    public static byte[] EncodeRegister() => Encode(PairingOp.Register, "");
    public static byte[] EncodeRegistered(string code) => Encode(PairingOp.Registered, code);
    public static byte[] EncodeJoin(string code) => Encode(PairingOp.Join, code);
    public static byte[] EncodePaired() => Encode(PairingOp.Paired, "");
    public static byte[] EncodeError(string reason) => Encode(PairingOp.Error, reason);

    public static (PairingOp Op, string Text) Decode(byte[] frame)
    {
        if (frame.Length < 1)
            throw new FormatException("Frame de pareamento vazio.");
        var op = (PairingOp)frame[0];
        var text = frame.Length > 1 ? Encoding.UTF8.GetString(frame, 1, frame.Length - 1) : "";
        return (op, text);
    }

    private static byte[] Encode(PairingOp op, string text)
    {
        var textBytes = Encoding.UTF8.GetBytes(text);
        var frame = new byte[1 + textBytes.Length];
        frame[0] = (byte)op;
        Array.Copy(textBytes, 0, frame, 1, textBytes.Length);
        return frame;
    }
}
```

- [ ] **Step 4: Rodar para passar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter PairingProtocol`
Expected: 6 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Relay/PairingProtocol.cs tests/RemoteAccess.Common.Tests/Relay/PairingProtocolTests.cs
git commit -m "feat(common): PairingProtocol (frames de controle do relay)"
```

---

## Task 4: `PairingClient` + `PairingException`

**Files:**
- Create: `src/RemoteAccess.Common/Relay/PairingException.cs`
- Create: `src/RemoteAccess.Common/Relay/PairingClient.cs`
- Test: `tests/RemoteAccess.Common.Tests/Relay/PairingClientTests.cs`

- [ ] **Step 1: Teste primeiro**

`tests/RemoteAccess.Common.Tests/Relay/PairingClientTests.cs`:

```csharp
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Tests.Relay;

public class PairingClientTests
{
    [Fact]
    public async Task Register_Returns_Code_From_Relay()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        // Relay simulado: responde Register com Registered("777000").
        var relayTask = Task.Run(async () =>
        {
            var (op, _) = PairingProtocol.Decode((await relay.ReceiveAsync())!);
            Assert.Equal(PairingOp.Register, op);
            await relay.SendAsync(PairingProtocol.EncodeRegistered("777000"));
        });

        var code = await PairingClient.RegisterAsync(client, CancellationToken.None);

        Assert.Equal("777000", code);
        await relayTask;
    }

    [Fact]
    public async Task WaitPaired_Completes_On_Paired()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        await relay.SendAsync(PairingProtocol.EncodePaired());
        await PairingClient.WaitPairedAsync(client, CancellationToken.None); // não lança
    }

    [Fact]
    public async Task Join_Throws_On_Error()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        var relayTask = Task.Run(async () =>
        {
            await relay.ReceiveAsync(); // consome o Join
            await relay.SendAsync(PairingProtocol.EncodeError("NoSuchSession"));
        });

        var ex = await Assert.ThrowsAsync<PairingException>(
            () => PairingClient.JoinAsync(client, "000000", CancellationToken.None));
        Assert.Contains("NoSuchSession", ex.Message);
        await relayTask;
    }

    [Fact]
    public async Task Join_Completes_On_Paired()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        var relayTask = Task.Run(async () =>
        {
            var (op, text) = PairingProtocol.Decode((await relay.ReceiveAsync())!);
            Assert.Equal(PairingOp.Join, op);
            Assert.Equal("123456", text);
            await relay.SendAsync(PairingProtocol.EncodePaired());
        });

        await PairingClient.JoinAsync(client, "123456", CancellationToken.None); // não lança
        await relayTask;
    }

    [Fact]
    public async Task Receive_Null_During_Pairing_Throws()
    {
        var (client, relay) = InMemoryFrameTransport.CreatePair();
        relay.Close();
        await Assert.ThrowsAsync<PairingException>(
            () => PairingClient.RegisterAsync(client, CancellationToken.None));
    }
}
```

- [ ] **Step 2: Rodar para ver falhar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter PairingClient`
Expected: FAIL — tipos não existem.

- [ ] **Step 3: Implementar a exceção**

`src/RemoteAccess.Common/Relay/PairingException.cs`:

```csharp
namespace RemoteAccess.Common.Relay;

public sealed class PairingException : Exception
{
    public PairingException(string message) : base(message) { }
}
```

- [ ] **Step 4: Implementar o cliente**

`src/RemoteAccess.Common/Relay/PairingClient.cs`:

```csharp
namespace RemoteAccess.Common.Relay;

/// <summary>Lado cliente do pareamento (Host registra, Viewer entra).</summary>
public static class PairingClient
{
    /// <summary>Host: envia Register, aguarda Registered, devolve o código.</summary>
    public static async Task<string> RegisterAsync(IFrameTransport transport, CancellationToken ct)
    {
        await transport.SendAsync(PairingProtocol.EncodeRegister(), ct);
        var (op, text) = await ReceiveControlAsync(transport, ct);
        return op switch
        {
            PairingOp.Registered => text,
            PairingOp.Error => throw new PairingException($"Relay recusou Register: {text}"),
            _ => throw new PairingException($"Resposta inesperada ao Register: {op}"),
        };
    }

    /// <summary>Host: bloqueia até o Viewer entrar (Paired).</summary>
    public static async Task WaitPairedAsync(IFrameTransport transport, CancellationToken ct)
    {
        var (op, text) = await ReceiveControlAsync(transport, ct);
        if (op == PairingOp.Paired) return;
        if (op == PairingOp.Error) throw new PairingException($"Pareamento falhou: {text}");
        throw new PairingException($"Resposta inesperada aguardando Paired: {op}");
    }

    /// <summary>Viewer: envia Join(code), aguarda Paired.</summary>
    public static async Task JoinAsync(IFrameTransport transport, string code, CancellationToken ct)
    {
        await transport.SendAsync(PairingProtocol.EncodeJoin(code), ct);
        var (op, text) = await ReceiveControlAsync(transport, ct);
        if (op == PairingOp.Paired) return;
        if (op == PairingOp.Error) throw new PairingException($"Não foi possível entrar: {text}");
        throw new PairingException($"Resposta inesperada ao Join: {op}");
    }

    private static async Task<(PairingOp, string)> ReceiveControlAsync(
        IFrameTransport transport, CancellationToken ct)
    {
        var frame = await transport.ReceiveAsync(ct);
        if (frame is null)
            throw new PairingException("Conexão fechada durante o pareamento.");
        return PairingProtocol.Decode(frame);
    }
}
```

- [ ] **Step 5: Rodar para passar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter PairingClient`
Expected: 5 passam.

- [ ] **Step 6: Commit**

```bash
git add src/RemoteAccess.Common/Relay/PairingClient.cs src/RemoteAccess.Common/Relay/PairingException.cs tests/RemoteAccess.Common.Tests/Relay/PairingClientTests.cs
git commit -m "feat(common): PairingClient (Register/Join/WaitPaired)"
```

---

## Task 5: `AeadCipher` (AES-256-GCM com nonce de contador)

**Files:**
- Create: `src/RemoteAccess.Common/Crypto/AeadCipher.cs`
- Test: `tests/RemoteAccess.Common.Tests/Crypto/AeadCipherTests.cs`

Formato do frame selado: `[12 bytes nonce][ciphertext][16 bytes tag]`. O nonce é
`0x00000000` (4 bytes) + contador big-endian de 8 bytes. O contador de envio
incrementa a cada `Seal`; o de recepção exige nonce **estritamente crescente**
(rejeita replay e reordenação).

- [ ] **Step 1: Teste primeiro**

`tests/RemoteAccess.Common.Tests/Crypto/AeadCipherTests.cs`:

```csharp
using System.Security.Cryptography;
using RemoteAccess.Common.Crypto;

namespace RemoteAccess.Common.Tests.Crypto;

public class AeadCipherTests
{
    private static byte[] Key() => RandomNumberGenerator.GetBytes(32);

    [Fact]
    public void Seal_Then_Open_RoundTrips()
    {
        var key = Key();
        var sender = new AeadCipher(key);
        var receiver = new AeadCipher(key);
        var plaintext = new byte[] { 10, 20, 30, 40 };

        var sealed1 = sender.Seal(plaintext);
        var opened = receiver.Open(sealed1);

        Assert.Equal(plaintext, opened);
    }

    [Fact]
    public void Open_Rejects_Replayed_Frame()
    {
        var key = Key();
        var sender = new AeadCipher(key);
        var receiver = new AeadCipher(key);

        var sealed1 = sender.Seal(new byte[] { 1 });
        receiver.Open(sealed1);

        Assert.Throws<CryptographicException>(() => receiver.Open(sealed1));
    }

    [Fact]
    public void Open_Rejects_Tampered_Ciphertext()
    {
        var key = Key();
        var sender = new AeadCipher(key);
        var receiver = new AeadCipher(key);

        var sealed1 = sender.Seal(new byte[] { 1, 2, 3 });
        sealed1[^1] ^= 0xFF; // corrompe o tag

        Assert.Throws<CryptographicException>(() => receiver.Open(sealed1));
    }

    [Fact]
    public void Open_Rejects_Wrong_Key()
    {
        var sender = new AeadCipher(Key());
        var receiver = new AeadCipher(Key());
        var sealed1 = sender.Seal(new byte[] { 9 });
        Assert.Throws<CryptographicException>(() => receiver.Open(sealed1));
    }

    [Fact]
    public void Multiple_Frames_RoundTrip_In_Order()
    {
        var key = Key();
        var sender = new AeadCipher(key);
        var receiver = new AeadCipher(key);

        for (int i = 0; i < 5; i++)
        {
            var msg = new byte[] { (byte)i };
            Assert.Equal(msg, receiver.Open(sender.Seal(msg)));
        }
    }
}
```

- [ ] **Step 2: Rodar para ver falhar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter AeadCipher`
Expected: FAIL — `AeadCipher` não existe.

- [ ] **Step 3: Implementar**

`src/RemoteAccess.Common/Crypto/AeadCipher.cs`:

```csharp
using System.Buffers.Binary;
using System.Security.Cryptography;

namespace RemoteAccess.Common.Crypto;

/// <summary>
/// AES-256-GCM com nonce de contador monotônico. Frame selado:
/// [12 bytes nonce][ciphertext][16 bytes tag]. O lado receptor exige nonce
/// estritamente crescente (rejeita replay/reordenação).
/// </summary>
public sealed class AeadCipher
{
    private const int NonceSize = 12;
    private const int TagSize = 16;

    private readonly AesGcm _gcm;
    private ulong _sendCounter;
    private ulong _lastRecvCounter; // 0 = nenhum frame aceito ainda
    private bool _anyReceived;

    public AeadCipher(byte[] key)
    {
        if (key.Length != 32)
            throw new ArgumentException("A chave deve ter 32 bytes (AES-256).", nameof(key));
        _gcm = new AesGcm(key, TagSize);
    }

    public byte[] Seal(ReadOnlySpan<byte> plaintext)
    {
        ulong counter = _sendCounter++;
        var frame = new byte[NonceSize + plaintext.Length + TagSize];
        var nonce = frame.AsSpan(0, NonceSize);
        WriteNonce(nonce, counter);

        var ciphertext = frame.AsSpan(NonceSize, plaintext.Length);
        var tag = frame.AsSpan(NonceSize + plaintext.Length, TagSize);
        _gcm.Encrypt(nonce, plaintext, ciphertext, tag);
        return frame;
    }

    public byte[] Open(ReadOnlySpan<byte> sealedFrame)
    {
        if (sealedFrame.Length < NonceSize + TagSize)
            throw new CryptographicException("Frame selado muito curto.");

        var nonce = sealedFrame.Slice(0, NonceSize);
        ulong counter = ReadNonce(nonce);
        if (_anyReceived && counter <= _lastRecvCounter)
            throw new CryptographicException("Nonce repetido ou fora de ordem (replay).");

        int ctLen = sealedFrame.Length - NonceSize - TagSize;
        var ciphertext = sealedFrame.Slice(NonceSize, ctLen);
        var tag = sealedFrame.Slice(NonceSize + ctLen, TagSize);

        var plaintext = new byte[ctLen];
        _gcm.Decrypt(nonce, ciphertext, tag, plaintext); // lança CryptographicException se inválido

        _lastRecvCounter = counter;
        _anyReceived = true;
        return plaintext;
    }

    private static void WriteNonce(Span<byte> nonce, ulong counter)
    {
        nonce[..4].Clear();
        BinaryPrimitives.WriteUInt64BigEndian(nonce.Slice(4, 8), counter);
    }

    private static ulong ReadNonce(ReadOnlySpan<byte> nonce) =>
        BinaryPrimitives.ReadUInt64BigEndian(nonce.Slice(4, 8));
}
```

- [ ] **Step 4: Rodar para passar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter AeadCipher`
Expected: 5 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Crypto/AeadCipher.cs tests/RemoteAccess.Common.Tests/Crypto/AeadCipherTests.cs
git commit -m "feat(common): AeadCipher AES-256-GCM com nonce de contador"
```

---

## Task 6: `SessionCrypto` (transcript, derivação de chaves, SAS)

**Files:**
- Create: `src/RemoteAccess.Common/Crypto/SessionCrypto.cs`
- Test: `tests/RemoteAccess.Common.Tests/Crypto/SessionCryptoTests.cs`

Funções puras (sem I/O), todas determinísticas:
- `BuildTranscript(spkiA, spkiB)` — concatena as duas chaves públicas em **ordem
  canônica** (ordenação lexicográfica dos bytes) precedidas pelo seu tamanho, para
  que os dois lados cheguem ao mesmo transcript independentemente de quem é A/B.
- `DeriveKeys(sharedSecret, transcript, code, isHost)` — HKDF-SHA256 deriva duas
  chaves de 32 bytes. `isHost` decide qual é `SendKey`/`RecvKey` (host envia com a
  chave "h2v", viewer envia com "v2h").
- `ComputeSas(transcript, code)` — HKDF deriva 4 bytes → número de 6 dígitos.

- [ ] **Step 1: Teste primeiro**

`tests/RemoteAccess.Common.Tests/Crypto/SessionCryptoTests.cs`:

```csharp
using System.Security.Cryptography;
using RemoteAccess.Common.Crypto;

namespace RemoteAccess.Common.Tests.Crypto;

public class SessionCryptoTests
{
    [Fact]
    public void Transcript_Is_Order_Independent()
    {
        var a = new byte[] { 1, 2, 3 };
        var b = new byte[] { 9, 8 };
        Assert.Equal(SessionCrypto.BuildTranscript(a, b), SessionCrypto.BuildTranscript(b, a));
    }

    [Fact]
    public void Transcript_Differs_For_Different_Keys()
    {
        var t1 = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });
        var t2 = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 3 });
        Assert.NotEqual(t1, t2);
    }

    [Fact]
    public void DeriveKeys_Host_And_Viewer_Mirror()
    {
        var shared = RandomNumberGenerator.GetBytes(32);
        var transcript = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });

        var (hostSend, hostRecv) = SessionCrypto.DeriveKeys(shared, transcript, "123456", isHost: true);
        var (viewSend, viewRecv) = SessionCrypto.DeriveKeys(shared, transcript, "123456", isHost: false);

        // O que o host envia, o viewer recebe (mesma chave) e vice-versa.
        Assert.Equal(hostSend, viewRecv);
        Assert.Equal(hostRecv, viewSend);
        // Direções são distintas.
        Assert.NotEqual(hostSend, hostRecv);
    }

    [Fact]
    public void DeriveKeys_Differs_With_Different_Code()
    {
        var shared = RandomNumberGenerator.GetBytes(32);
        var transcript = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });
        var (a, _) = SessionCrypto.DeriveKeys(shared, transcript, "111111", isHost: true);
        var (b, _) = SessionCrypto.DeriveKeys(shared, transcript, "222222", isHost: true);
        Assert.NotEqual(a, b);
    }

    [Fact]
    public void Sas_Is_Six_Digits_And_Deterministic()
    {
        var transcript = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });
        var sas1 = SessionCrypto.ComputeSas(transcript, "123456");
        var sas2 = SessionCrypto.ComputeSas(transcript, "123456");
        Assert.Equal(sas1, sas2);
        Assert.Equal(6, sas1.Length);
        Assert.All(sas1, c => Assert.True(char.IsDigit(c)));
    }

    [Fact]
    public void Sas_Differs_For_Different_Transcript()
    {
        var t1 = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 2 });
        var t2 = SessionCrypto.BuildTranscript(new byte[] { 1 }, new byte[] { 9 });
        Assert.NotEqual(SessionCrypto.ComputeSas(t1, "123456"), SessionCrypto.ComputeSas(t2, "123456"));
    }
}
```

- [ ] **Step 2: Rodar para ver falhar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter SessionCrypto`
Expected: FAIL — `SessionCrypto` não existe.

- [ ] **Step 3: Implementar**

`src/RemoteAccess.Common/Crypto/SessionCrypto.cs`:

```csharp
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace RemoteAccess.Common.Crypto;

/// <summary>Funções puras de derivação para a sessão E2E (ECDH+HKDF+SAS).</summary>
public static class SessionCrypto
{
    private const int KeySize = 32;

    /// <summary>Transcript canônico (ordem-independente) das duas chaves públicas.</summary>
    public static byte[] BuildTranscript(byte[] spkiA, byte[] spkiB)
    {
        // Ordena lexicograficamente para que ambos os lados produzam o mesmo valor.
        var (first, second) = Compare(spkiA, spkiB) <= 0 ? (spkiA, spkiB) : (spkiB, spkiA);
        var buffer = new byte[4 + first.Length + 4 + second.Length];
        var span = buffer.AsSpan();
        BinaryPrimitives.WriteInt32BigEndian(span, first.Length);
        first.CopyTo(span.Slice(4));
        BinaryPrimitives.WriteInt32BigEndian(span.Slice(4 + first.Length), second.Length);
        second.CopyTo(span.Slice(8 + first.Length));
        return buffer;
    }

    /// <summary>Deriva (SendKey, RecvKey) a partir do segredo ECDH bruto.</summary>
    public static (byte[] SendKey, byte[] RecvKey) DeriveKeys(
        byte[] sharedSecret, byte[] transcript, string code, bool isHost)
    {
        // salt = transcript (liga as chaves às chaves públicas trocadas).
        byte[] hostToViewer = Derive(sharedSecret, salt: transcript, label: "h2v", code, KeySize);
        byte[] viewerToHost = Derive(sharedSecret, salt: transcript, label: "v2h", code, KeySize);
        return isHost ? (hostToViewer, viewerToHost) : (viewerToHost, hostToViewer);
    }

    /// <summary>SAS de 6 dígitos ligado ao transcript + código.</summary>
    public static string ComputeSas(byte[] transcript, string code)
    {
        byte[] material = Derive(transcript, salt: Array.Empty<byte>(), label: "sas", code, outputLength: 4);
        uint value = BinaryPrimitives.ReadUInt32BigEndian(material);
        return (value % 1_000_000u).ToString("D6");
    }

    // Único helper HKDF. info = label || 0x00 || code.
    private static byte[] Derive(byte[] ikm, byte[] salt, string label, string code, int outputLength)
    {
        var labelBytes = Encoding.ASCII.GetBytes(label);
        var codeBytes = Encoding.ASCII.GetBytes(code);
        var info = new byte[labelBytes.Length + 1 + codeBytes.Length];
        labelBytes.CopyTo(info, 0);
        info[labelBytes.Length] = 0x00;
        codeBytes.CopyTo(info, labelBytes.Length + 1);

        return HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, outputLength, salt, info);
    }

    private static int Compare(byte[] a, byte[] b)
    {
        int len = Math.Min(a.Length, b.Length);
        for (int i = 0; i < len; i++)
        {
            int d = a[i].CompareTo(b[i]);
            if (d != 0) return d;
        }
        return a.Length.CompareTo(b.Length);
    }
}
```

> Nota de implementação: há duas sobrecargas privadas `Hkdf` — uma recebe `salt`
> explícito (usada pelo SAS, com salt vazio) e outra recebe o `transcript` como
> salt (usada pelas chaves). Mantê-las distintas evita ambiguidade; se o
> compilador reclamar de sobrecarga ambígua, renomear a do SAS para `HkdfSas`.

- [ ] **Step 4: Rodar para passar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter SessionCrypto`
Expected: 6 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Crypto/SessionCrypto.cs tests/RemoteAccess.Common.Tests/Crypto/SessionCryptoTests.cs
git commit -m "feat(common): SessionCrypto (transcript, HKDF de chaves, SAS)"
```

---

## Task 7: `SessionHandshake` (commit-reveal ECDH sobre o transporte)

**Files:**
- Create: `src/RemoteAccess.Common/Crypto/SessionHandshake.cs`
- Test: `tests/RemoteAccess.Common.Tests/Crypto/SessionHandshakeTests.cs`

Protocolo (resistente a MITM com SAS curto via commit-reveal):
1. Cada lado gera par ECDH P-256 efêmero + nonce aleatório de 16 bytes.
2. Cada lado envia `commit = SHA256(spki || nonce)`.
3. Após receber o commit do par, cada lado envia `reveal = [2 bytes len spki][spki][16 bytes nonce]`.
4. Cada lado verifica `SHA256(peerSpki || peerNonce) == peerCommit` (senão aborta).
5. Deriva segredo ECDH bruto, depois `SessionCrypto.DeriveKeys` + `ComputeSas`.

Os frames trafegam pelo `IFrameTransport` (que no Plano 3 será o WebSocket
passando pelo relay; o relay só repassa).

- [ ] **Step 1: Teste primeiro**

`tests/RemoteAccess.Common.Tests/Crypto/SessionHandshakeTests.cs`:

```csharp
using RemoteAccess.Common.Crypto;
using RemoteAccess.Common.Tests.Relay;

namespace RemoteAccess.Common.Tests.Crypto;

public class SessionHandshakeTests
{
    [Fact]
    public async Task Both_Sides_Derive_Mirrored_Keys_And_Same_Sas()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();

        var hostTask = SessionHandshake.PerformAsync(hostT, isHost: true, "424242", CancellationToken.None);
        var viewerTask = SessionHandshake.PerformAsync(viewerT, isHost: false, "424242", CancellationToken.None);

        var host = await hostTask;
        var viewer = await viewerTask;

        Assert.Equal(host.Sas, viewer.Sas);
        Assert.Equal(host.SendKey, viewer.RecvKey);
        Assert.Equal(host.RecvKey, viewer.SendKey);
    }

    [Fact]
    public async Task Derived_Keys_Encrypt_End_To_End()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();
        var host = await SessionHandshake.PerformAsync(hostT, true, "424242", CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));
        var viewer = await SessionHandshake.PerformAsync(viewerT, false, "424242", CancellationToken.None)
            .WaitAsync(TimeSpan.FromSeconds(5));

        var hostSender = new AeadCipher(host.SendKey);
        var viewerReceiver = new AeadCipher(viewer.RecvKey);
        var msg = new byte[] { 42, 43, 44 };
        Assert.Equal(msg, viewerReceiver.Open(hostSender.Seal(msg)));
    }
}
```

> Nota: as duas chamadas `PerformAsync` precisam rodar concorrentemente (cada uma
> aguarda frames da outra). No primeiro teste elas são iniciadas antes de `await`;
> mantenha esse padrão.

- [ ] **Step 2: Rodar para ver falhar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter SessionHandshake`
Expected: FAIL — `SessionHandshake` não existe.

- [ ] **Step 3: Implementar**

`src/RemoteAccess.Common/Crypto/SessionHandshake.cs`:

```csharp
using System.Buffers.Binary;
using System.Security.Cryptography;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Crypto;

public sealed record HandshakeResult(byte[] SendKey, byte[] RecvKey, string Sas);

/// <summary>
/// Handshake commit-reveal sobre ECDH P-256. O commit impede que um relay
/// malicioso "ajuste" chaves para forjar um SAS coincidente (anti-MITM).
/// </summary>
public static class SessionHandshake
{
    private const int NonceLen = 16;

    public static async Task<HandshakeResult> PerformAsync(
        IFrameTransport transport, bool isHost, string code, CancellationToken ct)
    {
        using var ecdh = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        byte[] mySpki = ecdh.PublicKey.ExportSubjectPublicKeyInfo();
        byte[] myNonce = RandomNumberGenerator.GetBytes(NonceLen);
        byte[] myCommit = SHA256.HashData(Concat(mySpki, myNonce));

        // 1) Troca de commits.
        await transport.SendAsync(myCommit, ct);
        byte[] peerCommit = await ReceiveAsync(transport, ct);

        // 2) Troca de reveals.
        await transport.SendAsync(EncodeReveal(mySpki, myNonce), ct);
        byte[] peerReveal = await ReceiveAsync(transport, ct);
        var (peerSpki, peerNonce) = DecodeReveal(peerReveal);

        // 3) Verifica o commit do par.
        byte[] expected = SHA256.HashData(Concat(peerSpki, peerNonce));
        if (!CryptographicOperations.FixedTimeEquals(expected, peerCommit))
            throw new CryptographicException("Commit do par não confere (possível MITM).");

        // 4) Deriva segredo ECDH bruto.
        using var peerKey = ECDiffieHellman.Create();
        peerKey.ImportSubjectPublicKeyInfo(peerSpki, out _);
        byte[] shared = ecdh.DeriveRawSecretAgreement(peerKey.PublicKey);

        // 5) Deriva chaves direcionais + SAS.
        byte[] transcript = SessionCrypto.BuildTranscript(mySpki, peerSpki);
        var (sendKey, recvKey) = SessionCrypto.DeriveKeys(shared, transcript, code, isHost);
        string sas = SessionCrypto.ComputeSas(transcript, code);
        return new HandshakeResult(sendKey, recvKey, sas);
    }

    private static async Task<byte[]> ReceiveAsync(IFrameTransport transport, CancellationToken ct)
    {
        var frame = await transport.ReceiveAsync(ct);
        if (frame is null)
            throw new CryptographicException("Conexão fechada durante o handshake.");
        return frame;
    }

    private static byte[] EncodeReveal(byte[] spki, byte[] nonce)
    {
        var buffer = new byte[2 + spki.Length + NonceLen];
        BinaryPrimitives.WriteUInt16BigEndian(buffer, (ushort)spki.Length);
        spki.CopyTo(buffer, 2);
        nonce.CopyTo(buffer, 2 + spki.Length);
        return buffer;
    }

    private static (byte[] Spki, byte[] Nonce) DecodeReveal(byte[] frame)
    {
        if (frame.Length < 2 + NonceLen)
            throw new CryptographicException("Reveal muito curto.");
        int spkiLen = BinaryPrimitives.ReadUInt16BigEndian(frame);
        if (frame.Length != 2 + spkiLen + NonceLen)
            throw new CryptographicException("Reveal malformado.");
        var spki = frame[2..(2 + spkiLen)];
        var nonce = frame[(2 + spkiLen)..];
        return (spki, nonce);
    }

    private static byte[] Concat(byte[] a, byte[] b)
    {
        var result = new byte[a.Length + b.Length];
        a.CopyTo(result, 0);
        b.CopyTo(result, a.Length);
        return result;
    }
}
```

- [ ] **Step 4: Rodar para passar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter SessionHandshake`
Expected: 2 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Crypto/SessionHandshake.cs tests/RemoteAccess.Common.Tests/Crypto/SessionHandshakeTests.cs
git commit -m "feat(common): SessionHandshake commit-reveal ECDH + SAS"
```

---

## Task 8: `EncryptedChannel` (IMessageChannel cifrado sobre IFrameTransport)

**Files:**
- Create: `src/RemoteAccess.Common/Crypto/EncryptedChannel.cs`
- Test: `tests/RemoteAccess.Common.Tests/Crypto/EncryptedChannelTests.cs`

Plaintext de cada mensagem = `[1 byte MessageType][payload do Serialize()]`.
`Send`: serializa → `[type|payload]` → `AeadCipher.Seal` → `transport.SendAsync`.
`Receive`: `transport.ReceiveAsync` → `AeadCipher.Open` → `MessageCodec.Decode`.

- [ ] **Step 1: Teste primeiro**

`tests/RemoteAccess.Common.Tests/Crypto/EncryptedChannelTests.cs`:

```csharp
using System.Security.Cryptography;
using RemoteAccess.Common;
using RemoteAccess.Common.Crypto;
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Tests.Relay;

namespace RemoteAccess.Common.Tests.Crypto;

public class EncryptedChannelTests
{
    private static (EncryptedChannel Host, EncryptedChannel Viewer) Pair()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();
        var k1 = RandomNumberGenerator.GetBytes(32); // host envia / viewer recebe
        var k2 = RandomNumberGenerator.GetBytes(32); // viewer envia / host recebe
        var host = new EncryptedChannel(hostT, sendKey: k1, recvKey: k2);
        var viewer = new EncryptedChannel(viewerT, sendKey: k2, recvKey: k1);
        return (host, viewer);
    }

    [Fact]
    public async Task Message_RoundTrips_Encrypted()
    {
        var (host, viewer) = Pair();
        await host.SendAsync(new ScreenInfoMessage(1920, 1080));
        var msg = await viewer.ReceiveAsync();
        var screen = Assert.IsType<ScreenInfoMessage>(msg);
        Assert.Equal(1920, screen.Width);
        Assert.Equal(1080, screen.Height);
    }

    [Fact]
    public async Task Different_Message_Types_RoundTrip()
    {
        var (host, viewer) = Pair();
        await host.SendAsync(new MouseInputMessage(100, 200, MouseButtons.Left, 0));
        var mouse = Assert.IsType<MouseInputMessage>(await viewer.ReceiveAsync());
        Assert.Equal(100, mouse.X);
        Assert.Equal(MouseButtons.Left, mouse.Buttons);
    }

    [Fact]
    public async Task Wire_Bytes_Are_Not_Plaintext()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();
        var key = RandomNumberGenerator.GetBytes(32);
        var host = new EncryptedChannel(hostT, key, RandomNumberGenerator.GetBytes(32));
        await host.SendAsync(new ClipboardUpdateMessage("segredo-no-clipboard"));

        var wire = await viewerT.ReceiveAsync(); // bytes crus que o relay veria
        Assert.NotNull(wire);
        var asText = System.Text.Encoding.UTF8.GetString(wire!);
        Assert.DoesNotContain("segredo-no-clipboard", asText);
    }

    [Fact]
    public async Task Receive_Returns_Null_When_Transport_Closes()
    {
        var (hostT, viewerT) = InMemoryFrameTransport.CreatePair();
        var k = RandomNumberGenerator.GetBytes(32);
        var viewer = new EncryptedChannel(viewerT, k, k);
        hostT.Close();
        Assert.Null(await viewer.ReceiveAsync());
    }
}
```

- [ ] **Step 2: Rodar para ver falhar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter EncryptedChannel`
Expected: FAIL — `EncryptedChannel` não existe.

- [ ] **Step 3: Implementar**

`src/RemoteAccess.Common/Crypto/EncryptedChannel.cs`:

```csharp
using RemoteAccess.Common.Net;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Crypto;

/// <summary>
/// Canal de mensagens cifrado (AES-256-GCM) sobre um <see cref="IFrameTransport"/>.
/// Plaintext por mensagem = [1 byte MessageType][payload]. O transporte (e portanto
/// o relay) só vê bytes selados.
/// </summary>
public sealed class EncryptedChannel : IMessageChannel
{
    private readonly IFrameTransport _transport;
    private readonly AeadCipher _sender;
    private readonly AeadCipher _receiver;

    public EncryptedChannel(IFrameTransport transport, byte[] sendKey, byte[] recvKey)
    {
        _transport = transport;
        _sender = new AeadCipher(sendKey);
        _receiver = new AeadCipher(recvKey);
    }

    public Task SendAsync(IMessage message, CancellationToken ct = default)
    {
        byte[] payload = message.Serialize();
        var plain = new byte[1 + payload.Length];
        plain[0] = (byte)message.Type;
        payload.CopyTo(plain, 1);
        byte[] sealedFrame = _sender.Seal(plain);
        return _transport.SendAsync(sealedFrame, ct);
    }

    public async Task<IMessage?> ReceiveAsync(CancellationToken ct = default)
    {
        byte[]? sealedFrame = await _transport.ReceiveAsync(ct);
        if (sealedFrame is null) return null;
        byte[] plain = _receiver.Open(sealedFrame);
        var type = (MessageType)plain[0];
        var payload = plain[1..];
        return MessageCodec.Decode(type, payload);
    }
}
```

- [ ] **Step 4: Rodar para passar**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter EncryptedChannel`
Expected: 4 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Crypto/EncryptedChannel.cs tests/RemoteAccess.Common.Tests/Crypto/EncryptedChannelTests.cs
git commit -m "feat(common): EncryptedChannel cifrado sobre IFrameTransport"
```

---

## Task 9: `WebSocketFrameTransport` (adaptador fino)

**Files:**
- Create: `src/RemoteAccess.Common/Relay/WebSocketFrameTransport.cs`

Sem teste de unidade (precisa de um par WebSocket real → coberto na integração,
Plano 4). É um adaptador fino: uma mensagem WebSocket binária = um frame.

- [ ] **Step 1: Implementar**

`src/RemoteAccess.Common/Relay/WebSocketFrameTransport.cs`:

```csharp
using System.Net.WebSockets;

namespace RemoteAccess.Common.Relay;

/// <summary>
/// <see cref="IFrameTransport"/> sobre um <see cref="WebSocket"/>. Cada frame é
/// enviado como uma mensagem binária completa; a recepção remonta uma mensagem
/// binária inteira. Devolve null quando o par fecha a conexão.
/// </summary>
public sealed class WebSocketFrameTransport : IFrameTransport, IDisposable
{
    private const int MaxFrameSize = 16 * 1024 * 1024; // 16 MB por frame
    private readonly WebSocket _socket;
    private readonly byte[] _receiveBuffer = new byte[64 * 1024];

    public WebSocketFrameTransport(WebSocket socket) => _socket = socket;

    public Task SendAsync(ReadOnlyMemory<byte> frame, CancellationToken ct = default) =>
        _socket.SendAsync(frame, WebSocketMessageType.Binary, endOfMessage: true, ct);

    public async Task<byte[]?> ReceiveAsync(CancellationToken ct = default)
    {
        using var ms = new MemoryStream();
        while (true)
        {
            WebSocketReceiveResult result;
            try
            {
                result = await _socket.ReceiveAsync(_receiveBuffer, ct);
            }
            catch (WebSocketException)
            {
                return null;
            }

            if (result.MessageType == WebSocketMessageType.Close)
                return null;

            ms.Write(_receiveBuffer, 0, result.Count);
            if (ms.Length > MaxFrameSize)
                throw new InvalidOperationException("Frame WebSocket excede o tamanho máximo.");

            if (result.EndOfMessage)
                return ms.ToArray();
        }
    }

    public void Dispose() => _socket.Dispose();
}
```

- [ ] **Step 2: Compilar**

Run: `dotnet build src/RemoteAccess.Common/RemoteAccess.Common.csproj`
Expected: build sucesso.

- [ ] **Step 3: Commit**

```bash
git add src/RemoteAccess.Common/Relay/WebSocketFrameTransport.cs
git commit -m "feat(common): WebSocketFrameTransport (adaptador IFrameTransport)"
```

---

## Task 10: Suite verde + build Release

- [ ] **Step 1: Rodar a suite inteira do Common**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj`
Expected: todos passam (os 56 do MVP + os novos deste plano).

- [ ] **Step 2: Build Release da solução**

Run: `dotnet build -c Release`
Expected: build sucesso, sem warnings novos.

- [ ] **Step 3: Commit final (se houver ajustes)**

```bash
git add -A
git commit -m "test(relay-v2 common): suite verde + Release limpo"
```

---

## Notas para o implementador

- **APIs do BCL usadas:** `ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256)`,
  `PublicKey.ExportSubjectPublicKeyInfo()`, `ImportSubjectPublicKeyInfo`,
  `DeriveRawSecretAgreement(ECDiffieHellmanPublicKey)` (.NET 7+), `HKDF.DeriveKey`,
  `AesGcm(key, tagSizeInBytes)` (o ctor com tagSize evita o aviso de obsolescência
  do .NET 8), `SHA256.HashData`, `CryptographicOperations.FixedTimeEquals`,
  `RandomNumberGenerator.GetBytes`. Tudo em `net8.0` sem pacotes externos.
- **Concorrência nos testes de handshake:** `PerformAsync` dos dois lados precisa
  rodar em paralelo (cada lado espera frames do outro). Iniciar ambas as `Task`
  antes de dar `await`.
- **Por que `IFrameTransport` e não reusar `Stream`/`MessageChannel`:** o relay
  precisa repassar unidades atômicas opacas (frames) sem entender o conteúdo;
  modelar como mensagens binárias (uma WS message = um frame) torna o pump cego
  trivial e o resto testável em memória, sem servidor.
- Este plano **não** toca em Host/Viewer nem cria o servidor — isso é Plano 2
  (servidor Relay) e Plano 3 (integração nas pontas). Plano 4 = testes de
  integração ponta-a-ponta com WebSocket real.
