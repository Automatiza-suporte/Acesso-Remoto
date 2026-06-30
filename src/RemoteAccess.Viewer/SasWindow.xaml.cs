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
