# Relay v2 — Plano 3: Integração nas pontas (Host + Viewer)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Migrar Host e Viewer do TCP direto para o relay (WebSocket): discar `wss://relay/ws`, parear por código de 6 dígitos atribuído pelo relay, fazer o handshake ECDH+SAS, confirmar o SAS nas duas pontas e rodar a sessão existente sobre o canal cifrado. Remove o modo TCP direto da UI.

**Architecture:** A camada de sessão (captura/input/clipboard/arquivos) já é agnóstica ao transporte porque opera sobre `IMessageChannel`. Adicionamos no `Common` um `RelayDialer` que disca o WebSocket, faz pareamento + handshake e devolve um `EncryptedChannel` + o SAS. As pontas refatoram `HostConnection`/`ViewerConnection` para receber um `IMessageChannel` pronto (sem TCP/Auth próprios). A UI WPF ganha: leitura da URL do relay de `relay.json`, exibição do código de sessão (vindo do relay) e uma janela modal de confirmação de SAS (`SasWindow`) em cada ponta.

**Tech Stack:** C#/.NET 8 (`net8.0-windows`, WPF) nas pontas; `net8.0` no Common; `System.Net.WebSockets.ClientWebSocket`, `System.Text.Json`. Reaproveita Plano 1 (`PairingClient`, `SessionHandshake`, `EncryptedChannel`, `WebSocketFrameTransport`).

---

## Estrutura de arquivos

Criar no `Common`:
- `Relay/RelayConfig.cs` — lê `relay.json` (URL do relay) ao lado do executável.
- `Relay/RelayDialer.cs` — disca wss, pareia + handshake; devolve `RelaySessionResult`.
- `Relay/RelaySessionResult.cs` — `IMessageChannel Channel`, `string Sas`, `string Code` (IDisposable; fecha canal+transporte).

Modificar no `Common`:
- `Crypto/EncryptedChannel.cs` — **lock de envio** (serializa Seal+envio; corrige reuso de nonce sob envios concorrentes).

Modificar no `Host`:
- `Net/HostConnection.cs` — passa a operar sobre `IMessageChannel` (`RunSessionAsync`); remove TcpListener/Auth/porta/senha.
- `MainWindow.xaml` / `MainWindow.xaml.cs` — fluxo relay + exibe código + status; remove lista de IPs.
- `SasWindow.xaml` / `SasWindow.xaml.cs` — **novo**, modal de confirmação de SAS.

Modificar no `Viewer`:
- `Net/ViewerConnection.cs` — recebe `IMessageChannel` pronto (`InitializeAsync`); remove TcpClient/Auth/host/porta/senha.
- `ConnectWindow.xaml` / `ConnectWindow.xaml.cs` — campo "Código da sessão" + URL via config; remove IP/senha.
- `SasWindow.xaml` / `SasWindow.xaml.cs` — **novo**, modal de confirmação de SAS.
- `RemoteWindow.xaml.cs` — passa a dispor a `ViewerConnection` ao fechar.

Testes:
- `tests/RemoteAccess.Common.Tests/Crypto/EncryptedChannelTests.cs` — teste de envios concorrentes.
- `tests/RemoteAccess.Common.Tests/Relay/RelayConfigTests.cs` — **novo**.

> **Decisões (do brainstorming):** SAS com **confirmação explícita nos dois lados**; URL do relay via **arquivo `relay.json` ao lado do exe**. O código de 6 dígitos agora é **atribuído pelo relay** (não gerado localmente); ele é o credencial de encontro (a segurança vem do ECDH+SAS).
>
> **Mantido (não remover):** `MessageChannel`, `AuthHandshake` e os testes de loopback TCP do MVP continuam no Common (ainda cobertos por `RemoteAccess.Integration.Tests`). Apenas as **pontas** deixam de usá-los.

---

## Task 1: Common — lock de envio no `EncryptedChannel` (correção de concorrência)

**Files:**
- Modify: `src/RemoteAccess.Common/Crypto/EncryptedChannel.cs`
- Modify: `tests/RemoteAccess.Common.Tests/Crypto/EncryptedChannelTests.cs`

O `AeadCipher.Seal` incrementa um contador de nonce **não-atômico**; envios concorrentes (o Viewer envia mouse/teclado/heartbeat/arquivos de várias threads) reutilizariam nonce no AES-GCM. Serializamos Seal+envio com um `SemaphoreSlim` (como o `MessageChannel` original já fazia).

- [ ] **Step 1: Teste de envios concorrentes (TDD — primeiro)**

Adicionar ao `EncryptedChannelTests` (a classe já existe):

```csharp
    [Fact]
    public async Task Concurrent_Sends_All_Arrive_Intact()
    {
        var (host, viewer) = Pair();
        const int n = 200;

        // Dispara n envios concorrentes do host.
        var sends = Enumerable.Range(0, n)
            .Select(i => Task.Run(() => host.SendAsync(new MouseInputMessage(i, i, MouseButtons.None, 0))))
            .ToArray();
        await Task.WhenAll(sends);

        // Todas as n mensagens são decifradas sem erro de nonce (ordem pode variar).
        var seen = new HashSet<int>();
        for (int i = 0; i < n; i++)
        {
            var msg = Assert.IsType<MouseInputMessage>(await viewer.ReceiveAsync());
            seen.Add(msg.X);
        }
        Assert.Equal(n, seen.Count);
    }
```

> Requer `using System.Linq;` no arquivo de teste (adicione se faltar). `Pair()` e os usings de `Messages` já existem na classe.

- [ ] **Step 2: Rodar para FALHAR (ou ficar instável)**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter EncryptedChannel`
Expected: o novo teste falha de forma intermitente (erro de tag/nonce do GCM ou contagem != n) sem o lock. Se passar por acaso, o lock ainda é necessário por correção — prossiga.

- [ ] **Step 3: Implementar o lock de envio**

Editar `src/RemoteAccess.Common/Crypto/EncryptedChannel.cs`. Adicionar o campo e serializar o envio:

```csharp
    private readonly IFrameTransport _transport;
    private readonly AeadCipher _sender;
    private readonly AeadCipher _receiver;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
```

Trocar o corpo de `SendAsync` para serializar Seal+envio sob o lock:

```csharp
    public async Task SendAsync(IMessage message, CancellationToken ct = default)
    {
        byte[] payload = message.Serialize();
        var plain = new byte[1 + payload.Length];
        plain[0] = (byte)message.Type;
        payload.CopyTo(plain, 1);

        await _sendLock.WaitAsync(ct);
        try
        {
            byte[] sealedFrame = _sender.Seal(plain);
            await _transport.SendAsync(sealedFrame, ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }
```

E no `Dispose`, liberar o lock também:

```csharp
    public void Dispose()
    {
        _sender.Dispose();
        _receiver.Dispose();
        _sendLock.Dispose();
    }
```

> `SendAsync` deixa de ser uma expressão e passa a `async Task` — confirme que a assinatura é `public async Task SendAsync(...)`.

- [ ] **Step 4: Rodar para PASSAR**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter EncryptedChannel`
Expected: todos passam de forma estável (rode 2–3 vezes para confiar).

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Crypto/EncryptedChannel.cs tests/RemoteAccess.Common.Tests/Crypto/EncryptedChannelTests.cs
git commit -m "fix(common): lock de envio no EncryptedChannel (evita reuso de nonce sob concorrencia)"
```

---

## Task 2: Common — `RelayConfig`

**Files:**
- Create: `src/RemoteAccess.Common/Relay/RelayConfig.cs`
- Create: `tests/RemoteAccess.Common.Tests/Relay/RelayConfigTests.cs`

- [ ] **Step 1: Teste primeiro**

`tests/RemoteAccess.Common.Tests/Relay/RelayConfigTests.cs`:

```csharp
using RemoteAccess.Common.Relay;

namespace RemoteAccess.Common.Tests.Relay;

public class RelayConfigTests
{
    [Fact]
    public void Load_Reads_RelayUrl_From_Json()
    {
        var path = Path.Combine(Path.GetTempPath(), $"relay-{Guid.NewGuid():N}.json");
        File.WriteAllText(path, """{ "relayUrl": "wss://relay.exemplo.com:443/ws" }""");
        try
        {
            var cfg = RelayConfig.Load(path);
            Assert.Equal("wss://relay.exemplo.com:443/ws", cfg.RelayUrl);
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void Load_Missing_File_Throws_FileNotFound()
    {
        var path = Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json");
        Assert.Throws<FileNotFoundException>(() => RelayConfig.Load(path));
    }
}
```

- [ ] **Step 2: Rodar para FALHAR**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter RelayConfig`

- [ ] **Step 3: Implementar**

`src/RemoteAccess.Common/Relay/RelayConfig.cs`:

```csharp
using System.Text.Json;
using System.Text.Json.Serialization;

namespace RemoteAccess.Common.Relay;

/// <summary>Configuração lida de um <c>relay.json</c> ao lado do executável.</summary>
public sealed class RelayConfig
{
    [JsonPropertyName("relayUrl")]
    public string RelayUrl { get; set; } = "";

    /// <summary>Caminho padrão: relay.json no diretório do executável.</summary>
    public static string DefaultPath => Path.Combine(AppContext.BaseDirectory, "relay.json");

    public static RelayConfig Load(string? path = null)
    {
        path ??= DefaultPath;
        if (!File.Exists(path))
            throw new FileNotFoundException($"Arquivo de configuração do relay não encontrado: {path}", path);

        var json = File.ReadAllText(path);
        var cfg = JsonSerializer.Deserialize<RelayConfig>(json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        return cfg ?? new RelayConfig();
    }
}
```

- [ ] **Step 4: Rodar para PASSAR**

Run: `dotnet test tests/RemoteAccess.Common.Tests/RemoteAccess.Common.Tests.csproj --filter RelayConfig`
Expected: 2 passam.

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Common/Relay/RelayConfig.cs tests/RemoteAccess.Common.Tests/Relay/RelayConfigTests.cs
git commit -m "feat(common): RelayConfig (le relay.json ao lado do exe)"
```

---

## Task 3: Common — `RelayDialer` + `RelaySessionResult`

**Files:**
- Create: `src/RemoteAccess.Common/Relay/RelaySessionResult.cs`
- Create: `src/RemoteAccess.Common/Relay/RelayDialer.cs`

Sem teste de unidade (disca `ClientWebSocket` real → coberto na integração, Plano 4). É orquestração fina de peças já testadas (`PairingClient`, `SessionHandshake`, `EncryptedChannel`).

- [ ] **Step 1: `RelaySessionResult`**

`src/RemoteAccess.Common/Relay/RelaySessionResult.cs`:

```csharp
using RemoteAccess.Common.Net;

namespace RemoteAccess.Common.Relay;

/// <summary>Resultado de um pareamento+handshake: canal cifrado pronto + SAS + código.</summary>
public sealed class RelaySessionResult : IDisposable
{
    private readonly IDisposable _transport;

    public IMessageChannel Channel { get; }
    public string Sas { get; }
    public string Code { get; }

    public RelaySessionResult(IMessageChannel channel, IDisposable transport, string sas, string code)
    {
        Channel = channel;
        _transport = transport;
        Sas = sas;
        Code = code;
    }

    public void Dispose()
    {
        (Channel as IDisposable)?.Dispose();
        _transport.Dispose();
    }
}
```

- [ ] **Step 2: `RelayDialer`**

`src/RemoteAccess.Common/Relay/RelayDialer.cs`:

```csharp
using System.Net.WebSockets;
using RemoteAccess.Common.Crypto;

namespace RemoteAccess.Common.Relay;

/// <summary>Disca o relay por WebSocket, pareia e faz o handshake E2E.</summary>
public static class RelayDialer
{
    /// <summary>
    /// Host: conecta, registra (o relay devolve o código), chama <paramref name="onCodeAssigned"/>
    /// com o código, aguarda o viewer parear e faz o handshake. Devolve o canal cifrado + SAS.
    /// </summary>
    public static async Task<RelaySessionResult> RegisterAndHandshakeAsync(
        Uri relayUri, Action<string> onCodeAssigned, CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        WebSocketFrameTransport? transport = null;
        try
        {
            await ws.ConnectAsync(relayUri, ct);
            transport = new WebSocketFrameTransport(ws);

            string code = await PairingClient.RegisterAsync(transport, ct);
            onCodeAssigned(code);

            await PairingClient.WaitPairedAsync(transport, ct);
            var hs = await SessionHandshake.PerformAsync(transport, isHost: true, code, ct);

            var channel = new EncryptedChannel(transport, hs.SendKey, hs.RecvKey);
            return new RelaySessionResult(channel, transport, hs.Sas, code);
        }
        catch
        {
            transport?.Dispose();
            ws.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Viewer: conecta, entra com o <paramref name="code"/>, faz o handshake. Devolve canal + SAS.
    /// </summary>
    public static async Task<RelaySessionResult> JoinAndHandshakeAsync(
        Uri relayUri, string code, CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        WebSocketFrameTransport? transport = null;
        try
        {
            await ws.ConnectAsync(relayUri, ct);
            transport = new WebSocketFrameTransport(ws);

            await PairingClient.JoinAsync(transport, code, ct);
            var hs = await SessionHandshake.PerformAsync(transport, isHost: false, code, ct);

            var channel = new EncryptedChannel(transport, hs.SendKey, hs.RecvKey);
            return new RelaySessionResult(channel, transport, hs.Sas, code);
        }
        catch
        {
            transport?.Dispose();
            ws.Dispose();
            throw;
        }
    }
}
```

> Nota: `WebSocketFrameTransport.Dispose()` já dispõe o `WebSocket`; o `catch` dispõe ambos defensivamente caso o transporte não tenha sido criado.

- [ ] **Step 3: Build**

Run: `dotnet build src/RemoteAccess.Common/RemoteAccess.Common.csproj`
Expected: build OK.

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Common/Relay/RelaySessionResult.cs src/RemoteAccess.Common/Relay/RelayDialer.cs
git commit -m "feat(common): RelayDialer (disca wss, pareia, handshake) + RelaySessionResult"
```

---

## Task 4: Host — `HostConnection` sobre `IMessageChannel`

**Files:**
- Modify: `src/RemoteAccess.Host/Net/HostConnection.cs`
- Check/Modify: `tests/RemoteAccess.Host.Tests/*` (qualquer teste que construa `HostConnection` com a assinatura antiga)

Remove TcpListener/Auth/porta/senha; a sessão roda sobre um `IMessageChannel` já cifrado.

- [ ] **Step 1: Verificar testes existentes**

Run: `grep -rn "new HostConnection" tests/` (ou Grep). Se algum teste construir `HostConnection(port, password, ...)`, ele precisará ser atualizado/removido no Step 4 — anote quais.

- [ ] **Step 2: Reescrever `HostConnection`**

Substituir `src/RemoteAccess.Host/Net/HostConnection.cs` por:

```csharp
using System.IO;
using System.Runtime.Versioning;
using RemoteAccess.Common;
using RemoteAccess.Common.ClipboardSync;
using RemoteAccess.Common.Files;
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;
using RemoteAccess.Host.Capture;
using RemoteAccess.Host.Input;

namespace RemoteAccess.Host.Net;

/// <summary>Roda a sessão do Host sobre um canal já conectado e cifrado.</summary>
[SupportedOSPlatform("windows")]
public sealed class HostConnection
{
    private readonly string _downloadDir;
    private readonly int _tileSize;
    private readonly int _quality;
    private readonly int _targetFps;
    private readonly TimeSpan _readTimeout;
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(3);

    public HostConnection(string downloadDir,
        int tileSize = 256, int quality = 75, int targetFps = 15, TimeSpan? readTimeout = null)
    {
        _downloadDir = downloadDir;
        _tileSize = tileSize;
        _quality = quality;
        _targetFps = targetFps;
        _readTimeout = readTimeout ?? TimeSpan.FromSeconds(10);
    }

    public event Action<string>? StatusChanged;

    /// <summary>Envia ScreenInfo e roda os loops de envio/recepção até o fim da sessão.</summary>
    public async Task RunSessionAsync(IMessageChannel channel, CancellationToken ct)
    {
        try
        {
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

            StatusChanged?.Invoke("Sessão encerrada.");
        }
        catch (OperationCanceledException) { }
        catch (IOException)
        {
            StatusChanged?.Invoke("Conexão encerrada.");
        }
    }

    private async Task SendLoopAsync(IMessageChannel channel, IScreenCapturer capturer, CancellationToken ct)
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

                if (DateTime.UtcNow - lastHeartbeat > HeartbeatInterval)
                {
                    await channel.SendAsync(new HeartbeatMessage(), ct);
                    lastHeartbeat = DateTime.UtcNow;
                }

                await Task.Delay(frameDelay, ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
    }

    private async Task ReceiveLoopAsync(IMessageChannel channel, InputInjector injector,
        ClipboardSyncService clipboard, FileReceiver receiver, CancellationTokenSource sessionCts)
    {
        var ct = sessionCts.Token;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                IMessage? msg;
                using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    readCts.CancelAfter(_readTimeout);
                    try
                    {
                        msg = await channel.ReceiveAsync(readCts.Token);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        StatusChanged?.Invoke("Conexão perdida (sem resposta).");
                        break;
                    }
                }

                if (msg is null) break;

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
        catch (Exception)
        {
            StatusChanged?.Invoke("Erro de protocolo. Sessão encerrada.");
        }
        finally { sessionCts.Cancel(); }
    }
}
```

> Confira os `using` reais do arquivo original (namespaces de `GdiScreenCapturer`, `InputInjector`, `FrameStreamer`, `WpfClipboardAccess`, `ClipboardSyncService`, `FileReceiver`) e mantenha exatamente os mesmos — só foram adicionados aqui como referência; ajuste se diferirem.

- [ ] **Step 3: Build do Host**

Run: `dotnet build src/RemoteAccess.Host/RemoteAccess.Host.csproj`
Expected: vai FALHAR em `MainWindow.xaml.cs` (ainda usa a assinatura antiga) — isso é esperado e será corrigido na Task 5. Confirme que `HostConnection.cs` em si não tem erros (os erros restantes devem ser só em MainWindow).

- [ ] **Step 4: Corrigir testes que usem a assinatura antiga**

Se o Step 1 achou testes construindo `HostConnection(port, password, ...)`, atualize-os para a nova assinatura `HostConnection(downloadDir, ...)` ou remova os que testavam o caminho TCP/Auth (que saiu da classe). Rode `dotnet test tests/RemoteAccess.Host.Tests/RemoteAccess.Host.Tests.csproj` — deve compilar e passar. (Se não havia tais testes, nada a fazer.)

- [ ] **Step 5: Commit**

```bash
git add src/RemoteAccess.Host/Net/HostConnection.cs tests/RemoteAccess.Host.Tests
git commit -m "refactor(host): HostConnection roda sessao sobre IMessageChannel (sem TCP/Auth)"
```

---

## Task 5: Host — `SasWindow` + fluxo relay no `MainWindow`

**Files:**
- Create: `src/RemoteAccess.Host/SasWindow.xaml`
- Create: `src/RemoteAccess.Host/SasWindow.xaml.cs`
- Modify: `src/RemoteAccess.Host/MainWindow.xaml`
- Modify: `src/RemoteAccess.Host/MainWindow.xaml.cs`

- [ ] **Step 1: `SasWindow.xaml`**

`src/RemoteAccess.Host/SasWindow.xaml`:

```xaml
<Window x:Class="RemoteAccess.Host.SasWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Confirmação de segurança" Height="240" Width="380"
        WindowStartupLocation="CenterScreen" ResizeMode="NoResize">
    <StackPanel Margin="20">
        <TextBlock TextWrapping="Wrap"
                   Text="Confirme com o analista, por voz, que o código de segurança abaixo é IDÊNTICO nas duas telas. Se for diferente, cancele — pode haver interceptação."/>
        <TextBlock x:Name="SasText" FontSize="34" FontWeight="Bold" HorizontalAlignment="Center" Margin="0,16"/>
        <StackPanel Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,10,0,0">
            <Button x:Name="CancelButton" Content="Cancelar" Width="90" Height="30" Margin="0,0,10,0" Click="OnCancel"/>
            <Button x:Name="ConfirmButton" Content="Os códigos batem" Width="150" Height="30" Click="OnConfirm" IsDefault="True"/>
        </StackPanel>
    </StackPanel>
</Window>
```

- [ ] **Step 2: `SasWindow.xaml.cs`**

`src/RemoteAccess.Host/SasWindow.xaml.cs`:

```csharp
using System.Windows;

namespace RemoteAccess.Host;

public partial class SasWindow : Window
{
    public SasWindow(string sas)
    {
        InitializeComponent();
        SasText.Text = sas;
    }

    private void OnConfirm(object sender, RoutedEventArgs e) { DialogResult = true; }
    private void OnCancel(object sender, RoutedEventArgs e) { DialogResult = false; }
}
```

- [ ] **Step 3: `MainWindow.xaml`** (remove lista de IPs; mostra código + status)

`src/RemoteAccess.Host/MainWindow.xaml`:

```xaml
<Window x:Class="RemoteAccess.Host.MainWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Acesso Remoto — Host" Height="260" Width="420"
        WindowStartupLocation="CenterScreen">
    <Grid Margin="20">
        <Grid.RowDefinitions>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="Auto"/>
            <RowDefinition Height="*"/>
            <RowDefinition Height="Auto"/>
        </Grid.RowDefinitions>

        <TextBlock Grid.Row="0" Text="Passe esta senha ao seu suporte:" FontWeight="Bold" Margin="0,0,0,10"/>

        <StackPanel Grid.Row="1" Orientation="Horizontal" Margin="0,0,0,10">
            <TextBlock Text="Senha da sessão: " VerticalAlignment="Center"/>
            <TextBlock x:Name="PasswordText" FontSize="26" FontWeight="Bold"/>
        </StackPanel>

        <TextBlock Grid.Row="2" TextWrapping="Wrap" Foreground="#666"
                   Text="Mantenha esta janela aberta durante o atendimento."/>

        <TextBlock Grid.Row="4" x:Name="StatusText" Foreground="Gray"/>
    </Grid>
</Window>
```

- [ ] **Step 4: `MainWindow.xaml.cs`** (fluxo relay)

`src/RemoteAccess.Host/MainWindow.xaml.cs`:

```csharp
using System.IO;
using System.Windows;
using RemoteAccess.Common.Relay;
using RemoteAccess.Host.Net;

namespace RemoteAccess.Host;

public partial class MainWindow : Window
{
    private readonly CancellationTokenSource _cts = new();

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += (_, _) => _cts.Cancel();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        Uri relayUri;
        try
        {
            relayUri = new Uri(RelayConfig.Load().RelayUrl);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Configuração do relay inválida (relay.json): {ex.Message}";
            return;
        }

        string downloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AcessoRemoto");
        var connection = new HostConnection(downloads);
        connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);

        while (!_cts.IsCancellationRequested)
        {
            RelaySessionResult? session = null;
            try
            {
                PasswordText.Text = "—";
                StatusText.Text = "Conectando ao relay...";

                session = await RelayDialer.RegisterAndHandshakeAsync(
                    relayUri,
                    code => Dispatcher.Invoke(() =>
                    {
                        PasswordText.Text = code;
                        StatusText.Text = "Aguardando o analista entrar...";
                    }),
                    _cts.Token);

                // Confirmação de SAS (modal).
                bool confirmed = new SasWindow(session.Sas) { Owner = this }.ShowDialog() == true;
                if (!confirmed)
                {
                    StatusText.Text = "Conexão cancelada (códigos não conferem).";
                    session.Dispose();
                    continue; // novo código / nova tentativa
                }

                await connection.RunSessionAsync(session.Channel, _cts.Token);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() => StatusText.Text = $"Falha: {ex.Message}");
                await Task.Delay(TimeSpan.FromSeconds(2), _cts.Token).ContinueWith(_ => { });
            }
            finally
            {
                session?.Dispose();
            }
        }
    }
}
```

- [ ] **Step 5: Build do Host**

Run: `dotnet build src/RemoteAccess.Host/RemoteAccess.Host.csproj`
Expected: build OK (0 erros). Se faltar algum `using` (ex.: `System.Threading`/`System.Threading.Tasks`), adicione.

- [ ] **Step 6: Commit**

```bash
git add src/RemoteAccess.Host/SasWindow.xaml src/RemoteAccess.Host/SasWindow.xaml.cs src/RemoteAccess.Host/MainWindow.xaml src/RemoteAccess.Host/MainWindow.xaml.cs
git commit -m "feat(host): fluxo relay (registra, exibe codigo, confirma SAS) + SasWindow"
```

---

## Task 6: Viewer — `ViewerConnection` sobre `IMessageChannel`

**Files:**
- Modify: `src/RemoteAccess.Viewer/Net/ViewerConnection.cs`
- Check/Modify: `tests/RemoteAccess.Viewer.Tests/*` (qualquer teste que construa `ViewerConnection` com a assinatura antiga)

- [ ] **Step 1: Verificar testes existentes**

Use Grep: `new ViewerConnection` em `tests/`. Anote os que usam `ViewerConnection(host, port, password, downloads)` para corrigir no Step 4.

- [ ] **Step 2: Reescrever `ViewerConnection`**

Substituir `src/RemoteAccess.Viewer/Net/ViewerConnection.cs` por (preservando o comportamento dos loops; só muda a obtenção do canal):

```csharp
using System.IO;
using System.Runtime.Versioning;
using RemoteAccess.Common;
using RemoteAccess.Common.Files;
using RemoteAccess.Common.Messages;
using RemoteAccess.Common.Net;
using RemoteAccess.Viewer.ClipboardSync;
using RemoteAccess.Viewer.Rendering;

namespace RemoteAccess.Viewer.Net;

/// <summary>Roda a sessão do Viewer sobre um canal já conectado e cifrado.</summary>
[SupportedOSPlatform("windows")]
public sealed class ViewerConnection : IDisposable
{
    private readonly IMessageChannel _channel;
    private readonly IDisposable? _ownedTransport;
    private readonly string _downloadDir;

    private ClipboardSync.ClipboardSyncService? _clipboard;
    private FileReceiver? _receiver;

    /// <param name="channel">Canal já conectado e cifrado.</param>
    /// <param name="ownedTransport">Recurso (transporte/sessão) a dispor junto com esta conexão.</param>
    public ViewerConnection(IMessageChannel channel, IDisposable? ownedTransport, string downloadDir)
    {
        _channel = channel;
        _ownedTransport = ownedTransport;
        _downloadDir = downloadDir;
    }

    public FrameBuffer? Frame { get; private set; }

    public event Action? FrameUpdated;
    public event Action<string>? StatusChanged;
    public event Action? Disconnected;

    /// <summary>Recebe o ScreenInfo inicial e prepara buffers. (Pareamento/handshake já feitos.)</summary>
    public async Task<bool> InitializeAsync(CancellationToken ct)
    {
        var info = await _channel.ReceiveAsync(ct);
        if (info is not ScreenInfoMessage screen)
        {
            StatusChanged?.Invoke("Resposta inesperada do host.");
            return false;
        }

        Frame = new FrameBuffer(screen.Width, screen.Height);
        _clipboard = new ClipboardSync.ClipboardSyncService(new WpfClipboardAccess());
        _receiver = new FileReceiver(_downloadDir);
        StatusChanged?.Invoke("Conectado.");
        return true;
    }

    public async Task ReceiveLoopAsync(CancellationToken ct)
    {
        var watchdog = new HeartbeatWatchdog();
        watchdog.Touch(DateTime.UtcNow);
        var checkInterval = TimeSpan.FromSeconds(4);
        var staleTimeout = TimeSpan.FromSeconds(10);
        try
        {
            while (!ct.IsCancellationRequested)
            {
                IMessage? msg;
                using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    readCts.CancelAfter(checkInterval);
                    try
                    {
                        msg = await _channel.ReceiveAsync(readCts.Token);
                    }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                    {
                        if (watchdog.IsStale(DateTime.UtcNow, staleTimeout))
                        {
                            StatusChanged?.Invoke("Conexão perdida (host sem resposta).");
                            break;
                        }
                        continue;
                    }
                }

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
        catch (Exception)
        {
            StatusChanged?.Invoke("Erro de protocolo. Sessão encerrada.");
        }
        finally { Disconnected?.Invoke(); }
    }

    public Task SendMouseAsync(MouseInputMessage msg) => _channel.SendAsync(msg);
    public Task SendKeyAsync(KeyInputMessage msg) => _channel.SendAsync(msg);

    public async Task HeartbeatLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
                await _channel.SendAsync(new HeartbeatMessage(), ct);
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
    }

    public async Task OnLocalClipboardChangedAsync()
    {
        var msg = _clipboard!.OnLocalClipboardChanged();
        if (msg is not null)
            await _channel.SendAsync(msg);
    }

    public async Task SendFileAsync(string path)
    {
        foreach (var msg in new FileSender().BuildMessages(path))
            await _channel.SendAsync(msg);
    }

    public void Dispose() => _ownedTransport?.Dispose();
}
```

> Confira os namespaces reais de `WpfClipboardAccess`, `ClipboardSyncService`, `FrameBuffer`, `JpegDecoder`, `HeartbeatWatchdog`, `FileReceiver`, `FileSender` no projeto Viewer/Common e ajuste os `using` para baterem com o arquivo original.

- [ ] **Step 3: Corrigir testes da assinatura antiga**

Atualize/remova testes do Step 1 que usavam `ViewerConnection(host, port, password, ...)` ou que dependiam de `ConnectAsync`. Rode `dotnet test tests/RemoteAccess.Viewer.Tests/RemoteAccess.Viewer.Tests.csproj` — deve compilar e passar.

- [ ] **Step 4: Commit**

```bash
git add src/RemoteAccess.Viewer/Net/ViewerConnection.cs tests/RemoteAccess.Viewer.Tests
git commit -m "refactor(viewer): ViewerConnection roda sessao sobre IMessageChannel (sem TCP/Auth)"
```

---

## Task 7: Viewer — `ConnectWindow` (código + config), `SasWindow`, wire para `RemoteWindow`

**Files:**
- Create: `src/RemoteAccess.Viewer/SasWindow.xaml`
- Create: `src/RemoteAccess.Viewer/SasWindow.xaml.cs`
- Modify: `src/RemoteAccess.Viewer/ConnectWindow.xaml`
- Modify: `src/RemoteAccess.Viewer/ConnectWindow.xaml.cs`
- Modify: `src/RemoteAccess.Viewer/RemoteWindow.xaml.cs`

- [ ] **Step 1: `SasWindow`** (idêntico ao do Host, namespace do Viewer)

`src/RemoteAccess.Viewer/SasWindow.xaml`:

```xaml
<Window x:Class="RemoteAccess.Viewer.SasWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Confirmação de segurança" Height="240" Width="380"
        WindowStartupLocation="CenterScreen" ResizeMode="NoResize">
    <StackPanel Margin="20">
        <TextBlock TextWrapping="Wrap"
                   Text="Confirme com o cliente, por voz, que o código de segurança abaixo é IDÊNTICO nas duas telas. Se for diferente, cancele — pode haver interceptação."/>
        <TextBlock x:Name="SasText" FontSize="34" FontWeight="Bold" HorizontalAlignment="Center" Margin="0,16"/>
        <StackPanel Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,10,0,0">
            <Button x:Name="CancelButton" Content="Cancelar" Width="90" Height="30" Margin="0,0,10,0" Click="OnCancel"/>
            <Button x:Name="ConfirmButton" Content="Os códigos batem" Width="150" Height="30" Click="OnConfirm" IsDefault="True"/>
        </StackPanel>
    </StackPanel>
</Window>
```

`src/RemoteAccess.Viewer/SasWindow.xaml.cs`:

```csharp
using System.Windows;

namespace RemoteAccess.Viewer;

public partial class SasWindow : Window
{
    public SasWindow(string sas)
    {
        InitializeComponent();
        SasText.Text = sas;
    }

    private void OnConfirm(object sender, RoutedEventArgs e) { DialogResult = true; }
    private void OnCancel(object sender, RoutedEventArgs e) { DialogResult = false; }
}
```

- [ ] **Step 2: `ConnectWindow.xaml`** (código da sessão; sem IP/senha)

`src/RemoteAccess.Viewer/ConnectWindow.xaml`:

```xaml
<Window x:Class="RemoteAccess.Viewer.ConnectWindow"
        xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
        Title="Acesso Remoto — Conectar" Height="220" Width="360"
        WindowStartupLocation="CenterScreen">
    <StackPanel Margin="20">
        <TextBlock Text="Senha da sessão (6 dígitos):"/>
        <TextBox x:Name="CodeBox" Margin="0,2,0,10" FontSize="18" MaxLength="6"/>
        <Button x:Name="ConnectButton" Content="Conectar" Height="32" Click="OnConnectClick"/>
        <TextBlock x:Name="StatusText" Foreground="Gray" Margin="0,10,0,0" TextWrapping="Wrap"/>
    </StackPanel>
</Window>
```

- [ ] **Step 3: `ConnectWindow.xaml.cs`** (disca relay, handshake, SAS, abre RemoteWindow)

`src/RemoteAccess.Viewer/ConnectWindow.xaml.cs`:

```csharp
using System.IO;
using System.Windows;
using RemoteAccess.Common.Relay;
using RemoteAccess.Viewer.Net;

namespace RemoteAccess.Viewer;

public partial class ConnectWindow : Window
{
    public ConnectWindow() => InitializeComponent();

    private async void OnConnectClick(object sender, RoutedEventArgs e)
    {
        ConnectButton.IsEnabled = false;
        StatusText.Text = "Conectando ao relay...";

        Uri relayUri;
        try
        {
            relayUri = new Uri(RelayConfig.Load().RelayUrl);
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Configuração do relay inválida (relay.json): {ex.Message}";
            ConnectButton.IsEnabled = true;
            return;
        }

        string code = CodeBox.Text.Trim();
        string downloads = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AcessoRemoto");

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        RelaySessionResult? session = null;
        try
        {
            session = await RelayDialer.JoinAndHandshakeAsync(relayUri, code, cts.Token);

            bool confirmed = new SasWindow(session.Sas) { Owner = this }.ShowDialog() == true;
            if (!confirmed)
            {
                StatusText.Text = "Conexão cancelada (códigos não conferem).";
                session.Dispose();
                ConnectButton.IsEnabled = true;
                return;
            }

            var connection = new ViewerConnection(session.Channel, session, downloads);
            connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);

            if (await connection.InitializeAsync(cts.Token))
            {
                var remote = new RemoteWindow(connection); // assume a posse da conexão
                remote.Show();
                Close();
                return;
            }

            connection.Dispose(); // ScreenInfo inesperado
        }
        catch (PairingException ex)
        {
            session?.Dispose();
            StatusText.Text = $"Não foi possível entrar: {ex.Message}";
        }
        catch (OperationCanceledException)
        {
            session?.Dispose();
            StatusText.Text = "Tempo de conexão esgotado.";
        }
        catch (Exception ex)
        {
            session?.Dispose();
            StatusText.Text = $"Falha ao conectar: {ex.Message}";
        }
        finally { cts.Dispose(); }

        ConnectButton.IsEnabled = true;
    }
}
```

> `ViewerConnection(session.Channel, session, downloads)`: a própria `session` (IDisposable) é passada como `ownedTransport`, então `connection.Dispose()` fecha canal + WebSocket. Por isso, no caminho de sucesso, **não** dispomos `session` aqui (a posse vai para `connection`/`RemoteWindow`).

- [ ] **Step 4: `RemoteWindow.xaml.cs`** — dispor a conexão ao fechar

Localize o campo `_connection` e o handler de fechamento/`_cts`. Garanta que, ao fechar a janela, a conexão seja disposta. Se houver um `OnClosed`/`Closed`, adicione `_connection.Dispose();` após cancelar o `_cts`. Se não houver, adicione no construtor:

```csharp
        Closed += (_, _) =>
        {
            _cts.Cancel();
            _connection.Dispose();
        };
```

(Confirme que `_cts` já é cancelado em algum lugar; não duplique o cancel. O objetivo é apenas garantir o `Dispose()` da conexão, que agora fecha o WebSocket do relay.)

- [ ] **Step 5: Build do Viewer**

Run: `dotnet build src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj`
Expected: build OK, 0 erros.

- [ ] **Step 6: Commit**

```bash
git add src/RemoteAccess.Viewer/SasWindow.xaml src/RemoteAccess.Viewer/SasWindow.xaml.cs src/RemoteAccess.Viewer/ConnectWindow.xaml src/RemoteAccess.Viewer/ConnectWindow.xaml.cs src/RemoteAccess.Viewer/RemoteWindow.xaml.cs
git commit -m "feat(viewer): conectar por codigo via relay + confirmacao de SAS"
```

---

## Task 8: Suite verde + build Release + publish dos exes + `relay.json` exemplo

- [ ] **Step 1: Suite inteira**

Run: `dotnet test`
Expected: todos passam (Common agora inclui RelayConfig + concurrent-send; Host/Viewer ajustados).

- [ ] **Step 2: Build Release**

Run: `dotnet build -c Release`
Expected: 0 erros.

- [ ] **Step 3: Publish dos executáveis (self-contained, single-file)**

```
dotnet publish src/RemoteAccess.Host/RemoteAccess.Host.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish/Host
dotnet publish src/RemoteAccess.Viewer/RemoteAccess.Viewer.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -o publish/Viewer
```
Expected: gera `RemoteAccess.Host.exe` e `RemoteAccess.Viewer.exe`.

- [ ] **Step 4: Criar `relay.json` exemplo ao lado de cada exe**

Criar `publish/Host/relay.json` e `publish/Viewer/relay.json` com:

```json
{
  "relayUrl": "wss://relay.SEUDOMINIO.com:443/ws"
}
```

- [ ] **Step 5: Commit (sem a pasta publish)**

```bash
git add -A
git commit -m "test(relay-v2 integracao): suite verde + Release; exes publicados com relay.json exemplo"
```

> `publish/` está fora do versionamento; o commit acima cobre apenas eventuais ajustes de código/teste. Não force a inclusão de binários.

---

## Notas para o implementador

- **Concorrência (Task 1) é pré-requisito:** o Viewer envia de várias threads; sem o lock no `EncryptedChannel`, o AES-GCM reusaria nonce. Faça a Task 1 antes das pontas.
- **Pareamento dita o código:** o relay **atribui** o código de 6 dígitos; o Host só o exibe (não gera mais localmente). O `RelayDialer.RegisterAndHandshakeAsync` chama `onCodeAssigned` assim que o relay responde `Registered`, antes de o viewer parear — é quando o Host mostra a senha.
- **SAS nos dois lados:** cada ponta abre uma `SasWindow` modal; só prossegue com "Os códigos batem". Cancelar aborta a sessão (Host volta a registrar com novo código; Viewer volta ao ConnectWindow).
- **Posse de recursos:** `RelaySessionResult` é IDisposable (fecha `EncryptedChannel` + `WebSocketFrameTransport`). No Host, o `MainWindow` dispõe a sessão ao fim de cada laço. No Viewer, a posse passa para a `ViewerConnection` (via `ownedTransport`), disposta quando a `RemoteWindow` fecha.
- **Código legado mantido:** `MessageChannel`/`AuthHandshake` e os testes de loopback TCP do MVP continuam válidos no Common e seguem verdes; só as pontas migraram para o relay.
- **TLS:** o `relay.json` aponta para `wss://...:443/ws`; o handshake TLS é do `ClientWebSocket` contra o relay (terminação TLS no deploy — reverse proxy/Kestrel). Em testes locais sem TLS, usar `ws://host:porta/ws`.
- **Não automatizável (checklist manual):** sessão real ponta-a-ponta via relay (tela/mouse/teclado/clipboard/arquivos), confirmação de SAS, reconexão após queda. O Plano 4 cobre o caminho de pareamento+handshake+mensagem cifrada com WebSocket real e relay em memória.
