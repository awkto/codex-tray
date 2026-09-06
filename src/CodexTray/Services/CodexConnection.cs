using System.Diagnostics;
using System.IO;
using System.Text.Json;

namespace CodexTray.Services;

public sealed record AccountSource
{
    public string Label { get; init; } = "";
    public string? Distro { get; init; }
    public string? User { get; init; }
    public string? Home { get; init; }
    public override string ToString() => Label;
}

/// <summary>One bounded app-server session. Only account RPCs are used.</summary>
public sealed class CodexConnection : IAsyncDisposable
{
    private readonly Process _process;
    private readonly Task<string> _stderr;
    private int _nextId;
    private readonly Queue<JsonElement> _notifications = new();
    private CodexConnection(Process process)
    {
        _process = process;
        _stderr = process.StandardError.ReadToEndAsync();
    }

    public static ProcessStartInfo Command(AccountSource source)
    {
        var psi = new ProcessStartInfo
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        if (source.Distro is not null)
        {
            psi.FileName = "wsl.exe";
            foreach (var arg in new[] { "-d", source.Distro }) psi.ArgumentList.Add(arg);
            if (source.User is not null)
            {
                psi.ArgumentList.Add("-u"); psi.ArgumentList.Add(source.User);
            }
            // Login PATH plus common user installs, including nvm. No interpolated shell input.
            foreach (var arg in new[] { "--", "bash", "-lc",
                "export PATH=\"$HOME/.local/bin:$HOME/.npm-global/bin:$PATH\"; " +
                "if ! command -v codex >/dev/null 2>&1; then " +
                "export NVM_DIR=\"$HOME/.nvm\"; [ ! -s \"$NVM_DIR/nvm.sh\" ] || . \"$NVM_DIR/nvm.sh\"; fi; " +
                "exec codex app-server" }) psi.ArgumentList.Add(arg);
        }
        else
        {
            var bundled = Path.Combine(AppContext.BaseDirectory, "tools", "codex.exe");
            psi.FileName = File.Exists(bundled) ? bundled : OperatingSystem.IsWindows() ? "codex.exe" : "codex";
            psi.ArgumentList.Add("app-server");
            if (source.Home is not null) psi.Environment["CODEX_HOME"] = source.Home;
        }
        return psi;
    }

    public static async Task<CodexConnection> OpenAsync(AccountSource source, CancellationToken ct)
        => await OpenProcessAsync(Command(source), ct);

    internal static async Task<CodexConnection> OpenProcessAsync(ProcessStartInfo command, CancellationToken ct)
    {
        var connection = new CodexConnection(Process.Start(command)
            ?? throw new IOException("Could not start the Codex helper."));
        try
        {
            await connection.CallAsync("initialize", new { clientInfo = new
                { name = "codex_tray", title = "codex-tray", version = "0.1.0" } }, ct);
            await connection.SendAsync(new { method = "initialized", @params = new { } }, ct);
            return connection;
        }
        catch { await connection.DisposeAsync(); throw; }
    }

    private async Task SendAsync(object message, CancellationToken ct)
    {
        await _process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(message).AsMemory(), ct);
        await _process.StandardInput.FlushAsync(ct);
    }

    private async Task<JsonElement> ReadAsync(CancellationToken ct)
    {
        while (await _process.StandardOutput.ReadLineAsync(ct) is { } line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            // Shell profiles sometimes print banners before exec.
            if (!line.TrimStart().StartsWith('{')) continue;
            using var doc = JsonDocument.Parse(line);
            return doc.RootElement.Clone();
        }
        throw new IOException("Codex helper exited. Check that Codex is installed in the selected environment.");
    }

    public async Task<JsonElement> CallAsync(string method, object? parameters, CancellationToken ct)
    {
        var id = ++_nextId;
        await SendAsync(new { id, method, @params = parameters }, ct);
        while (true)
        {
            var message = await ReadAsync(ct);
            if (!message.TryGetProperty("id", out var responseId))
            {
                if (_notifications.Count < 64) _notifications.Enqueue(message);
                continue;
            }
            if (responseId.ValueKind != JsonValueKind.Number || responseId.GetInt32() != id) continue;
            if (message.TryGetProperty("error", out var error))
            {
                var detail = error.TryGetProperty("message", out var text) ? text.GetString() ?? "" : "";
                if (detail.Contains("429") || detail.Contains("Too Many Requests", StringComparison.OrdinalIgnoreCase))
                    throw new RateLimitException();
                if (detail.Contains("401") || detail.Contains("not logged", StringComparison.OrdinalIgnoreCase) ||
                    detail.Contains("unauthorized", StringComparison.OrdinalIgnoreCase))
                    throw new AuthException("Codex sign-in has expired. Reconnect your account.");
                // Server diagnostics may contain sensitive content; don't display raw errors.
                throw new IOException($"Codex could not complete {method}. Check your connection and account, then retry.");
            }
            return message.GetProperty("result").Clone();
        }
    }

    public async Task WaitForLoginAsync(string loginId, CancellationToken ct)
    {
        while (true)
        {
            var message = _notifications.Count > 0 ? _notifications.Dequeue() : await ReadAsync(ct);
            if (!message.TryGetProperty("method", out var method) || method.GetString() != "account/login/completed") continue;
            var p = message.GetProperty("params");
            if (p.GetProperty("loginId").GetString() != loginId) continue;
            if (!p.GetProperty("success").GetBoolean()) throw new AuthException("ChatGPT sign-in failed. Please try again.");
            return;
        }
    }

    public async ValueTask DisposeAsync()
    {
        try { if (!_process.HasExited) _process.Kill(entireProcessTree: true); } catch { }
        try { await _stderr.WaitAsync(TimeSpan.FromSeconds(2)); } catch { }
        _process.Dispose();
    }
}

public sealed class AuthException(string message) : Exception(message);
public sealed class RateLimitException : Exception
{
    public TimeSpan? RetryAfter => TimeSpan.FromMinutes(1);
}
