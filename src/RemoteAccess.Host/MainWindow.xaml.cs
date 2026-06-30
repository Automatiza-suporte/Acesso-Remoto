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

                bool confirmed = new SasWindow(session.Sas) { Owner = this }.ShowDialog() == true;
                if (!confirmed)
                {
                    StatusText.Text = "Conexão cancelada (códigos não conferem).";
                    session.Dispose();
                    continue;
                }

                await connection.RunSessionAsync(session.Channel, _cts.Token);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                Dispatcher.Invoke(() => StatusText.Text = $"Falha: {ex.Message}");
                try { await Task.Delay(TimeSpan.FromSeconds(2), _cts.Token); } catch (OperationCanceledException) { break; }
            }
            finally
            {
                session?.Dispose();
            }
        }
    }
}
