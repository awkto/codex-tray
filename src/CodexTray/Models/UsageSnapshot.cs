using System.Text.Json;
namespace CodexTray.Models;

public sealed class LimitEntry
{
    public required string Kind { get; init; }
    public string Key => Kind;
    public string Label => Kind == "session" ? "5-hour" : "Weekly";
    public string ShortLabel => Label;
    public double? Percent { get; init; }
    public DateTimeOffset? ResetsAt { get; init; }
}
public sealed class UsageSnapshot
{
    public required IReadOnlyList<LimitEntry> Limits { get; init; }
    public DateTimeOffset FetchedAt { get; init; } = DateTimeOffset.Now;
    public LimitEntry? Worst => Limits.Where(l => l.Percent is not null).MaxBy(l => l.Percent);
    public LimitEntry? Pick(string bucket) => Limits.FirstOrDefault(l => l.Kind == bucket && l.Percent is not null) ?? Worst;
    public static UsageSnapshot Parse(JsonElement result)
    {
        JsonElement bucket;
        if (result.TryGetProperty("rateLimitsByLimitId", out var map) && map.ValueKind == JsonValueKind.Object &&
            map.TryGetProperty("codex", out var codex)) bucket = codex;
        else if (result.TryGetProperty("rateLimits", out var legacy) && legacy.ValueKind == JsonValueKind.Object)
        {
            if (legacy.TryGetProperty("limitId", out var id) && id.ValueKind == JsonValueKind.String && id.GetString() != "codex")
                return new() { Limits = [] };
            bucket = legacy;
        }
        else return new() { Limits = [] };
        var limits = new List<LimitEntry>();
        foreach (var (field, kind) in new[] { ("primary", "session"), ("secondary", "weekly") })
        {
            if (!bucket.TryGetProperty(field, out var window) || window.ValueKind != JsonValueKind.Object) continue;
            double? percent = window.TryGetProperty("usedPercent", out var p) && p.ValueKind == JsonValueKind.Number &&
                p.TryGetDouble(out var value) && double.IsFinite(value) ? Math.Clamp(value, 0, 100) : null;
            DateTimeOffset? reset = window.TryGetProperty("resetsAt", out var r) && r.ValueKind == JsonValueKind.Number &&
                r.TryGetInt64(out var seconds) && seconds > 0 && seconds <= 253402300799 ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
            var key = window.TryGetProperty("windowDurationMins", out var d) && d.ValueKind == JsonValueKind.Number && d.TryGetInt32(out var minutes)
                ? minutes switch { 300 => "session", 10080 => "weekly", _ => kind } : kind;
            limits.Add(new() { Kind = key, Percent = percent, ResetsAt = reset });
        }
        return new() { Limits = limits.DistinctBy(l => l.Kind).OrderBy(l => l.Kind == "session" ? 0 : 1).ToList() };
    }
}
