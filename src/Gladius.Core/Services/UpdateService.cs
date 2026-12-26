using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Gladius.Core.Services;

public sealed record ReleaseInfo(
    string TagName,
    string Body,
    string HtmlUrl,
    DateTimeOffset CheckedAtUtc,
    string? InstallerDownloadUrl = null,
    string? Sha256DownloadUrl = null);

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

            string? installerUrl = null;
            string? sha256Url = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in assets.EnumerateArray())
                {
                    string name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
                    string dl = asset.TryGetProperty("browser_download_url", out var d) ? d.GetString() ?? string.Empty : string.Empty;
                    if (string.IsNullOrWhiteSpace(dl))
                        continue;

                    if (name.EndsWith("-Setup.exe", StringComparison.OrdinalIgnoreCase))
                        installerUrl = dl;
                    else if (name.EndsWith("-Setup.exe.sha256", StringComparison.OrdinalIgnoreCase))
                        sha256Url = dl;
                }
            }

            ReleaseInfo fresh = new(tag, body, url, DateTimeOffset.UtcNow, installerUrl, sha256Url);
            WriteCache(fresh);
            return fresh;
        }
        catch
        {
            return cached;
        }
    }

    public async Task<string> DownloadAndVerifyInstallerAsync(
        ReleaseInfo release,
        IProgress<double>? progress = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(release.InstallerDownloadUrl))
            throw new InvalidOperationException("This GitHub release does not include a Windows Setup installer asset.");

        string updatesDir = Path.Combine(AppInfo.DataDir, "updates");
        Directory.CreateDirectory(updatesDir);
        string safeTag = release.TagName.Trim().TrimStart('v', 'V');
        string destPath = Path.Combine(updatesDir, $"Gladius-{safeTag}-Setup.exe");
        string tempPath = destPath + ".downloading";

        using (HttpResponseMessage resp = await Http.GetAsync(release.InstallerDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false))
        {
            resp.EnsureSuccessStatusCode();
            long? totalBytes = resp.Content.Headers.ContentLength;

            await using Stream src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            await using FileStream dst = new(tempPath, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);

            byte[] buffer = new byte[81920];
            long copied = 0;
            int read;
            while ((read = await src.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await dst.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                copied += read;
                if (totalBytes is > 0)
                    progress?.Report(Math.Clamp((double)copied / totalBytes.Value, 0.0, 1.0));
            }
        }

        if (!string.IsNullOrWhiteSpace(release.Sha256DownloadUrl))
        {
            string shaText = await Http.GetStringAsync(release.Sha256DownloadUrl, ct).ConfigureAwait(false);
            string expected = shaText.Trim().Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries)[0];

            await using FileStream verifyStream = new(tempPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            byte[] hash = await SHA256.HashDataAsync(verifyStream, ct).ConfigureAwait(false);
            string actual = Convert.ToHexString(hash);

            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(tempPath); } catch { }
                throw new InvalidDataException("Downloaded installer failed SHA-256 integrity verification.");
            }
        }

        File.Move(tempPath, destPath, overwrite: true);
        progress?.Report(1.0);
        return destPath;
    }

    public static void LaunchInstaller(string setupExePath)
    {
        Process.Start(new ProcessStartInfo(setupExePath, "/SILENT /CLOSEAPPLICATIONS /NORESTART")
        {
            UseShellExecute = true
        });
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
        HttpClient client = new() { Timeout = TimeSpan.FromMinutes(3) };
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Gladius/{AppInfo.Version}");
        return client;
    }
}
