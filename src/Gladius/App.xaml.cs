using System.IO.Pipes;
using Gladius.Core;
using Gladius.Core.Models;
using Gladius.Core.Services;
using Gladius.Services;
using Gladius.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace Gladius;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private CancellationTokenSource? _pipeCts;
    private DispatcherQueue? _dispatcher;

    internal ConfigService ConfigService { get; private set; } = null!;
    internal LibraryService LibraryService { get; private set; } = null!;
    internal ThumbCacheService ThumbCacheService { get; private set; } = null!;
    internal RotationService RotationService { get; private set; } = null!;
    internal DiagnosticLogService LogService { get; private set; } = null!;
    internal UpdateService UpdateService { get; private set; } = null!;
    internal DesktopTransitionService TransitionService { get; private set; } = null!;
    internal WallpaperService WallpaperService { get; private set; } = null!;
    internal GlobalHotkeyService HotkeyService { get; private set; } = null!;
    internal TrayService TrayService { get; private set; } = null!;

    private GalleryOverlayWindow? _galleryWindow;
    private SettingsWindow? _settingsWindow;
    private WelcomeWindow? _welcomeWindow;
    private bool _isShuttingDown;

    public App()
    {
        InitializeComponent();
        UnhandledException += OnUnhandledException;
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        string[] cliArgs = Environment.GetCommandLineArgs().Skip(1).ToArray();
        if (HandleImmediateCliArgs(cliArgs))
        {
            Exit();
            return;
        }

        _singleInstanceMutex = new Mutex(initiallyOwned: true, AppInfo.SingleInstanceMutexName, out bool createdNew);
        if (!createdNew)
        {
            string cmd = cliArgs.Contains("--random", StringComparer.OrdinalIgnoreCase)
                ? "random"
                : cliArgs.Contains("--settings", StringComparer.OrdinalIgnoreCase)
                    ? "settings"
                    : "open-gallery";
            SendIpcCommand(cmd);
            Exit();
            return;
        }

        _dispatcher = DispatcherQueue.GetForCurrentThread();
        InitializeServices();
        StartIpcServer();

        bool startMinimizedArg = cliArgs.Contains("--minimized", StringComparer.OrdinalIgnoreCase);
        bool randomArg = cliArgs.Contains("--random", StringComparer.OrdinalIgnoreCase);

        if (randomArg)
        {
            _ = WallpaperService.ApplyNextWallpaperAsync(useNativeFadeOnly: true);
        }
        else if (ConfigService.NeedsFirstRunSetup())
        {
            ShowWelcomeWindow(openGalleryOnComplete: true);
        }
        else
        {
            if (ConfigService.Current.RotateOnLogon && startMinimizedArg)
                _ = WallpaperService.ApplyNextWallpaperAsync(useNativeFadeOnly: true);

            if (!startMinimizedArg && !ConfigService.Current.StartMinimized)
                ShowSettingsWindow();
        }

        if (ConfigService.Current.AutoCheckUpdates)
            _ = UpdateService.CheckNowAsync(force: false);

        _ = Task.Run(() => ThumbCacheService.PruneExpired());
    }

    private void InitializeServices()
    {
        LogService = new DiagnosticLogService();
        ConfigService = new ConfigService();
        GladiusConfig cfg = ConfigService.Load();

        LibraryService = new LibraryService();
        ThumbCacheService = new ThumbCacheService(maxConcurrency: cfg.CacheBatchSize);
        RotationService = new RotationService();
        UpdateService = new UpdateService();
        TransitionService = new DesktopTransitionService(_dispatcher!, LogService);
        WallpaperService = new WallpaperService(ConfigService, LibraryService, RotationService, TransitionService, LogService);

        HotkeyService = new GlobalHotkeyService(LogService);
        HotkeyService.GalleryHotkeyPressed += () => _dispatcher!.TryEnqueue(ToggleGallery);
        HotkeyService.NextHotkeyPressed += () => _dispatcher!.TryEnqueue(() => _ = WallpaperService.ApplyNextWallpaperAsync());
        HotkeyService.ToggleRotationHotkeyPressed += () => _dispatcher!.TryEnqueue(ToggleAutomaticRotation);
        HotkeyService.CycleRotationModeHotkeyPressed += () => _dispatcher!.TryEnqueue(CycleRotationMode);
        HotkeyService.Configure(cfg);

        TrayService = new TrayService();
        TrayService.OpenGalleryRequested += () => _dispatcher!.TryEnqueue(ToggleGallery);
        TrayService.NextWallpaperRequested += () => _dispatcher!.TryEnqueue(() => _ = WallpaperService.ApplyNextWallpaperAsync());
        TrayService.OpenSettingsRequested += () => _dispatcher!.TryEnqueue(ShowSettingsWindow);
        TrayService.ToggleRotationPauseRequested += () => _dispatcher!.TryEnqueue(() =>
        {
            WallpaperService.SetRotationPaused(!WallpaperService.RotationPaused);
            TrayService.UpdateRotationPaused(WallpaperService.RotationPaused);
        });
        TrayService.ExitRequested += () => _dispatcher!.TryEnqueue(ShutdownApp);
        TrayService.SetVisible(cfg.ShowTrayIcon);

        ConfigService.ConfigChanged += updated =>
        {
            HotkeyService.Configure(updated);
            TrayService.SetVisible(updated.ShowTrayIcon);
            StartupService.SetEnabled(updated.RunAtStartup);
        };

        // Keep the overlay window instantiated (hidden) so WinUI 3 stays resident in the tray
        // even when Welcome or Settings windows are closed.
        _galleryWindow = new GalleryOverlayWindow(
            ConfigService,
            LibraryService,
            ThumbCacheService,
            WallpaperService,
            UpdateService,
            LogService,
            ShowSettingsWindow);
        _galleryWindow.AppWindow.Closing += (s, args) =>
        {
            if (!_isShuttingDown)
            {
                args.Cancel = true;
                _galleryWindow.Dismiss();
            }
        };

        LogService.Info("App", "startup", $"Gladius {AppInfo.Version} started.", "ok");
    }

    internal void ToggleAutomaticRotation()
    {
        GladiusConfig cfg = ConfigService.Current;
        if (cfg.RotationMode == RotationMode.Off)
        {
            cfg.RotationMode = cfg.LastActiveRotationMode == RotationMode.Off
                ? RotationMode.NoRepeats
                : cfg.LastActiveRotationMode;
        }
        else
        {
            cfg.LastActiveRotationMode = cfg.RotationMode;
            cfg.RotationMode = RotationMode.Off;
        }
        ConfigService.Save(cfg);
        LogService.Info("Rotation", "toggle", $"Automatic rotation set to {cfg.RotationMode}.", "ok");
    }

    internal void CycleRotationMode()
    {
        GladiusConfig cfg = ConfigService.Current;
        RotationMode next = cfg.RotationMode switch
        {
            RotationMode.NoRepeats => RotationMode.Shuffle,
            RotationMode.Shuffle => RotationMode.InOrder,
            _ => RotationMode.NoRepeats
        };
        cfg.RotationMode = next;
        cfg.LastActiveRotationMode = next;
        ConfigService.Save(cfg);
        LogService.Info("Rotation", "cycle_mode", $"Rotation mode switched to {next}.", "ok");
    }

    internal void ToggleGallery()
    {
        if (ConfigService.NeedsFirstRunSetup())
        {
            LogService.Info("Gallery", "needs_setup", "Opening Welcome folder picker because no valid wallpaper folder is set.");
            ShowWelcomeWindow(openGalleryOnComplete: true);
            return;
        }

        _galleryWindow ??= new GalleryOverlayWindow(
            ConfigService,
            LibraryService,
            ThumbCacheService,
            WallpaperService,
            UpdateService,
            LogService,
            ShowSettingsWindow);

        if (_galleryWindow.IsPresented)
        {
            _galleryWindow.Dismiss();
            return;
        }

        if (!_galleryWindow.PresentOnActiveMonitor())
            ShowWelcomeWindow(openGalleryOnComplete: true);
    }

    internal void ShowWelcomeWindow(bool openGalleryOnComplete)
    {
        if (_welcomeWindow is not null)
        {
            _welcomeWindow.Activate();
            return;
        }

        _welcomeWindow = new WelcomeWindow(ConfigService, LibraryService, completed =>
        {
            _welcomeWindow = null;
            if (completed && openGalleryOnComplete)
                _dispatcher!.TryEnqueue(ToggleGallery);
        });
        _welcomeWindow.Activate();
    }

    internal void ShowSettingsWindow()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(
            ConfigService,
            LibraryService,
            WallpaperService,
            HotkeyService,
            UpdateService,
            LogService,
            ToggleGallery);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Activate();
    }

    private void ShutdownApp()
    {
        LogService.Info("App", "shutdown", "Gladius exiting by user request.", "ok");
        _isShuttingDown = true;
        _pipeCts?.Cancel();
        _galleryWindow?.Dismiss();
        _galleryWindow?.Close();
        _settingsWindow?.Close();
        _welcomeWindow?.Close();
        HotkeyService.Dispose();
        WallpaperService.Dispose();
        TrayService.Dispose();
        LogService.Dispose();
        _singleInstanceMutex?.Dispose();
        Exit();
    }

    private void StartIpcServer()
    {
        _pipeCts = new CancellationTokenSource();
        CancellationToken ct = _pipeCts.Token;

        _ = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    using NamedPipeServerStream server = new(
                        AppInfo.SingleInstancePipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                    using StreamReader reader = new(server);
                    string? cmd = await reader.ReadLineAsync(ct).ConfigureAwait(false);

                    _dispatcher!.TryEnqueue(() =>
                    {
                        switch (cmd?.Trim())
                        {
                            case "random":
                                _ = WallpaperService.ApplyNextWallpaperAsync(useNativeFadeOnly: true);
                                break;
                            case "settings":
                                ShowSettingsWindow();
                                break;
                            default:
                                ToggleGallery();
                                break;
                        }
                    });
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    await Task.Delay(150, ct).ConfigureAwait(false);
                }
            }
        }, ct);
    }

    private static void SendIpcCommand(string command)
    {
        try
        {
            using NamedPipeClientStream client = new(".", AppInfo.SingleInstancePipeName, PipeDirection.Out);
            client.Connect(800);
            using StreamWriter writer = new(client) { AutoFlush = true };
            writer.WriteLine(command);
        }
        catch
        {
            // Ignore if primary instance is shutting down.
        }
    }

    private static bool HandleImmediateCliArgs(string[] args)
    {
        if (args.Contains("--version", StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"gladius {AppInfo.Version}");
            return true;
        }

        if (args.Contains("--config", StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine(AppInfo.ConfigPath);
            return true;
        }

        int hotkeyIdx = Array.FindIndex(args, a => string.Equals(a, "--hotkey", StringComparison.OrdinalIgnoreCase));
        if (hotkeyIdx >= 0 && hotkeyIdx + 1 < args.Length)
        {
            string val = args[hotkeyIdx + 1];
            ConfigService cfgSvc = new();
            GladiusConfig cfg = cfgSvc.Load();
            if (string.Equals(val, "default", StringComparison.OrdinalIgnoreCase))
                cfg.Hotkey = string.IsNullOrWhiteSpace(cfg.Hotkey) ? AppInfo.DefaultGalleryHotkey : cfg.Hotkey;
            else if (HotkeyParser.IsOff(val))
                cfg.Hotkey = AppInfo.HotkeyOff;
            else if (HotkeyParser.Parse(val) is { } parsed)
                cfg.Hotkey = parsed.Canonical;
            cfgSvc.Save(cfg);
            return true;
        }

        return false;
    }

    private void OnUnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        LogService?.Log(LogSeverity.Fatal, "App", "unhandled_exception", e.Exception?.ToString() ?? e.Message, "fatal");
        e.Handled = true;
    }
}
