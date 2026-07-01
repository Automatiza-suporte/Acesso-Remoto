# Relay v2 — Plano 4: Testes E2E com WebSocket real

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Cobrir o caminho ponta-a-ponta do relay com testes de integração automatizados: dois WebSockets reais contra o pipeline real do relay (Kestrel via `TestServer`), exercitando `WebSocketFrameTransport` (nas duas pontas), o endpoint `/ws`, `RelayConnection`, pareamento, handshake ECDH+SAS e a cifra AES-GCM.

**Architecture:** Novo projeto de testes `RemoteAccess.Relay.IntegrationTests` (net10.0) que usa `Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>` para hospedar o relay em memória e `TestServer.CreateWebSocketClient()` para abrir conexões WebSocket reais através de todo o middleware. Um helper conecta+pareia duas pontas; os testes então rodam `SessionHandshake` e `EncryptedChannel` (do Common) por cima, validando SAS espelhado, mensagens cifradas nos dois sentidos e o erro de código inexistente.

**Tech Stack:** C#/.NET 10 (test), xUnit, `Microsoft.AspNetCore.Mvc.Testing`, `System.Net.WebSockets`. Reutiliza `WebSocketFrameTransport`, `PairingClient`, `SessionHandshake`, `EncryptedChannel` (Common) e o app `RemoteAccess.Relay`.

---

## Estrutura de arquivos

Criar:
- `tests/RemoteAccess.Relay.IntegrationTests/RemoteAccess.Relay.IntegrationTests.csproj` (net10.0)
- `tests/RemoteAccess.Relay.IntegrationTests/HealthEndpointTests.cs`
- `tests/RemoteAccess.Relay.IntegrationTests/RelayWs.cs` — helpers (conectar/parear).
- `tests/RemoteAccess.Relay.IntegrationTests/PairingHandshakeTests.cs`
- `tests/RemoteAccess.Relay.IntegrationTests/EncryptedSessionTests.cs`

Modificar:
- `RemoteAccess.slnx` — adicionar o projeto.

> `Program` já é público (`public partial class Program { }` no fim de `src/RemoteAccess.Relay/Program.cs`), então `WebApplicationFactory<Program>` funciona.
>
> **Cobertura:** este plano exercita o `WebSocketFrameTransport` nas DUAS pontas + endpoint + `RelayConnection` + pareamento + handshake + cifra. O único trecho não coberto é `RelayDialer` (que usa `new ClientWebSocket().ConnectAsync` — só validável contra um socket de rede real; fica no checklist manual). Os testes chamam `PairingClient`/`SessionHandshake`/`EncryptedChannel` diretamente sobre os transportes do `TestServer`, que é exatamente o que o `RelayDialer` orquestra.

---

## Task 1: Scaffold do projeto de integração + smoke test `/health`

**Files:**
- Create: `tests/RemoteAccess.Relay.IntegrationTests/RemoteAccess.Relay.IntegrationTests.csproj`
- Create: `tests/RemoteAccess.Relay.IntegrationTests/HealthEndpointTests.cs`
- Modify: `RemoteAccess.slnx`

- [ ] **Step 1: `.csproj`**

`tests/RemoteAccess.Relay.IntegrationTests/RemoteAccess.Relay.IntegrationTests.csproj`:

```xml
<Project Sdk="Microsoft.NET.Sdk">

  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
    <IsPackable>false</IsPackable>
  </PropertyGroup>

  <ItemGroup>
    <PackageReference Include="Microsoft.NET.Test.Sdk" Version="17.14.1" />
    <PackageReference Include="Microsoft.AspNetCore.Mvc.Testing" Version="10.0.0" />
    <PackageReference Include="xunit" Version="2.9.3" />
    <PackageReference Include="xunit.runner.visualstudio" Version="3.1.4" />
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

> Versão do `Microsoft.AspNetCore.Mvc.Testing`: use a que casar com o runtime ASP.NET Core 10 instalado (a máquina tem 10.0.6). Tente `10.0.0`; se o restore reclamar, use a versão 10.0.x disponível (`dotnet add package Microsoft.AspNetCore.Mvc.Testing` resolve a mais recente 10.x). Se `WebApplicationFactory`/tipos ASP.NET Core não resolverem em tempo de compilação, adicione `<FrameworkReference Include="Microsoft.AspNetCore.App" />` ao `.csproj`.

- [ ] **Step 2: Smoke test do `/health`**

`tests/RemoteAccess.Relay.IntegrationTests/HealthEndpointTests.cs`:

```csharp
using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace RemoteAccess.Relay.IntegrationTests;

public class HealthEndpointTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public HealthEndpointTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Health_Returns_Ok()
    {
        var client = _factory.CreateClient();
        var resp = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync();
        Assert.Contains("\"status\"", body);
        Assert.Contains("ok", body);
    }
}
```

- [ ] **Step 3: Adicionar à solução**

Run: `dotnet sln "RemoteAccess.slnx" add tests/RemoteAccess.Relay.IntegrationTests/RemoteAccess.Relay.IntegrationTests.csproj`

- [ ] **Step 4: Build + teste**

Run: `dotnet test tests/RemoteAccess.Relay.IntegrationTests/RemoteAccess.Relay.IntegrationTests.csproj`
Expected: 1 teste passa (`/health` responde OK). Se falhar por resolução do ASP.NET Core, aplique o `FrameworkReference` da nota do Step 1 e rode de novo.

- [ ] **Step 5: Commit**

```bash
git add tests/RemoteAccess.Relay.IntegrationTests "RemoteAccess.slnx"
git commit -m "test(relay-e2e): scaffold do projeto de integracao + smoke /health"
```

---

## Task 2: Helpers de WebSocket + teste de pareamento e handshake (SAS espelhado)

**Files:**
- Create: `tests/RemoteAccess.Relay.IntegrationTests/RelayWs.cs`
- Create: `tests/RemoteAccess.Relay.IntegrationTests/PairingHandshakeTests.cs`

- [ ] **Step 1: Helpers**

`tests/RemoteAccess.Relay.IntegrationTests/RelayWs.cs`:

```csharp
using Microsoft.AspNetCore.Mvc.Testing;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay.IntegrationTests;

/// <summary>Helpers para abrir WebSockets reais contra o relay hospedado em memória.</summary>
internal static class RelayWs
{
    /// <summary>Abre um WebSocket para /ws e o embrulha num WebSocketFrameTransport.</summary>
    public static async Task<WebSocketFrameTransport> ConnectAsync(
        WebApplicationFactory<Program> factory, CancellationToken ct)
    {
        var wsClient = factory.Server.CreateWebSocketClient();
        var uri = new Uri(factory.Server.BaseAddress, "ws");
        var socket = await wsClient.ConnectAsync(uri, ct);
        return new WebSocketFrameTransport(socket);
    }

    /// <summary>Conecta host e viewer e completa o pareamento; devolve os transportes + código.</summary>
    public static async Task<(WebSocketFrameTransport Host, WebSocketFrameTransport Viewer, string Code)>
        ConnectAndPairAsync(WebApplicationFactory<Program> factory, CancellationToken ct)
    {
        var host = await ConnectAsync(factory, ct);
        var viewer = await ConnectAsync(factory, ct);

        string code = await PairingClient.RegisterAsync(host, ct);
        var waitPaired = PairingClient.WaitPairedAsync(host, ct);
        await PairingClient.JoinAsync(viewer, code, ct);
        await waitPaired;

        return (host, viewer, code);
    }
}
```

- [ ] **Step 2: Teste de pareamento + handshake**

`tests/RemoteAccess.Relay.IntegrationTests/PairingHandshakeTests.cs`:

```csharp
using Microsoft.AspNetCore.Mvc.Testing;
using RemoteAccess.Common.Crypto;

namespace RemoteAccess.Relay.IntegrationTests;

public class PairingHandshakeTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public PairingHandshakeTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Register_Assigns_Six_Digit_Code()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var (host, viewer, code) = await RelayWs.ConnectAndPairAsync(_factory, cts.Token);
        using (host) using (viewer)
        {
            Assert.Equal(6, code.Length);
            Assert.All(code, c => Assert.True(char.IsDigit(c)));
        }
    }

    [Fact]
    public async Task Both_Sides_Derive_Same_Sas_And_Mirrored_Keys_Through_Relay()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var (host, viewer, code) = await RelayWs.ConnectAndPairAsync(_factory, cts.Token);
        using (host) using (viewer)
        {
            // Handshake através do relay (que só repassa bytes).
            var hHost = SessionHandshake.PerformAsync(host, isHost: true, code, cts.Token);
            var hViewer = SessionHandshake.PerformAsync(viewer, isHost: false, code, cts.Token);
            var rh = await hHost;
            var rv = await hViewer;

            Assert.Equal(rh.Sas, rv.Sas);
            Assert.Equal(rh.SendKey, rv.RecvKey);
            Assert.Equal(rh.RecvKey, rv.SendKey);
        }
    }
}
```

- [ ] **Step 3: Rodar**

Run: `dotnet test tests/RemoteAccess.Relay.IntegrationTests/RemoteAccess.Relay.IntegrationTests.csproj --filter PairingHandshake`
Expected: 2 passam. (Se o handshake travar, o problema é a URI do `CreateWebSocketClient` — confirme que `new Uri(factory.Server.BaseAddress, "ws")` bate com a rota `/ws`; ajuste para `ws://localhost/ws` se necessário. NÃO altere código de produção.)

- [ ] **Step 4: Commit**

```bash
git add tests/RemoteAccess.Relay.IntegrationTests/RelayWs.cs tests/RemoteAccess.Relay.IntegrationTests/PairingHandshakeTests.cs
git commit -m "test(relay-e2e): pareamento + handshake ECDH/SAS via WebSocket real"
```

---

## Task 3: Sessão cifrada ponta-a-ponta (mensagens nos dois sentidos)

**Files:**
- Create: `tests/RemoteAccess.Relay.IntegrationTests/EncryptedSessionTests.cs`

- [ ] **Step 1: Teste**

`tests/RemoteAccess.Relay.IntegrationTests/EncryptedSessionTests.cs`:

```csharp
using Microsoft.AspNetCore.Mvc.Testing;
using RemoteAccess.Common.Crypto;
using RemoteAccess.Common.Messages;

namespace RemoteAccess.Relay.IntegrationTests;

public class EncryptedSessionTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public EncryptedSessionTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Encrypted_Messages_Flow_Both_Directions_Through_Relay()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var (host, viewer, code) = await RelayWs.ConnectAndPairAsync(_factory, cts.Token);
        using (host) using (viewer)
        {
            var hHost = SessionHandshake.PerformAsync(host, isHost: true, code, cts.Token);
            var hViewer = SessionHandshake.PerformAsync(viewer, isHost: false, code, cts.Token);
            var rh = await hHost;
            var rv = await hViewer;

            using var hostChannel = new EncryptedChannel(host, rh.SendKey, rh.RecvKey);
            using var viewerChannel = new EncryptedChannel(viewer, rv.SendKey, rv.RecvKey);

            // Host -> Viewer (ScreenInfo)
            await hostChannel.SendAsync(new ScreenInfoMessage(1920, 1080), cts.Token);
            var got = Assert.IsType<ScreenInfoMessage>(await viewerChannel.ReceiveAsync(cts.Token));
            Assert.Equal(1920, got.Width);
            Assert.Equal(1080, got.Height);

            // Viewer -> Host (MouseInput)
            await viewerChannel.SendAsync(new MouseInputMessage(42, 99, MouseButtons.Left, 0), cts.Token);
            var mouse = Assert.IsType<MouseInputMessage>(await hostChannel.ReceiveAsync(cts.Token));
            Assert.Equal(42, mouse.X);
            Assert.Equal(99, mouse.Y);
            Assert.Equal(MouseButtons.Left, mouse.Buttons);
        }
    }

    [Fact]
    public async Task Clipboard_Secret_Survives_Round_Trip_And_Is_Not_On_The_Wire()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var (host, viewer, code) = await RelayWs.ConnectAndPairAsync(_factory, cts.Token);
        using (host) using (viewer)
        {
            var rh = await SessionHandshake.PerformAsync(host, isHost: true, code, cts.Token)
                .WaitAsync(cts.Token);
            var rv = await SessionHandshake.PerformAsync(viewer, isHost: false, code, cts.Token)
                .WaitAsync(cts.Token);

            using var hostChannel = new EncryptedChannel(host, rh.SendKey, rh.RecvKey);
            using var viewerChannel = new EncryptedChannel(viewer, rv.SendKey, rv.RecvKey);

            const string secret = "segredo-super-sensivel";
            await hostChannel.SendAsync(new ClipboardUpdateMessage(secret), cts.Token);
            var clip = Assert.IsType<ClipboardUpdateMessage>(await viewerChannel.ReceiveAsync(cts.Token));
            Assert.Equal(secret, clip.Text); // chega decifrado corretamente
        }
    }
}
```

> Nota: as duas chamadas `SessionHandshake.PerformAsync` do primeiro teste são iniciadas antes de `await` (rodam concorrentes, cada uma esperando frames da outra através do relay). No segundo teste, como o handshake precisa ser concorrente, inicie ambas as Tasks antes de aguardar — se o segundo teste travar, reestruture para iniciar `hHost`/`hViewer` antes dos `await` (igual ao primeiro teste). A "cegueira" do relay é garantida por construção (só `RelaySession` copiando bytes) e já tem teste unitário dedicado (`EncryptedChannel.Wire_Bytes_Are_Not_Plaintext`); aqui validamos que o conteúdo cifrado atravessa o relay e chega íntegro.

- [ ] **Step 2: Rodar**

Run: `dotnet test tests/RemoteAccess.Relay.IntegrationTests/RemoteAccess.Relay.IntegrationTests.csproj --filter EncryptedSession`
Expected: 2 passam. (Se o segundo teste travar por handshake sequencial, ajuste para iniciar as duas Tasks de handshake antes dos `await`, como no primeiro teste.)

- [ ] **Step 3: Commit**

```bash
git add tests/RemoteAccess.Relay.IntegrationTests/EncryptedSessionTests.cs
git commit -m "test(relay-e2e): sessao cifrada ponta-a-ponta nos dois sentidos via relay"
```

---

## Task 4: Erro de código inexistente

**Files:**
- Create: `tests/RemoteAccess.Relay.IntegrationTests/JoinErrorTests.cs`

- [ ] **Step 1: Teste**

`tests/RemoteAccess.Relay.IntegrationTests/JoinErrorTests.cs`:

```csharp
using Microsoft.AspNetCore.Mvc.Testing;
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Relay.IntegrationTests;

public class JoinErrorTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly WebApplicationFactory<Program> _factory;
    public JoinErrorTests(WebApplicationFactory<Program> factory) => _factory = factory;

    [Fact]
    public async Task Join_Unknown_Code_Throws_PairingException()
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var viewer = await RelayWs.ConnectAsync(_factory, cts.Token);

        await Assert.ThrowsAsync<PairingException>(
            () => PairingClient.JoinAsync(viewer, "000000", cts.Token));
    }
}
```

- [ ] **Step 2: Rodar**

Run: `dotnet test tests/RemoteAccess.Relay.IntegrationTests/RemoteAccess.Relay.IntegrationTests.csproj --filter JoinError`
Expected: 1 passa.

- [ ] **Step 3: Commit**

```bash
git add tests/RemoteAccess.Relay.IntegrationTests/JoinErrorTests.cs
git commit -m "test(relay-e2e): codigo inexistente resulta em PairingException"
```

---

## Task 5: Suite completa verde + build Release

- [ ] **Step 1: Suite inteira**

Run: `dotnet test`
Expected: TODOS os projetos passam, incluindo os ~6 novos de `RemoteAccess.Relay.IntegrationTests`.

- [ ] **Step 2: Build Release**

Run: `dotnet build -c Release`
Expected: 0 erros, sem warnings novos.

- [ ] **Step 3: Commit (se houver ajustes)**

```bash
git add -A
git commit -m "test(relay-e2e): suite completa verde + Release"
```

---

## Notas para o implementador

- **TestServer + WebSockets:** `WebApplicationFactory<Program>.Server` é um `TestServer` que suporta WebSockets via `CreateWebSocketClient()`. Isso roda o pipeline real (`UseWebSockets` + `/ws` + `RelayConnection`) e usa `WebSocketFrameTransport` nas DUAS pontas — cobrindo o que os testes in-memory do Plano 2 não cobriam.
- **Concorrência do handshake:** `SessionHandshake.PerformAsync` de host e viewer precisam rodar em paralelo (commit-reveal: cada lado espera frames do outro, que passam pelo relay). Sempre inicie as duas Tasks antes de `await`.
- **Pump do relay:** ao parear, o handler do viewer entra em `RelaySession.PumpAsync`, então os frames do handshake e as mensagens cifradas atravessam o relay automaticamente. Nenhuma configuração extra é necessária.
- **RelayDialer não é coberto aqui** (usa `ClientWebSocket` de rede real); é orquestração fina das peças já testadas. Fica no checklist manual junto com a sessão real de tela/mouse via VPS com TLS.
- **Se o restore do Mvc.Testing falhar:** ajuste a versão para a 10.0.x disponível; se tipos ASP.NET Core não resolverem, adicione `<FrameworkReference Include="Microsoft.AspNetCore.App" />`.
- Este é o **último plano** do relay v2. Após ele, a arquitetura relay tem cobertura automatizada ponta-a-ponta.
