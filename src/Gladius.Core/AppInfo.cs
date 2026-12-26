using System.Runtime.InteropServices;

namespace Gladius.Core;

public static class AppInfo
{
    public const string Version = "2.0.0";
    public const string AppName = "Gladius";
    public const string RepoSlug = "BrianZodd/Gladius";
    public const string WingetId = "BrianZodd.Gladius";
    public const string ReleasesApi = $"https://api.github.com/repos/{RepoSlug}/releases/latest";
    public const string ReleasesPage = $"https://github.com/{RepoSlug}/releases/latest";
    public const string DefaultGalleryHotkey = "Alt+W";
    public const string DefaultNextHotkey = "Alt+Shift+W";
    public const string DefaultToggleRotationHotkey = "Ctrl+Alt+R";
    public const string DefaultCycleRotationModeHotkey = "Ctrl+Alt+Shift+R";
    public const string HotkeyOff = "off";
    public const string SingleInstanceMutexName = "Local\\GladiusWallpaperSwitcherMutex";
    public const string SingleInstancePipeName = "GladiusWallpaperSwitcherPipe";
    public const int ThumbnailMaxWidth = 960;
    public const int ThumbnailPruneDays = 60;

    public static readonly IReadOnlySet<string> SupportedExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".jfif", ".png", ".bmp", ".webp", ".gif", ".avif"
    };

    public static readonly IReadOnlySet<string> TranscodeExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".webp", ".avif", ".gif"
    };

    public static string ConfigDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppName);

    public static string ConfigPath => Path.Combine(ConfigDir, "config.json");

    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppName);

    public static string ThumbsDir => Path.Combine(DataDir, "thumbs");
    public static string TranscodeDir => Path.Combine(DataDir, "set");
    public static string LogsDir => Path.Combine(DataDir, "logs");
    public static string UpdateCachePath => Path.Combine(DataDir, "update.json");

    public static string GetPicturesDirectory()
    {
        // Resolves redirected Known Folders (e.g. B:\~User Files\Pictures) via SHGetKnownFolderPath.
        Guid folderId = new("33E28130-4E1E-4676-835A-98395C3BC3BB");
        if (SHGetKnownFolderPath(ref folderId, 0, nint.Zero, out nint ptr) == 0 && ptr != nint.Zero)
        {
            try
            {
                string? path = Marshal.PtrToStringUni(ptr);
                if (!string.IsNullOrWhiteSpace(path))
                    return path;
            }
            finally
            {
                Marshal.FreeCoTaskMem(ptr);
            }
        }

        return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
    }

    public static string DefaultWallpaperPath => Path.Combine(GetPicturesDirectory(), "Wallpapers");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath(ref Guid rfid, uint dwFlags, nint hToken, out nint ppszPath);
}
