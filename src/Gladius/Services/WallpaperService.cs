using System.Diagnostics;
using Gladius.Core.Models;
using Gladius.Core.Services;
using Gladius.Interop;

namespace Gladius.Services;

internal sealed class WallpaperService : IDisposable
{
    private readonly ConfigService _config;
    private readonly LibraryService _library;
    private readonly RotationService _rotation;
    private readonly DesktopTransitionService _transitions;
    private readonly DiagnosticLogService _log;
    private readonly Timer _rotationTimer;
    private readonly SemaphoreSlim _applyLock = new(1, 1);

    private bool _rotationPaused;
    private bool _disposed;

    public bool RotationPaused => _rotationPaused;

    public WallpaperService(
        ConfigService config,
        LibraryService library,
        RotationService rotation,
        DesktopTransitionService transitions,
        DiagnosticLogService log)
    {
        _config = config;
        _library = library;
        _rotation = rotation;
        _transitions = transitions;
        _log = log;

        _rotationTimer = new Timer(OnRotationTick, null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        RescheduleRotation();
        _config.ConfigChanged += _ => RescheduleRotation();
    }

    public string? GetCurrentWallpaper()
    {
        MonitorTarget? target = DesktopWallpaperCom.ResolveTargetMonitor(_config.Current.TargetMonitor);
        return DesktopWallpaperCom.GetCurrentWallpaper(target?.DeviceId);
    }

    public void SetRotationPaused(bool paused)
    {
        _rotationPaused = paused;
        RescheduleRotation();
    }

    public void RescheduleRotation()
    {
        GladiusConfig cfg = _config.Current;
        if (_rotationPaused || cfg.RotationMode == RotationMode.Off)
        {
            _rotationTimer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            return;
        }

        TimeSpan interval = TimeSpan.FromMinutes(Math.Clamp(cfg.RotationIntervalMinutes, 1, 1440));
        _rotationTimer.Change(interval, interval);
    }

    public async Task<bool> ApplyNextWallpaperAsync(bool useNativeFadeOnly = false)
    {
        GladiusConfig cfg = _config.Current;
        IReadOnlyList<WallpaperItem> items = _library.Scan(cfg.WallpaperPath, cfg.Recursive);
        if (items.Count == 0)
            return false;

        RotationMode mode = cfg.RotationMode == RotationMode.Off ? RotationMode.NoRepeats : cfg.RotationMode;
        WallpaperItem? next = _rotation.PickNext(items, mode, GetCurrentWallpaper());
        if (next is null)
            return false;

        return await ApplyWallpaperAsync(next.FullPath, useNativeFadeOnly).ConfigureAwait(false);
    }

    public async Task<bool> ApplyWallpaperAsync(string newWallpaperPath, bool useNativeFadeOnly = false)
    {
        await _applyLock.WaitAsync().ConfigureAwait(false);
        try
        {
            GladiusConfig cfg = _config.Current;
            if (!string.IsNullOrWhiteSpace(cfg.OnSelectCommand))
                return RunCustomSelectCommand(cfg.OnSelectCommand, newWallpaperPath);

            MonitorTarget? targetMonitor = DesktopWallpaperCom.ResolveTargetMonitor(cfg.TargetMonitor);
            string? monitorId = targetMonitor?.DeviceId;
            string? previousPath = DesktopWallpaperCom.GetCurrentWallpaper(monitorId);
            TransitionEffect effect = useNativeFadeOnly ? TransitionEffect.NativeFade : cfg.TransitionEffect;

            bool shouldAnimate = effect is not (TransitionEffect.None or TransitionEffect.NativeFade)
                                 && !string.IsNullOrWhiteSpace(previousPath)
                                 && File.Exists(previousPath);

            if (shouldAnimate)
            {
                // Pre-transcode .webp/.avif/.gif before the animation starts so Explorer's swap begins immediately at t=0.
                string preparedPath = await DesktopWallpaperCom.PrepareSettablePathAsync(newWallpaperPath).ConfigureAwait(false);

                bool applied = await _transitions.RunTransitionAsync(
                    previousPath!,
                    newWallpaperPath,
                    effect,
                    TimeSpan.FromSeconds(cfg.TransitionDurationSeconds),
                    () => Task.FromResult(DesktopWallpaperCom.SetPreparedWallpaper(preparedPath, cfg.FitMode, instantNoFade: false, monitorDeviceId: monitorId)),
                    targetMonitor?.Bounds).ConfigureAwait(false);

                _log.Info("Wallpaper", "apply_animated", $"Applied {Path.GetFileName(newWallpaperPath)} with {effect}.", applied ? "ok" : "fallback");
                if (applied)
                    return true;
            }

            bool ok = await DesktopWallpaperCom.SetWallpaperAsync(
                newWallpaperPath,
                cfg.FitMode,
                instantNoFade: effect == TransitionEffect.None,
                monitorDeviceId: monitorId).ConfigureAwait(false);
            _log.Info("Wallpaper", "apply_direct", $"Applied {Path.GetFileName(newWallpaperPath)}.", ok ? "ok" : "failed");
            return ok;
        }
        finally
        {
            _applyLock.Release();
        }
    }

    private bool RunCustomSelectCommand(string template, string path)
    {
        try
        {
            string cmd = template.Replace("{path}", path, StringComparison.Ordinal);
            ProcessStartInfo psi = new("cmd.exe", $"/c {cmd}")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            Process.Start(psi);
            _log.Info("Wallpaper", "custom_command", $"Executed on_select_command for {Path.GetFileName(path)}.", "ok");
            return true;
        }
        catch (Exception ex)
        {
            _log.Error("Wallpaper", "custom_command_failed", ex.Message, "failed");
            return false;
        }
    }

    private async void OnRotationTick(object? _)
    {
        if (_disposed || _rotationPaused)
            return;

        try
        {
            // Timed automatic rotations use native Windows fade to stay completely unobtrusive.
            await ApplyNextWallpaperAsync(useNativeFadeOnly: true).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Error("Rotation", "tick_failed", ex.Message, "failed");
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _rotationTimer.Dispose();
        _applyLock.Dispose();
    }
}
