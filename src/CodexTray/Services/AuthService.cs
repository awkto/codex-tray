using System.Diagnostics;
using System.IO;
using System.Text;
namespace CodexTray.Services;

public sealed class AuthService(SettingsService settings)
{
    public AccountSource? Source => settings.Current.Account;
    public bool IsSignedIn => Source is not null;
    public event Action? StateChanged;
    public void Initialize() { }
    public void SignOut()
    {
        settings.Current.Account = null;
        settings.Save();
        StateChanged?.Invoke();
    }
    public async Task ConnectAsync(AccountSource source, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        await using var connection = await CodexConnection.OpenAsync(source, timeout.Token);
        await RequireAccountAsync(connection, timeout.Token);
        Save(source);
    }
    public static async Task<string> RequireAccountAsync(CodexConnection connection, CancellationToken ct)
    {
        var result = await connection.CallAsync("account/read", new { refreshToken = false }, ct);
        var account = result.GetProperty("account");
        if (account.ValueKind == System.Text.Json.JsonValueKind.Null || account.GetProperty("type").GetString() != "chatgpt")
            throw new AuthException("Sign in with ChatGPT to see subscription limits. API keys do not provide these limits.");
        return account.TryGetProperty("email", out var email) ? email.GetString() ?? "ChatGPT account" : "ChatGPT account";
    }
    public async Task SignInWithBrowserAsync(CancellationToken ct)
    {
        var home = Path.Combine(SettingsService.ConfigDir, "codex");
        Directory.CreateDirectory(home);
        var source = new AccountSource { Label = "ChatGPT · codex-tray", Home = home };
        await using var connection = await CodexConnection.OpenAsync(source, ct);
        var login = await connection.CallAsync("account/login/start", new { type = "chatgpt" }, ct);
        var url = login.GetProperty("authUrl").GetString()!;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != "https" ||
            !(uri.Host == "auth.openai.com" || uri.Host == "chatgpt.com" || uri.Host.EndsWith(".openai.com")))
            throw new AuthException("Codex returned an unexpected sign-in address.");
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        await connection.WaitForLoginAsync(login.GetProperty("loginId").GetString()!, ct);
        await RequireAccountAsync(connection, ct);
        Save(source);
    }
    private void Save(AccountSource source)
    {
        settings.Current.Account = source;
        settings.Save();
        StateChanged?.Invoke();
    }
    public async Task<List<AccountSource>> DiscoverAsync(Action<string> status, CancellationToken ct)
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var candidates = new List<AccountSource> { new() { Label = "Windows", Home = Path.Combine(profile, ".codex") } };
        var custom = Environment.GetEnvironmentVariable("CODEX_HOME");
        if (!string.IsNullOrWhiteSpace(custom) && custom != candidates[0].Home)
            candidates.Add(new() { Label = "Windows · custom Codex home", Home = custom });
        var own = Path.Combine(SettingsService.ConfigDir, "codex");
        if (Directory.Exists(own)) candidates.Add(new() { Label = "codex-tray", Home = own });
        if (OperatingSystem.IsWindows())
        {
            status("Finding WSL distributions…");
            foreach (var distro in await ListDistrosAsync(ct))
            {
                candidates.Add(new() { Label = $"WSL · {distro}", Distro = distro });
                try
                {
                    var root = $@"\\wsl.localhost\{distro}\home";
                    foreach (var home in Directory.GetDirectories(root))
                    {
                        if (!File.Exists(Path.Combine(home, ".codex", "auth.json"))) continue;
                        var user = Path.GetFileName(home);
                        candidates.Add(new() { Label = $"WSL · {distro} · {user}", Distro = distro, User = user });
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        var found = new List<AccountSource>();
        foreach (var source in candidates)
        {
            ct.ThrowIfCancellationRequested();
            status($"Checking {source.Label}…");
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(12));
            try
            {
                await using var connection = await CodexConnection.OpenAsync(source, timeout.Token);
                var email = await RequireAccountAsync(connection, timeout.Token);
                found.Add(source with { Label = $"{source.Label} — {email}" });
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch { }
        }
        return found;
    }
    private static async Task<string[]> ListDistrosAsync(CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo("wsl.exe") { UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.Unicode };
            psi.ArgumentList.Add("--list"); psi.ArgumentList.Add("--quiet");
            using var process = Process.Start(psi)!;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            try
            {
                var output = process.StandardOutput.ReadToEndAsync(timeout.Token);
                var errors = process.StandardError.ReadToEndAsync(timeout.Token);
                await process.WaitForExitAsync(timeout.Token);
                await errors;
                return (await output).Replace("\0", "").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            }
            finally { if (!process.HasExited) process.Kill(true); }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch { return []; }
    }
}
