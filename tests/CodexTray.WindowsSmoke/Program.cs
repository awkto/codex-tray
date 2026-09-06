using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CodexTray;
using CodexTray.Models;
using CodexTray.Services;
using CodexTray.UI;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        // Construct and render real WPF controls without starting polling or browser auth.
        var app = new App();
        app.InitializeComponent();
        var settings = new SettingsService();
        var auth = new AuthService(settings);
        using var poller = new UsagePoller(new UsageClient(auth), auth, settings);
        using var http = new HttpClient();
        var updates = new UpdateChecker(http, settings);
        var snapshot = new UsageSnapshot { Limits = [
            new LimitEntry { Kind = "session", Percent = 24, ResetsAt = DateTimeOffset.Now.AddHours(3) },
            new LimitEntry { Kind = "weekly", Percent = 72, ResetsAt = DateTimeOffset.Now.AddDays(4) }
        ] };
        typeof(UsagePoller).GetProperty("Latest")!.SetValue(poller, snapshot);
        typeof(UsagePoller).GetProperty("State")!.SetValue(poller, PollerState.Ok);
        Render(new SignInWindow(auth), "connect");
        Render(new SettingsWindow(settings, auth, poller), "settings");
        var flyout = new FlyoutWindow(poller, settings, updates);
        flyout.RefreshContent();
        Render(flyout, "limits");
        Console.WriteLine("WPF connect/settings/limits windows rendered successfully.");
    }
    private static void Render(Window window, string name)
    {
        var content = (FrameworkElement)window.Content;
        var width = double.IsNaN(window.Width) ? 360 : window.Width;
        content.Measure(new Size(width, double.PositiveInfinity));
        var size = new Size(width, content.DesiredSize.Height);
        content.Arrange(new Rect(size));
        content.UpdateLayout();
        if (size.Height <= 0) throw new Exception("Empty " + name + " window.");
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        Directory.CreateDirectory("screenshots");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create("screenshots/" + name + ".png");
        encoder.Save(file);
    }
}
