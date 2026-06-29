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

        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var connection = new ViewerConnection(host, port, PasswordBox.Password.Trim(), downloads);
        connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);

        try
        {
            if (await connection.ConnectAsync(cts.Token))
            {
                var remote = new RemoteWindow(connection); // ownership transferred to the window
                remote.Show();
                Close();
                return;
            }
            connection.Dispose(); // auth failure
        }
        catch (OperationCanceledException)
        {
            connection.Dispose();
            StatusText.Text = "Tempo de conexão esgotado.";
        }
        catch (Exception ex)
        {
            connection.Dispose();
            StatusText.Text = $"Falha ao conectar: {ex.Message}";
        }
        finally { cts.Dispose(); }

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
