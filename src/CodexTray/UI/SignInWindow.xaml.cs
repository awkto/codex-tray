using System.Windows;
using CodexTray.Services;
namespace CodexTray.UI;
public partial class SignInWindow : Window
{
    private readonly AuthService _auth;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _scan;
    private bool _connecting;
    public SignInWindow(AuthService auth)
    {
        InitializeComponent();
        _auth = auth;
        Loaded += async (_, _) => await ScanAsync();
        Closed += (_, _) => { _lifetime.Cancel(); _scan?.Cancel(); };
    }
    private async Task ScanAsync()
    {
        _scan?.Cancel();
        using var scan = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _scan = scan;
        ScanButton.IsEnabled = ConnectButton.IsEnabled = false;
        AccountPaths.ItemsSource = null;
        try
        {
            var found = await Task.Run(() => _auth.DiscoverAsync(
                text => Dispatcher.Invoke(() => ScanText.Text = text), scan.Token));
            if (_connecting) return;
            AccountPaths.ItemsSource = found;
            if (found.Count > 0) AccountPaths.SelectedIndex = 0;
            ConnectButton.IsEnabled = found.Count > 0;
            ScanText.Text = found.Count > 0 ? $"Found {found.Count} account source(s). Select one and connect."
                : "No signed-in accounts found. Sign in above, or sign in to Codex in WSL and scan again.";
        }
        catch (OperationCanceledException) { }
        catch { ScanText.Text = "Discovery failed. You can still sign in above or try scanning again."; }
        finally { _scan = null; ScanButton.IsEnabled = !_connecting; }
    }
    private async void Scan_Click(object sender, RoutedEventArgs e) => await ScanAsync();
    private async void Browser_Click(object sender, RoutedEventArgs e) =>
        await ConnectAsync(ct => _auth.SignInWithBrowserAsync(ct));
    private async void Connect_Click(object sender, RoutedEventArgs e)
    {
        if (AccountPaths.SelectedItem is AccountSource source)
            await ConnectAsync(ct => _auth.ConnectAsync(source, ct));
    }
    private async Task ConnectAsync(Func<CancellationToken, Task> connect)
    {
        _connecting = true;
        _scan?.Cancel();
        BrowserButton.IsEnabled = ConnectButton.IsEnabled = ScanButton.IsEnabled = false;
        StatusText.Text = "Connecting… Complete the browser sign-in if prompted.";
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        timeout.CancelAfter(TimeSpan.FromMinutes(5));
        try { await connect(timeout.Token); Close(); }
        catch (OperationCanceledException) { StatusText.Text = "Connection cancelled or timed out. Please try again."; }
        catch (Exception ex) { StatusText.Text = ex.Message; }
        finally
        {
            _connecting = false;
            BrowserButton.IsEnabled = ScanButton.IsEnabled = true;
            ConnectButton.IsEnabled = AccountPaths.SelectedItem is not null;
        }
    }
}
