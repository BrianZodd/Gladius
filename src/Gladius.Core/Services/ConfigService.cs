using System.Text.Json;
using Gladius.Core.Models;

namespace Gladius.Core.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _configPath;

    public ConfigService(string? configPath = null)
    {
        _configPath = configPath ?? AppInfo.ConfigPath;
    }

    public string ConfigPath => _configPath;

    public GladiusConfig Current { get; private set; } = new();

    public event Action<GladiusConfig>? ConfigChanged;

    public GladiusConfig Load()
    {
        GladiusConfig cfg = new();
        bool existed = File.Exists(_configPath);

        if (existed)
        {
            try
            {
                string json = File.ReadAllText(_configPath);
                using JsonDocument doc = JsonDocument.Parse(json);
                JsonElement root = doc.RootElement;

                GladiusConfig? parsed = JsonSerializer.Deserialize<GladiusConfig>(json, SerializerOptions);
                if (parsed is not null)
                    cfg = parsed;

                MigrateLegacyFields(root, cfg);
            }
            catch
            {
                // Corrupt or unreadable config falls back to safe defaults without blocking launch.
                cfg = new GladiusConfig();
            }
        }

        cfg.Sanitize();
        Current = cfg;
        return cfg;
    }

    public void Save(GladiusConfig? updated = null)
    {
        if (updated is not null)
            Current = updated;

        Current.Sanitize();

        try
        {
            string? dir = Path.GetDirectoryName(_configPath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            string tmpPath = _configPath + ".tmp";
            string json = JsonSerializer.Serialize(Current, SerializerOptions);
            File.WriteAllText(tmpPath, json);
            File.Move(tmpPath, _configPath, overwrite: true);
        }
        catch
        {
            // Keep in-memory settings active even on locked-down filesystems.
        }

        ConfigChanged?.Invoke(Current);
    }

    public bool NeedsFirstRunSetup(GladiusConfig? config = null)
    {
        GladiusConfig cfg = config ?? Current;
        if (string.IsNullOrWhiteSpace(cfg.WallpaperPath))
            return true;

        return !Directory.Exists(cfg.WallpaperPath);
    }

    private static void MigrateLegacyFields(JsonElement root, GladiusConfig cfg)
    {
        if (root.ValueKind != JsonValueKind.Object)
            return;

        // v1 stored null hotkey when off or unset; v2 uses "off" or a valid combo.
        if (root.TryGetProperty("hotkey", out JsonElement hotkeyEl) && hotkeyEl.ValueKind == JsonValueKind.Null)
            cfg.Hotkey = AppInfo.DefaultGalleryHotkey;

        // v1 stored lowercase "dim"/"acrylic" and fit modes ("fill", "fit", etc.).
        if (root.TryGetProperty("backdrop", out JsonElement backdropEl) && backdropEl.ValueKind == JsonValueKind.String)
        {
            if (Enum.TryParse<OverlayBackdrop>(backdropEl.GetString(), ignoreCase: true, out OverlayBackdrop backdrop))
                cfg.Backdrop = backdrop;
        }

        if (root.TryGetProperty("fit_mode", out JsonElement fitEl) && fitEl.ValueKind == JsonValueKind.String)
        {
            if (Enum.TryParse<WallpaperFitMode>(fitEl.GetString(), ignoreCase: true, out WallpaperFitMode fit))
                cfg.FitMode = fit;
        }

        // Existing v1 users with a valid wallpaper_path have already chosen a folder.
        if (!root.TryGetProperty("has_completed_setup", out _) &&
            !string.IsNullOrWhiteSpace(cfg.WallpaperPath) &&
            Directory.Exists(cfg.WallpaperPath))
        {
            cfg.HasCompletedSetup = true;
        }
    }
}
