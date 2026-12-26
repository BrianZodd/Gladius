using System.Runtime.InteropServices;
using Gladius.Core;
using Gladius.Core.Models;
using Microsoft.Win32;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace Gladius.Interop;

internal enum DESKTOP_WALLPAPER_POSITION
{
    DWPOS_CENTER = 0,
    DWPOS_TILE = 1,
    DWPOS_STRETCH = 2,
    DWPOS_FIT = 3,
    DWPOS_FILL = 4,
    DWPOS_SPAN = 5
}

[ComImport]
[Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IDesktopWallpaper
{
    void SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, [MarshalAs(UnmanagedType.LPWStr)] string wallpaper);
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitorID);
    [return: MarshalAs(UnmanagedType.LPWStr)]
    string GetMonitorDevicePathAt(uint monitorIndex);
    uint GetMonitorDevicePathCount();
    void GetMonitorRECT([MarshalAs(UnmanagedType.LPWStr)] string monitorID, out Win32.RECT displayRect);
    void SetBackgroundColor(uint color);
    uint GetBackgroundColor();
    void SetPosition(DESKTOP_WALLPAPER_POSITION position);
    DESKTOP_WALLPAPER_POSITION GetPosition();
    void SetSlideshow(nint items);
    nint GetSlideshow();
    void SetSlideshowOptions(uint options, uint slideshowTick);
    void GetSlideshowOptions(out uint options, out uint slideshowTick);
    void AdvanceSlideshow([MarshalAs(UnmanagedType.LPWStr)] string? monitorID, uint direction);
    uint GetStatus();
    void Enable([MarshalAs(UnmanagedType.Bool)] bool enable);
}

[ComImport]
[Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")]
internal class DesktopWallpaperClass;

internal sealed record MonitorTarget(int Index, string DeviceId, string Label, Win32.RECT Bounds);

internal static class DesktopWallpaperCom
{
    public static List<MonitorTarget> GetMonitors()
    {
        List<MonitorTarget> list = [];
        try
        {
            IDesktopWallpaper com = (IDesktopWallpaper)new DesktopWallpaperClass();
            uint count = com.GetMonitorDevicePathCount();
            for (uint i = 0; i < count; i++)
            {
                string id = com.GetMonitorDevicePathAt(i);
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                com.GetMonitorRECT(id, out Win32.RECT rect);
                list.Add(new MonitorTarget((int)i, id, $"Monitor {i + 1} ({rect.Width}x{rect.Height})", rect));
            }
        }
        catch
        {
            // Fallback when IDesktopWallpaper enumeration is unavailable.
        }
        return list;
    }

    public static MonitorTarget? ResolveTargetMonitor(string? setting)
    {
        if (string.IsNullOrWhiteSpace(setting) || string.Equals(setting, "all", StringComparison.OrdinalIgnoreCase))
            return null;

        List<MonitorTarget> monitors = GetMonitors();
        if (int.TryParse(setting, out int idx) && idx >= 0 && idx < monitors.Count)
            return monitors[idx];

        return monitors.FirstOrDefault(m => string.Equals(m.DeviceId, setting, StringComparison.OrdinalIgnoreCase));
    }

    public static string? GetCurrentWallpaper(string? monitorDeviceId = null)
    {
        try
        {
            IDesktopWallpaper com = (IDesktopWallpaper)new DesktopWallpaperClass();
            string path = com.GetWallpaper(monitorDeviceId);
            if (!string.IsNullOrWhiteSpace(path))
                return path;
        }
        catch
        {
            // Fall through to SystemParametersInfoW.
        }

        char[] buf = new char[1024];
        if (Win32.SystemParametersInfoW(Win32.SPI_GETDESKWALLPAPER, (uint)buf.Length, buf, 0))
        {
            int nul = Array.IndexOf(buf, '\0');
            return nul >= 0 ? new string(buf, 0, nul) : new string(buf);
        }

        return null;
    }

    public static async Task<bool> SetWallpaperAsync(string imagePath, WallpaperFitMode fitMode, bool instantNoFade = false, string? monitorDeviceId = null)
    {
        string targetPath = await PrepareSettablePathAsync(imagePath).ConfigureAwait(false);
        return SetPreparedWallpaper(targetPath, fitMode, instantNoFade, monitorDeviceId);
    }

    public static bool SetPreparedWallpaper(string preparedPath, WallpaperFitMode fitMode, bool instantNoFade, string? monitorDeviceId = null)
    {
        // Per-monitor wallpaper requires IDesktopWallpaper COM (SystemParametersInfoW only sets all monitors).
        if (instantNoFade && string.IsNullOrWhiteSpace(monitorDeviceId))
        {
            ApplyFitRegistryFallback(fitMode);
            if (Win32.SystemParametersInfoW(
                Win32.SPI_SETDESKWALLPAPER,
                0,
                preparedPath,
                Win32.SPIF_UPDATEINIFILE | Win32.SPIF_SENDWININICHANGE))
            {
                return true;
            }
        }

        try
        {
            IDesktopWallpaper com = (IDesktopWallpaper)new DesktopWallpaperClass();
            com.SetPosition(MapPosition(fitMode));
            com.SetWallpaper(monitorDeviceId, preparedPath);
            return true;
        }
        catch
        {
            ApplyFitRegistryFallback(fitMode);
            return Win32.SystemParametersInfoW(
                Win32.SPI_SETDESKWALLPAPER,
                0,
                preparedPath,
                Win32.SPIF_UPDATEINIFILE | Win32.SPIF_SENDWININICHANGE);
        }
    }

    private static DESKTOP_WALLPAPER_POSITION MapPosition(WallpaperFitMode fitMode) => fitMode switch
    {
        WallpaperFitMode.Center => DESKTOP_WALLPAPER_POSITION.DWPOS_CENTER,
        WallpaperFitMode.Tile => DESKTOP_WALLPAPER_POSITION.DWPOS_TILE,
        WallpaperFitMode.Stretch => DESKTOP_WALLPAPER_POSITION.DWPOS_STRETCH,
        WallpaperFitMode.Fit => DESKTOP_WALLPAPER_POSITION.DWPOS_FIT,
        WallpaperFitMode.Span => DESKTOP_WALLPAPER_POSITION.DWPOS_SPAN,
        _ => DESKTOP_WALLPAPER_POSITION.DWPOS_FILL
    };

    private static void ApplyFitRegistryFallback(WallpaperFitMode fitMode)
    {
        (string style, string tile) = fitMode switch
        {
            WallpaperFitMode.Center => ("0", "0"),
            WallpaperFitMode.Tile => ("0", "1"),
            WallpaperFitMode.Stretch => ("2", "0"),
            WallpaperFitMode.Fit => ("6", "0"),
            WallpaperFitMode.Span => ("22", "0"),
            _ => ("10", "0")
        };

        try
        {
            using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", writable: true);
            key?.SetValue("WallpaperStyle", style, RegistryValueKind.String);
            key?.SetValue("TileWallpaper", tile, RegistryValueKind.String);
        }
        catch
        {
            // Policy-locked registry still allows setting the wallpaper image itself.
        }
    }

    public static async Task<string> PrepareSettablePathAsync(string imagePath)
    {
        string ext = Path.GetExtension(imagePath);
        if (!AppInfo.TranscodeExtensions.Contains(ext))
            return Path.GetFullPath(imagePath);

        try
        {
            Directory.CreateDirectory(AppInfo.TranscodeDir);
            string dest = Path.Combine(AppInfo.TranscodeDir, "active.png");
            string temp = dest + ".tmp";

            using FileStream input = new(imagePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            using IRandomAccessStream rasIn = input.AsRandomAccessStream();
            BitmapDecoder decoder = await BitmapDecoder.CreateAsync(rasIn);
            SoftwareBitmap bmp = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

            using (FileStream output = new(temp, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (IRandomAccessStream rasOut = output.AsRandomAccessStream())
            {
                BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, rasOut);
                encoder.SetSoftwareBitmap(bmp);
                await encoder.FlushAsync();
            }

            File.Move(temp, dest, overwrite: true);
            return dest;
        }
        catch
        {
            return Path.GetFullPath(imagePath);
        }
    }
}
