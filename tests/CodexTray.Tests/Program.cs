using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using CodexTray.Models;
using CodexTray.Services;

if (args.FirstOrDefault() == "--fake")
{
    var mode = args[1];
    while (Console.ReadLine() is { } line)
    {
        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        if (!root.TryGetProperty("id", out var id)) continue;
        var method = root.GetProperty("method").GetString();
        if (method == "initialize")
        {
            Console.WriteLine("shell banner");
            Console.WriteLine(JsonSerializer.Serialize(new { id = id.GetInt32(), result = new { } }));
        }
        else if (mode == "timeout") await Task.Delay(Timeout.Infinite);
        else if (mode == "eof") break;
        else if (mode == "rate")
            Console.WriteLine(JsonSerializer.Serialize(new { id = id.GetInt32(), error = new { message = "HTTP 429 Too Many Requests" } }));
        else if (mode == "auth")
            Console.WriteLine(JsonSerializer.Serialize(new { id = id.GetInt32(), error = new { message = "HTTP 401 unauthorized" } }));
        else if (method == "account/login/start")
        {
            Console.WriteLine("""{"method":"account/login/completed","params":{"loginId":"other","success":false}}""");
            Console.WriteLine("""{"method":"account/login/completed","params":{"loginId":"test","success":true}}""");
            Console.WriteLine(JsonSerializer.Serialize(new { id = id.GetInt32(), result = new { loginId = "test", authUrl = "https://auth.openai.com/test" } }));
        }
        else
        {
            Console.WriteLine("""{"id":"unrelated","result":{}}""");
            Console.WriteLine(JsonSerializer.Serialize(new { id = id.GetInt32(),
                result = new { account = new { type = mode == "apikey" ? "apiKey" : "chatgpt", email = "test@example.invalid" } } }));
        }
    }
    return;
}

void Check(bool condition, string name)
{
    if (!condition) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}
UsageSnapshot Parse(string json)
{
    using var doc = JsonDocument.Parse(json);
    return UsageSnapshot.Parse(doc.RootElement);
}
var usage = Parse("""
{"rateLimitsByLimitId":{"codex":{"primary":{"usedPercent":17,"windowDurationMins":300,"resetsAt":1800000000},
"secondary":{"usedPercent":89,"windowDurationMins":10080,"resetsAt":1800500000}},
"review":{"primary":{"usedPercent":100}}},"rateLimits":{"primary":{"usedPercent":99}}}
""");
Check(usage.Limits.Count == 2 && usage.Pick("session")?.Percent == 17 &&
    usage.Pick("weekly")?.Percent == 89 && usage.Worst?.Percent == 89, "only Codex 5h/week; map takes precedence");
Check(usage.Limits[0].ResetsAt == DateTimeOffset.FromUnixTimeSeconds(1800000000), "reset uses Unix seconds");
var reversed = Parse("""{"rateLimits":{"primary":{"usedPercent":40,"windowDurationMins":10080},"secondary":{"usedPercent":20,"windowDurationMins":300}}}""");
Check(reversed.Limits[0].Kind == "session" && reversed.Pick("weekly")?.Percent == 40, "duration overrides reversed window order");
Check(Parse("""{"rateLimits":{"limitId":"review","primary":{"usedPercent":100}}}""").Limits.Count == 0, "unrelated quota never appears");
Check(Parse("""{"rateLimits":null}""").Limits.Count == 0, "missing limits remain unavailable");
Check(Parse("""{"rateLimits":{"primary":{"usedPercent":null,"resetsAt":null}}}""").Limits[0].Percent is null, "null usage is not zero");
Check(Parse("""{"rateLimits":{"primary":{"usedPercent":140,"resetsAt":9223372036854775807}}}""").Limits[0] is { Percent: 100, ResetsAt: null }, "out of range values handled");
var command = CodexConnection.Command(new() { Distro = "Ubuntu test", User = "user;echo bad" });
Check(command.FileName == "wsl.exe" && command.ArgumentList[1] == "Ubuntu test" &&
    command.ArgumentList[3] == "user;echo bad" && !command.ArgumentList.Last().Contains("user;echo bad"),
    "WSL distro/user passed as arguments, not shell code");
var native = CodexConnection.Command(new() { Home = "/custom home" });
Check(native.Environment["CODEX_HOME"] == "/custom home", "native source uses selected Codex home");

async Task<CodexConnection> Fake(string mode, CancellationToken ct)
{
    var psi = new ProcessStartInfo("dotnet") { UseShellExecute = false, CreateNoWindow = true,
        RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
    psi.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
    psi.ArgumentList.Add("--fake"); psi.ArgumentList.Add(mode);
    return await CodexConnection.OpenProcessAsync(psi, ct);
}
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
await using (var connection = await Fake("ok", timeout.Token))
{
    Check(await AuthService.RequireAccountAsync(connection, timeout.Token) == "test@example.invalid",
        "initialize/account protocol handles banners and unrelated responses");
    var login = await connection.CallAsync("account/login/start", new { type = "chatgpt" }, timeout.Token);
    await connection.WaitForLoginAsync(login.GetProperty("loginId").GetString()!, timeout.Token);
    Check(true, "early login completion retained and matching login ID required");
}
foreach (var (mode, expected) in new[] { ("auth", typeof(AuthException)), ("rate", typeof(RateLimitException)),
    ("eof", typeof(IOException)), ("apikey", typeof(AuthException)), ("timeout", typeof(OperationCanceledException)) })
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(2));
    await using var connection = await Fake(mode, deadline.Token);
    try { await AuthService.RequireAccountAsync(connection, deadline.Token); throw new Exception("Expected failure"); }
    catch (Exception ex) when (expected.IsAssignableFrom(ex.GetType())) { Check(true, mode + " handled"); }
}
if (args.FirstOrDefault() == "--live")
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    await using var connection = await CodexConnection.OpenAsync(new() { Label = "Local CLI" }, deadline.Token);
    await AuthService.RequireAccountAsync(connection, deadline.Token);
    var limits = UsageSnapshot.Parse(await connection.CallAsync("account/rateLimits/read", null, deadline.Token));
    Check(limits.Limits.Count == 2, "live Codex account returns both limit windows (no account details logged)");
}
if (args.FirstOrDefault() == "--helper")
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    var home = Path.Combine(Path.GetTempPath(), "codex-tray-helper-" + Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(home);
    var psi = CodexConnection.Command(new() { Home = home });
    psi.FileName = Path.GetFullPath(args[1]);
    await using var connection = await CodexConnection.OpenProcessAsync(psi, deadline.Token);
    var account = await connection.CallAsync("account/read", new { refreshToken = false }, deadline.Token);
    Check(account.GetProperty("account").ValueKind == JsonValueKind.Null, "bundled helper starts with isolated account");
    var login = await connection.CallAsync("account/login/start", new { type = "chatgpt" }, deadline.Token);
    Check(login.GetProperty("authUrl").GetString()!.StartsWith("https://auth.openai.com/"),
        "bundled Windows helper starts browser OAuth");
    await connection.CallAsync("account/login/cancel", new { loginId = login.GetProperty("loginId").GetString() }, deadline.Token);
    Check(true, "bundled Windows helper cancels OAuth");
}
Console.WriteLine("All checks passed.");
