using System.Windows;
using RemoteAccess.Host.Net;
using RemoteAccess.Host.Session;

namespace RemoteAccess.Host;

public partial class MainWindow : Window
{
    private const int Port = 7890;
    private readonly CancellationTokenSource _cts = new();

    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += (_, _) => _cts.Cancel();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        foreach (var addr in LocalAddresses.GetDisplayable())
            AddressList.Items.Add($"{addr}:{Port}");

        string password = SessionPassword.Generate(6);
        PasswordText.Text = password;

        string downloads = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AcessoRemoto");

        var connection = new HostConnection(Port, password, downloads);
        connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);

        try
        {
            // Loop so a new session can start after one ends, with a fresh password.
            while (!_cts.IsCancellationRequested)
            {
                await connection.RunAsync(_cts.Token);
                if (_cts.IsCancellationRequested) break;

                string next = SessionPassword.Generate(6);
                PasswordText.Text = next;
                connection = new HostConnection(Port, next, downloads);
                connection.StatusChanged += s => Dispatcher.Invoke(() => StatusText.Text = s);
            }
        }
        catch (OperationCanceledException) { }
    }
}
