# Relay v2 — Plano 2: Servidor `RemoteAccess.Relay`

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Criar o servidor de relay (ASP.NET Core/Kestrel, Linux) que pareia cliente e analista por um código de 6 dígitos e repassa o tráfego cifrado de forma **cega** (pump bidirecional de frames opacos).

**Architecture:** App `Microsoft.NET.Sdk.Web` (`net8.0`) que referencia `RemoteAccess.Common`. Um endpoint WebSocket `/ws` aceita conexões; lê **só** o primeiro frame de controle (`PairingProtocol`) para rotear; depois entra em `RelaySession.PumpAsync`, que copia bytes nos dois sentidos sem nunca decifrar. Estado de pareamento vive em memória (`PairingRegistry`, código→host pendente, TTL + uso único). `RateLimiter` por IP protege `/ws`. `/health` reporta métricas. O relay **não** usa a camada de cripto — é cego por construção.

**Tech Stack:** C#/.NET 8 (`Microsoft.NET.Sdk.Web`), xUnit 2.9.3, `System.Net.WebSockets`, `System.Threading.Channels` (test double), `ConcurrentDictionary`, `RandomNumberGenerator`.

---

## Estrutura de arquivos

Criar:
- `src/RemoteAccess.Relay/RemoteAccess.Relay.csproj` — projeto web (Sdk.Web, net8.0), referencia Common.
- `src/RemoteAccess.Relay/RateLimiter.cs` — limite por chave (IP) em janela fixa.
- `src/RemoteAccess.Relay/PairingRegistry.cs` — `PendingHost` + registro código→host pendente (TTL, uso único).
- `src/RemoteAccess.Relay/RelaySession.cs` — `PumpAsync` (cópia bidirecional cega).
- `src/RemoteAccess.Relay/RelayMetrics.cs` — contadores (sessões ativas).
- `src/RemoteAccess.Relay/RelayConnection.cs` — orquestra um socket: lê controle, registra/pareia, bombeia.
- `src/RemoteAccess.Relay/Program.cs` — host Kestrel: `UseWebSockets`, `/ws`, `/health`.
- `tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj` — net8.0, xUnit, referencia Relay + Common.
- `tests/RemoteAccess.Relay.Tests/InMemoryFrameTransport.cs` — par in-memory (cópia do test double, este projeto não enxerga o de Common.Tests).
- Testes: `RateLimiterTests.cs`, `PairingRegistryTests.cs`, `RelaySessionTests.cs`, `RelayConnectionTests.cs`.

Modificar:
- `RemoteAccess.slnx` — adicionar os dois projetos novos.

> **TLS/porta:** o app escuta via configuração padrão do ASP.NET (`ASPNETCORE_URLS`/Kestrel). TLS/443 é tratado no deploy (reverse proxy nginx/Caddy ou Kestrel HTTPS) — fora do escopo deste plano. A lógica abaixo independe disso.

---

## Task 1: Scaffold dos projetos + test double

**Files:**
- Create: `src/RemoteAccess.Relay/RemoteAccess.Relay.csproj`
- Create: `src/RemoteAccess.Relay/Program.cs` (placeholder mínimo)
- Create: `tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj`
- Create: `tests/RemoteAccess.Relay.Tests/InMemoryFrameTransport.cs`
- Create: `tests/RemoteAccess.Relay.Tests/ScaffoldTests.cs`
- Modify: `RemoteAccess.slnx`

- [ ] **Step 1: Criar o `.csproj` do relay**

`src/RemoteAccess.Relay/RemoteAccess.Relay.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk.Web">

  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <RootNamespace>RemoteAccess.Relay</RootNamespace>
  </PropertyGroup>

  <ItemGroup>
    <ProjectReference Include="..\RemoteAccess.Common\RemoteAccess.Common.csproj" />
  </ItemGroup>

</Project>
```

> Se o `dotnet new`/SDK exigir criar o projeto via template, gere um `web` mínimo e edite o `.csproj` para o conteúdo acima (padrão já usado neste repo: criar default e ajustar `<TargetFramework>`).

- [ ] **Step 2: `Program.cs` placeholder mínimo (compila e roda)**

`src/RemoteAccess.Relay/Program.cs`:

```csharp
var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok" }));

app.Run();

public partial class Program { } // exposto para testes futuros
```

- [ ] **Step 3: Criar o `.csproj` de testes**

`tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net8.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <IsPackable>false</IsPackable>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
    <PackageReference Include="xunit" Version="2.9.3" />
    <PackageReference Include="xunit.runner.visualstudio" Version="2.8.2" />
    <PackageReference Include="coverlet.collector" Version="6.0.4" />
  </ItemGroup>

  <ItemGroup>
    <Using Include="Xunit" />
  </ItemGroup>

  <ItemGroup>
    <ProjectReference Include="..\..\src\RemoteAccess.Relay\RemoteAccess.Relay.csproj" />
    <ProjectReference Include="..\..\src\RemoteAccess.Common\RemoteAccess.Common.csproj" />
  </ItemGroup>

</Project>
```

> Confirme as versões dos pacotes contra um `.csproj` de teste existente (ex.: `tests/RemoteAccess.Common.Tests`) e iguale-as; `xunit.runner.visualstudio` pode já vir no projeto existente — espelhe o que estiver lá.

- [ ] **Step 4: Test double in-memory** (cópia, pois o de `Common.Tests` é interno a outro assembly)

`tests/RemoteAccess.Relay.Tests/InMemoryFrameTransport.cs`:

```csharp
using System.Threading.Channels;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay.Tests;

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
        _outbound.TryWrite(frame.ToArray());
        return Task.CompletedTask;
    }

    public async Task<byte[]?> ReceiveAsync(CancellationToken ct = default)
    {
        try { return await _inbound.ReadAsync(ct); }
        catch (ChannelClosedException) { return null; }
    }

    public void Close() => _outbound.TryComplete();
}
```

- [ ] **Step 5: Teste de fumaça do scaffold**

`tests/RemoteAccess.Relay.Tests/ScaffoldTests.cs`:

```csharp
using RemoteAccess.Common.Relay;
using RemoteAccess.Relay.Tests;

namespace RemoteAccess.Relay.Tests;

public class ScaffoldTests
{
    [Fact]
    public async Task InMemoryTransport_Pair_Works()
    {
        var (a, b) = InMemoryFrameTransport.CreatePair();
        await a.SendAsync(new byte[] { 1 });
        Assert.Equal(new byte[] { 1 }, await b.ReceiveAsync(CancellationToken.None));
    }
}
```

- [ ] **Step 6: Adicionar os projetos à solução**

Run:
```
dotnet sln "RemoteAccess.slnx" add src/RemoteAccess.Relay/RemoteAccess.Relay.csproj tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj
```
Expected: dois projetos adicionados.

- [ ] **Step 7: Build + teste**

Run: `dotnet build src/RemoteAccess.Relay/RemoteAccess.Relay.csproj` then `dotnet test tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj`
Expected: build OK; 1 teste passa.

- [ ] **Step 8: Commit**

```bash
git add src/RemoteAccess.Relay tests/RemoteAccess.Relay.Tests "RemoteAccess.slnx"
git commit -m "feat(relay): scaffold do projeto RemoteAccess.Relay + testes"
```

---

## Task 2: `RateLimiter`

**Files:**
- Create: `src/RemoteAccess.Relay/RateLimiter.cs`
- Test: `tests/RemoteAccess.Relay.Tests/RateLimiterTests.cs`

Janela fixa por chave: até `maxPerWindow` aquisições por `window`; relógio injetável para teste.

- [ ] **Step 1: Teste primeiro**

`tests/RemoteAccess.Relay.Tests/RateLimiterTests.cs`:

```csharp
using RemoteAccess.Relay;

namespace RemoteAccess.Relay.Tests;

public class RateLimiterTests
{
    [Fact]
    public void Allows_Up_To_Max_Then_Blocks()
    {
        var now = DateTimeOffset.UnixEpoch;
        var limiter = new RateLimiter(maxPerWindow: 3, window: TimeSpan.FromMinutes(1), now: () => now);

        Assert.True(limiter.TryAcquire("1.2.3.4"));
        Assert.True(limiter.TryAcquire("1.2.3.4"));
        Assert.True(limiter.TryAcquire("1.2.3.4"));
        Assert.False(limiter.TryAcquire("1.2.3.4")); // 4ª excede
    }

    [Fact]
    public void Separate_Keys_Have_Separate_Budgets()
    {
        var now = DateTimeOffset.UnixEpoch;
        var limiter = new RateLimiter(1, TimeSpan.FromMinutes(1), () => now);
        Assert.True(limiter.TryAcquire("a"));
        Assert.True(limiter.TryAcquire("b"));
        Assert.False(limiter.TryAcquire("a"));
    }

    [Fact]
    public void Resets_After_Window()
    {
        var now = DateTimeOffset.UnixEpoch;
        var limiter = new RateLimiter(1, TimeSpan.FromMinutes(1), () => now);
        Assert.True(limiter.TryAcquire("a"));
        Assert.False(limiter.TryAcquire("a"));
        now = now.AddMinutes(1); // janela passou
        Assert.True(limiter.TryAcquire("a"));
    }
}
```

- [ ] **Step 2: Rodar para FALHAR**

Run: `dotnet test tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj --filter RateLimiter`

- [ ] **Step 3: Implementar**

`src/RemoteAccess.Relay/RateLimiter.cs`:

```csharp
using System.Collections.Concurrent;

namespace RemoteAccess.Relay;

/// <summary>Limite de aquisições por chave (ex.: IP) em janela fixa.</summary>
public sealed class RateLimiter
{
    private readonly int _maxPerWindow;
    private readonly TimeSpan _window;
    private readonly Func<DateTimeOffset> _now;
    private readonly ConcurrentDictionary<string, (DateTimeOffset WindowStart, int Count)> _buckets = new();

    public RateLimiter(int maxPerWindow, TimeSpan window, Func<DateTimeOffset>? now = null)
    {
        _maxPerWindow = maxPerWindow;
        _window = window;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    /// <summary>Devolve true se a aquisição é permitida (e a contabiliza).</summary>
    public bool TryAcquire(string key)
    {
        var now = _now();
        var updated = _buckets.AddOrUpdate(
            key,
            _ => (now, 1),
            (_, cur) => now - cur.WindowStart >= _window ? (now, 1) : (cur.WindowStart, cur.Count + 1));
        return updated.Count <= _maxPerWindow;
    }
}
```

- [ ] **Step 4: Rodar para PASSAR**

Run: `dotnet test tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj --filter RateLimiter`
Expected: 3 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Relay/RateLimiter.cs tests/RemoteAccess.Relay.Tests/RateLimiterTests.cs
git commit -m "feat(relay): RateLimiter por IP em janela fixa"
```

---

## Task 3: `PairingRegistry` + `PendingHost`

**Files:**
- Create: `src/RemoteAccess.Relay/PairingRegistry.cs`
- Test: `tests/RemoteAccess.Relay.Tests/PairingRegistryTests.cs`

`PendingHost` guarda o transporte do host, o código, a expiração e dois sinais:
`ViewerArrived` (libera o host da espera quando o viewer entra) e `SessionEnded`
(libera o host quando a sessão termina). O `Register` aloca um código único de 6
dígitos; `TryClaim` remove (uso único) e valida TTL. Relógio e gerador de código
injetáveis para teste.

- [ ] **Step 1: Teste primeiro**

`tests/RemoteAccess.Relay.Tests/PairingRegistryTests.cs`:

```csharp
using RemoteAccess.Relay;
using RemoteAccess.Relay.Tests;

namespace RemoteAccess.Relay.Tests;

public class PairingRegistryTests
{
    private static (InMemoryFrameTransport, InMemoryFrameTransport) Pair() =>
        InMemoryFrameTransport.CreatePair();

    [Fact]
    public void Register_Returns_Pending_With_Code()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3), codeFactory: () => "482915");
        var (host, _) = Pair();
        var pending = registry.Register(host);
        Assert.Equal("482915", pending.Code);
        Assert.Same(host, pending.Host);
    }

    [Fact]
    public void Register_Avoids_Code_Collision()
    {
        int n = 0;
        var codes = new[] { "111111", "111111", "222222" };
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3), codeFactory: () => codes[n++]);
        var (h1, _) = Pair();
        var (h2, _) = Pair();
        var p1 = registry.Register(h1);
        var p2 = registry.Register(h2); // primeiro "111111" colide → usa "222222"
        Assert.Equal("111111", p1.Code);
        Assert.Equal("222222", p2.Code);
    }

    [Fact]
    public void TryClaim_Matches_And_Is_Single_Use()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3), codeFactory: () => "300000");
        var (host, _) = Pair();
        registry.Register(host);

        Assert.True(registry.TryClaim("300000", out var claimed));
        Assert.NotNull(claimed);
        Assert.False(registry.TryClaim("300000", out _)); // uso único
    }

    [Fact]
    public void TryClaim_Unknown_Code_Fails()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3));
        Assert.False(registry.TryClaim("999999", out var claimed));
        Assert.Null(claimed);
    }

    [Fact]
    public void TryClaim_Expired_Code_Fails()
    {
        var now = DateTimeOffset.UnixEpoch;
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3), codeFactory: () => "400000", now: () => now);
        var (host, _) = Pair();
        registry.Register(host);
        now = now.AddMinutes(4); // passou o TTL
        Assert.False(registry.TryClaim("400000", out _));
    }

    [Fact]
    public void Default_Code_Is_Six_Digits()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(3));
        var (host, _) = Pair();
        var pending = registry.Register(host);
        Assert.Equal(6, pending.Code.Length);
        Assert.All(pending.Code, c => Assert.True(char.IsDigit(c)));
    }
}
```

- [ ] **Step 2: Rodar para FALHAR**

Run: `dotnet test tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj --filter PairingRegistry`

- [ ] **Step 3: Implementar**

`src/RemoteAccess.Relay/PairingRegistry.cs`:

```csharp
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay;

/// <summary>Host registrado aguardando pareamento.</summary>
public sealed class PendingHost
{
    public required string Code { get; init; }
    public required IFrameTransport Host { get; init; }
    public required DateTimeOffset ExpiresAt { get; init; }

    /// <summary>Concluído quando um viewer reivindica o código.</summary>
    public TaskCompletionSource ViewerArrived { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Concluído quando a sessão pareada termina.</summary>
    public TaskCompletionSource SessionEnded { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
}

/// <summary>Registro em memória de hosts pendentes, indexado por código (uso único, TTL).</summary>
public sealed class PairingRegistry
{
    private readonly ConcurrentDictionary<string, PendingHost> _pending = new();
    private readonly TimeSpan _ttl;
    private readonly Func<string> _codeFactory;
    private readonly Func<DateTimeOffset> _now;

    public PairingRegistry(TimeSpan ttl, Func<string>? codeFactory = null, Func<DateTimeOffset>? now = null)
    {
        _ttl = ttl;
        _codeFactory = codeFactory ?? DefaultCode;
        _now = now ?? (() => DateTimeOffset.UtcNow);
    }

    public int PendingCount => _pending.Count;

    /// <summary>Aloca um código único e registra o host. Lança se não achar código livre.</summary>
    public PendingHost Register(IFrameTransport host)
    {
        for (int attempt = 0; attempt < 100; attempt++)
        {
            string code = _codeFactory();
            var pending = new PendingHost { Code = code, Host = host, ExpiresAt = _now() + _ttl };
            if (_pending.TryAdd(code, pending))
                return pending;
        }
        throw new InvalidOperationException("Não foi possível alocar um código livre.");
    }

    /// <summary>Reivindica um código (uso único). False se inexistente ou expirado.</summary>
    public bool TryClaim(string code, out PendingHost? pending)
    {
        if (_pending.TryRemove(code, out var p) && p.ExpiresAt > _now())
        {
            pending = p;
            return true;
        }
        pending = null;
        return false;
    }

    /// <summary>Remove um código pendente (ex.: host desistiu / TTL).</summary>
    public void Remove(string code) => _pending.TryRemove(code, out _);

    private static string DefaultCode()
    {
        Span<byte> b = stackalloc byte[4];
        RandomNumberGenerator.Fill(b);
        uint v = BinaryPrimitives.ReadUInt32BigEndian(b);
        return (v % 1_000_000u).ToString("D6");
    }
}
```

- [ ] **Step 4: Rodar para PASSAR**

Run: `dotnet test tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj --filter PairingRegistry`
Expected: 6 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Relay/PairingRegistry.cs tests/RemoteAccess.Relay.Tests/PairingRegistryTests.cs
git commit -m "feat(relay): PairingRegistry (codigo unico, TTL, uso unico)"
```

---

## Task 4: `RelaySession.PumpAsync` (pump cego bidirecional)

**Files:**
- Create: `src/RemoteAccess.Relay/RelaySession.cs`
- Test: `tests/RemoteAccess.Relay.Tests/RelaySessionTests.cs`

Copia frames `a→b` e `b→a` até um lado fechar; quando um sentido termina, cancela
o outro (via CTS ligado) para os dois encerrarem. Nunca inspeciona conteúdo.

- [ ] **Step 1: Teste primeiro**

`tests/RemoteAccess.Relay.Tests/RelaySessionTests.cs`:

```csharp
using RemoteAccess.Relay;
using RemoteAccess.Relay.Tests;

namespace RemoteAccess.Relay.Tests;

public class RelaySessionTests
{
    [Fact]
    public async Task Pump_Forwards_Both_Directions()
    {
        var (clientA, relayA) = InMemoryFrameTransport.CreatePair();
        var (relayB, clientB) = InMemoryFrameTransport.CreatePair();
        var pump = RelaySession.PumpAsync(relayA, relayB);

        await clientA.SendAsync(new byte[] { 1, 2 });
        Assert.Equal(new byte[] { 1, 2 }, await clientB.ReceiveAsync(CancellationToken.None));

        await clientB.SendAsync(new byte[] { 9 });
        Assert.Equal(new byte[] { 9 }, await clientA.ReceiveAsync(CancellationToken.None));

        clientA.Close();
        await pump.WaitAsync(TimeSpan.FromSeconds(5)); // termina ao fechar um lado
    }

    [Fact]
    public async Task Pump_Ends_When_Either_Side_Closes()
    {
        var (clientA, relayA) = InMemoryFrameTransport.CreatePair();
        var (relayB, clientB) = InMemoryFrameTransport.CreatePair();
        var pump = RelaySession.PumpAsync(relayA, relayB);

        clientB.Close(); // fecha o outro lado
        await pump.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
```

- [ ] **Step 2: Rodar para FALHAR**

Run: `dotnet test tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj --filter RelaySession`

- [ ] **Step 3: Implementar**

`src/RemoteAccess.Relay/RelaySession.cs`:

```csharp
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay;

/// <summary>Pump cego: copia frames opacos entre dois transportes nos dois sentidos.</summary>
public static class RelaySession
{
    public static async Task PumpAsync(IFrameTransport a, IFrameTransport b, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var aToB = CopyAsync(a, b, cts);
        var bToA = CopyAsync(b, a, cts);
        await Task.WhenAll(aToB, bToA);
    }

    private static async Task CopyAsync(IFrameTransport from, IFrameTransport to, CancellationTokenSource cts)
    {
        try
        {
            while (true)
            {
                byte[]? frame;
                try { frame = await from.ReceiveAsync(cts.Token); }
                catch (OperationCanceledException) { break; }
                catch { break; }

                if (frame is null) break;

                try { await to.SendAsync(frame, cts.Token); }
                catch (OperationCanceledException) { break; }
                catch { break; }
            }
        }
        finally
        {
            cts.Cancel(); // sinaliza o sentido oposto a parar
        }
    }
}
```

- [ ] **Step 4: Rodar para PASSAR**

Run: `dotnet test tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj --filter RelaySession`
Expected: 2 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Relay/RelaySession.cs tests/RemoteAccess.Relay.Tests/RelaySessionTests.cs
git commit -m "feat(relay): RelaySession pump cego bidirecional"
```

---

## Task 5: `RelayMetrics` + `RelayConnection` (orquestração) + teste de ponta a ponta em memória

**Files:**
- Create: `src/RemoteAccess.Relay/RelayMetrics.cs`
- Create: `src/RemoteAccess.Relay/RelayConnection.cs`
- Test: `tests/RemoteAccess.Relay.Tests/RelayConnectionTests.cs`

`RelayConnection.HandleAsync` lê o primeiro frame de controle e roteia:
- **Register** → registra, envia `Registered{code}`, espera o viewer (com TTL); ao
  parear, espera o fim da sessão (o viewer é quem bombeia).
- **Join{code}** → reivindica; se falhar, `Error{NoSuchSession}`; se ok, sinaliza o
  host, envia `Paired` às duas pontas, bombeia e, ao fim, sinaliza `SessionEnded`.

- [ ] **Step 1: Teste primeiro (orquestração completa sem WebSocket)**

`tests/RemoteAccess.Relay.Tests/RelayConnectionTests.cs`:

```csharp
using RemoteAccess.Common.Relay;
using RemoteAccess.Relay;
using RemoteAccess.Relay.Tests;

namespace RemoteAccess.Relay.Tests;

public class RelayConnectionTests
{
    [Fact]
    public async Task Host_And_Viewer_Pair_And_Frames_Relay_Through()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(1), codeFactory: () => "424242");
        var metrics = new RelayMetrics();
        var (hostClient, hostRelay) = InMemoryFrameTransport.CreatePair();
        var (viewerClient, viewerRelay) = InMemoryFrameTransport.CreatePair();

        // Host: manda Register, inicia o handler.
        await hostClient.SendAsync(PairingProtocol.EncodeRegister());
        var hostHandler = RelayConnection.HandleAsync(hostRelay, registry, metrics, CancellationToken.None);

        var reg = PairingProtocol.Decode((await hostClient.ReceiveAsync())!);
        Assert.Equal(PairingOp.Registered, reg.Op);
        Assert.Equal("424242", reg.Text);

        // Viewer: manda Join, inicia o handler.
        await viewerClient.SendAsync(PairingProtocol.EncodeJoin("424242"));
        var viewerHandler = RelayConnection.HandleAsync(viewerRelay, registry, metrics, CancellationToken.None);

        // Os dois recebem Paired.
        Assert.Equal(PairingOp.Paired, PairingProtocol.Decode((await viewerClient.ReceiveAsync())!).Op);
        Assert.Equal(PairingOp.Paired, PairingProtocol.Decode((await hostClient.ReceiveAsync())!).Op);

        // Um frame opaco do host chega ao viewer.
        await hostClient.SendAsync(new byte[] { 7, 7, 7 });
        Assert.Equal(new byte[] { 7, 7, 7 }, await viewerClient.ReceiveAsync(CancellationToken.None));

        // E na volta.
        await viewerClient.SendAsync(new byte[] { 5 });
        Assert.Equal(new byte[] { 5 }, await hostClient.ReceiveAsync(CancellationToken.None));

        // Fechar um lado encerra os dois handlers.
        hostClient.Close();
        await Task.WhenAll(hostHandler, viewerHandler).WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Join_Unknown_Code_Gets_Error()
    {
        var registry = new PairingRegistry(TimeSpan.FromMinutes(1));
        var metrics = new RelayMetrics();
        var (viewerClient, viewerRelay) = InMemoryFrameTransport.CreatePair();

        await viewerClient.SendAsync(PairingProtocol.EncodeJoin("000000"));
        var handler = RelayConnection.HandleAsync(viewerRelay, registry, metrics, CancellationToken.None);

        var resp = PairingProtocol.Decode((await viewerClient.ReceiveAsync())!);
        Assert.Equal(PairingOp.Error, resp.Op);
        await handler.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
```

- [ ] **Step 2: Rodar para FALHAR**

Run: `dotnet test tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj --filter RelayConnection`

- [ ] **Step 3: Implementar `RelayMetrics`**

`src/RemoteAccess.Relay/RelayMetrics.cs`:

```csharp
namespace RemoteAccess.Relay;

/// <summary>Contadores em memória para o endpoint /health.</summary>
public sealed class RelayMetrics
{
    private int _activeSessions;

    public int ActiveSessions => Volatile.Read(ref _activeSessions);

    public void IncrementSessions() => Interlocked.Increment(ref _activeSessions);
    public void DecrementSessions() => Interlocked.Decrement(ref _activeSessions);
}
```

- [ ] **Step 4: Implementar `RelayConnection`**

`src/RemoteAccess.Relay/RelayConnection.cs`:

```csharp
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay;

/// <summary>Orquestra uma conexão: lê o controle, registra/pareia e bombeia.</summary>
public static class RelayConnection
{
    public static async Task HandleAsync(
        IFrameTransport transport, PairingRegistry registry, RelayMetrics metrics, CancellationToken ct)
    {
        var first = await transport.ReceiveAsync(ct);
        if (first is null) return;

        PairingOp op;
        string text;
        try { (op, text) = PairingProtocol.Decode(first); }
        catch (FormatException) { return; }

        switch (op)
        {
            case PairingOp.Register:
                await HandleHostAsync(transport, registry, ct);
                break;
            case PairingOp.Join:
                await HandleViewerAsync(transport, registry, metrics, text, ct);
                break;
            default:
                await transport.SendAsync(PairingProtocol.EncodeError("UnexpectedOp"), ct);
                break;
        }
    }

    private static async Task HandleHostAsync(IFrameTransport host, PairingRegistry registry, CancellationToken ct)
    {
        var pending = registry.Register(host);
        await host.SendAsync(PairingProtocol.EncodeRegistered(pending.Code), ct);

        // Fase 1: aguardar um viewer, limitado pelo TTL (ou desconexão via ct).
        try
        {
            using var ttlCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            ttlCts.CancelAfter(TimeSpan.FromMinutes(3));
            await pending.ViewerArrived.Task.WaitAsync(ttlCts.Token);
        }
        catch (OperationCanceledException)
        {
            registry.Remove(pending.Code);
            return;
        }

        // Fase 2: pareado — o viewer bombeia; aguardamos o fim da sessão.
        await pending.SessionEnded.Task;
    }

    private static async Task HandleViewerAsync(
        IFrameTransport viewer, PairingRegistry registry, RelayMetrics metrics, string code, CancellationToken ct)
    {
        if (!registry.TryClaim(code, out var pending) || pending is null)
        {
            await viewer.SendAsync(PairingProtocol.EncodeError("NoSuchSession"), ct);
            return;
        }

        pending.ViewerArrived.TrySetResult(); // libera o host da fase 1
        metrics.IncrementSessions();
        try
        {
            await viewer.SendAsync(PairingProtocol.EncodePaired(), ct);
            await pending.Host.SendAsync(PairingProtocol.EncodePaired(), ct);
            await RelaySession.PumpAsync(pending.Host, viewer, ct);
        }
        finally
        {
            metrics.DecrementSessions();
            pending.SessionEnded.TrySetResult(); // libera o host da fase 2
        }
    }
}
```

- [ ] **Step 5: Rodar para PASSAR**

Run: `dotnet test tests/RemoteAccess.Relay.Tests/RemoteAccess.Relay.Tests.csproj --filter RelayConnection`
Expected: 2 passam.

- [ ] **Step 6: Commit**

```bash
git add src/RemoteAccess.Relay/RelayMetrics.cs src/RemoteAccess.Relay/RelayConnection.cs tests/RemoteAccess.Relay.Tests/RelayConnectionTests.cs
git commit -m "feat(relay): RelayConnection (orquestracao de pareamento + pump) e RelayMetrics"
```

---

## Task 6: Wiring do host Kestrel (`Program.cs`)

**Files:**
- Modify: `src/RemoteAccess.Relay/Program.cs`

Liga tudo: `UseWebSockets`, endpoint `/ws` (rate-limit por IP → aceita socket →
`RelayConnection.HandleAsync`), e `/health` com métricas. O endpoint em si é
coberto por testes de integração com WebSocket real no **Plano 4**; aqui apenas
montamos e garantimos a compilação.

- [ ] **Step 1: Implementar `Program.cs`**

`src/RemoteAccess.Relay/Program.cs`:

```csharp
using RemoteAccess.Common.Relay;
using RemoteAccess.Relay;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton(new PairingRegistry(TimeSpan.FromMinutes(3)));
builder.Services.AddSingleton(new RateLimiter(maxPerWindow: 30, window: TimeSpan.FromMinutes(1)));
builder.Services.AddSingleton<RelayMetrics>();

var app = builder.Build();

app.UseWebSockets();

var registry = app.Services.GetRequiredService<PairingRegistry>();
var rateLimiter = app.Services.GetRequiredService<RateLimiter>();
var metrics = app.Services.GetRequiredService<RelayMetrics>();

app.MapGet("/health", () => Results.Ok(new
{
    status = "ok",
    pendingPairings = registry.PendingCount,
    activeSessions = metrics.ActiveSessions,
}));

app.Map("/ws", async (HttpContext ctx) =>
{
    if (!ctx.WebSockets.IsWebSocketRequest)
    {
        ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }

    var clientIp = ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown";
    if (!rateLimiter.TryAcquire(clientIp))
    {
        ctx.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        return;
    }

    using var socket = await ctx.WebSockets.AcceptWebSocketAsync();
    using var transport = new WebSocketFrameTransport(socket);
    await RelayConnection.HandleAsync(transport, registry, metrics, ctx.RequestAborted);
});

app.Run();

public partial class Program { } // exposto para testes de integração (Plano 4)
```

- [ ] **Step 2: Build**

Run: `dotnet build src/RemoteAccess.Relay/RemoteAccess.Relay.csproj`
Expected: build OK, 0 erros.

- [ ] **Step 3: Smoke manual opcional (não automatizado)**

Opcional: `dotnet run --project src/RemoteAccess.Relay` e em outro terminal
`curl http://localhost:5000/health` (ou a porta que o Kestrel logar) deve devolver
`{"status":"ok","pendingPairings":0,"activeSessions":0}`. Encerrar com Ctrl+C.

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Relay/Program.cs
git commit -m "feat(relay): wiring Kestrel (/ws WebSocket + /health)"
```

---

## Task 7: Suite verde + build Release + publish Linux

- [ ] **Step 1: Suite inteira**

Run: `dotnet test`
Expected: todos passam (124 anteriores + os novos do `RemoteAccess.Relay.Tests`).

- [ ] **Step 2: Build Release**

Run: `dotnet build -c Release`
Expected: build OK, sem warnings novos.

- [ ] **Step 3: Verificar publish para Linux (o relay roda em Linux)**

Run: `dotnet publish src/RemoteAccess.Relay/RemoteAccess.Relay.csproj -c Release -r linux-x64 --self-contained true -o publish/Relay`
Expected: publica sem erro (gera o executável `RemoteAccess.Relay` para Linux). Isso valida que o app é deployável no VPS.

- [ ] **Step 4: Commit (se houver ajustes)**

```bash
git add -A
git commit -m "test(relay): suite verde + Release + publish linux-x64 validados"
```

> Não commitar a pasta `publish/` (já está fora do versionamento; se aparecer no `git status`, ignorar).

---

## Notas para o implementador

- **O relay é cego:** depois do `Paired`, `RelayConnection` só chama
  `RelaySession.PumpAsync`, que copia bytes opacos. Nenhuma chave/decifração no
  servidor — toda a cripto (ECDH/AES) acontece nas pontas (Plano 1) e os frames
  cifrados apenas atravessam.
- **Coordenação host/viewer:** o **viewer** é quem bombeia (tem os dois
  transportes após `TryClaim`); o **host** apenas mantém o socket aberto,
  liberado por `ViewerArrived` (fase 1, com TTL) e depois por `SessionEnded`
  (fase 2). `ctx.RequestAborted` cancela a espera se o host cair antes de parear,
  evitando vazamento de pendências.
- **Limitação aceita (YAGNI):** se o host cair durante a fase 1, a pendência só
  some quando o TTL/RequestAborted dispara. Sem sweeper dedicado — o TTL resolve.
- **TLS/porta/escala:** tratados no deploy (Plano 3/ops). Multi-node (registry
  compartilhado) está fora de escopo — documentado, não construído.
- **Integração real (WebSocket):** o endpoint `/ws` e `WebSocketFrameTransport`
  são exercitados de verdade no Plano 4 (dois `ClientWebSocket` contra um Kestrel
  em memória). Aqui a orquestração é testada com transportes in-memory.
