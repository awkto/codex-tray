using System.IO;
using CodexTray.Models;
namespace CodexTray.Services;
public sealed class UsageClient(AuthService auth)
{
    public async Task<UsageSnapshot> FetchAsync(CancellationToken ct)
    {
        var source = auth.Source ?? throw new AuthException("Connect your Codex account.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            await using var connection = await CodexConnection.OpenAsync(source, timeout.Token);
            await AuthService.RequireAccountAsync(connection, timeout.Token);
            return UsageSnapshot.Parse(await connection.CallAsync("account/rateLimits/read", null, timeout.Token));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        { throw new IOException("Codex did not respond within 25 seconds. Check that the selected WSL distribution is available."); }
    }
}
