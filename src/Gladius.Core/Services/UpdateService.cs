using System.Net.Http.Headers;
using System.Text.Json;

namespace Gladius.Core.Services;

public sealed record ReleaseInfo(string TagName, string Body, string HtmlUrl, DateTimeOffset CheckedAtUtc);

public sealed class UpdateService
{
    private static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);
    private static readonly HttpClient Http = CreateClient();

    private readonly string _cachePath;

    public UpdateService(string? cachePath = null)
    {
        _cachePath = cachePath ?? AppInfo.UpdateCachePath;
    }

    public static Version? ParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return null;

        string cleaned = tag.Trim().TrimStart('v', 'V');
        return Version.TryParse(cleaned, out Version? v) ? v : null;
    }

    public static bool IsNewer(string? candidate, string current = AppInfo.Version)
    {
        Version? a = ParseVersion(candidate);
        Version? b = ParseVersion(current);
        return a is not null && b is not null && a > b;
    }

    public ReleaseInfo? ReadCache()
    {
        try
        {
            if (!File.Exists(_cachePath))
                return null;
            string json = File.ReadAllText(_cachePath);
            return JsonSerializer.Deserialize<ReleaseInfo>(json);
        }
        catch
        {
            return null;
        }
    }

    public ReleaseInfo? GetPendingUpdate(string current = AppInfo.Version)
    {
        ReleaseInfo? cached = ReadCache();
        return cached is not null && IsNewer(cached.TagName, current) ? cached : null;
    }

    public async Task<ReleaseInfo?> CheckNowAsync(bool force = false, CancellationToken ct = default)
    {
        ReleaseInfo? cached = ReadCache();
        if (!force && cached is not null && (DateTimeOffset.UtcNow - cached.CheckedAtUtc) < CheckInterval)
            return cached;

        try
        {
            using HttpResponseMessage resp = await Http.GetAsync(AppInfo.ReleasesApi, ct).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
                return cached;

            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? string.Empty : string.Empty;
            string body = root.TryGetProperty("body", out var b) ? b.GetString() ?? string.Empty : string.Empty;
            string url = root.TryGetProperty("html_url", out var u) ? u.GetString() ?? AppInfo.ReleasesPage : AppInfo.ReleasesPage;
            if (string.IsNullOrWhiteSpace(tag))
                return cached;

            ReleaseInfo fresh = new(tag, body, url, DateTimeOffset.UtcNow);
            WriteCache(fresh);
            return fresh;
        }
        catch
        {
            return cached;
        }
    }

    private void WriteCache(ReleaseInfo info)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_cachePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(_cachePath, JsonSerializer.Serialize(info));
        }
        catch
        {
            // Non-fatal cache write failure.
        }
    }

    private static HttpClient CreateClient()
    {
        HttpClient client = new() { Timeout = TimeSpan.FromSeconds(5) };
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Gladius/{AppInfo.Version}");
        return client;
    }
}
