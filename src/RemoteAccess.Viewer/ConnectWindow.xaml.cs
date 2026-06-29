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
