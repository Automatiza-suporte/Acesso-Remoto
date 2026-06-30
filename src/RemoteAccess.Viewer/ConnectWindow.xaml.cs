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
                var remote = new RemoteWindow(connection);
                remote.Show();
                Close();
                return;
            }

            connection.Dispose();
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
