using System.Diagnostics;
using Gladius.Core;
using Gladius.Core.Models;
using Gladius.Core.Services;
using Gladius.Interop;
using Gladius.Services;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using WinRT.Interop;

namespace Gladius.UI;

public sealed partial class SettingsWindow : Window
{
    private sealed record OptionItem<T>(T Value, string Label);

    private static readonly OptionItem<GalleryLayout>[] LayoutOptions =
    [
        new(GalleryLayout.ShearedStrip, "Sheared Strip"),
        new(GalleryLayout.Carousel, "Carousel"),
        new(GalleryLayout.Depth, "Depth"),
        new(GalleryLayout.Fan, "Fan"),
        new(GalleryLayout.Grid, "Grid"),
        new(GalleryLayout.Random, "Random")
    ];

    private static readonly OptionItem<OverlayBackdrop>[] BackdropOptions =
    [
        new(OverlayBackdrop.Acrylic, "Acrylic (Blur)"),
        new(OverlayBackdrop.Mica, "Mica"),
        new(OverlayBackdrop.MicaAlt, "Mica Alt"),
        new(OverlayBackdrop.Dim, "Dim"),
        new(OverlayBackdrop.None, "None (Transparent)")
    ];

    private static readonly OptionItem<TransitionEffect>[] TransitionOptions =
    [
        new(TransitionEffect.CircleReveal, "Circle Reveal"),
        new(TransitionEffect.Crossfade, "Crossfade"),
        new(TransitionEffect.WipeLeft, "Wipe Left"),
        new(TransitionEffect.WipeRight, "Wipe Right"),
        new(TransitionEffect.WipeUp, "Wipe Up"),
        new(TransitionEffect.WipeDown, "Wipe Down"),
        new(TransitionEffect.DiagonalWipe, "Diagonal Wipe"),
        new(TransitionEffect.Blinds, "Blinds"),
        new(TransitionEffect.Dissolve, "Dissolve"),
        new(TransitionEffect.ZoomIn, "Zoom In"),
        new(TransitionEffect.ZoomOut, "Zoom Out"),
        new(TransitionEffect.SlidePush, "Slide Push"),
        new(TransitionEffect.CurtainSplit, "Curtain Split"),
        new(TransitionEffect.DiamondIris, "Diamond Iris"),
        new(TransitionEffect.ScanlineGlitch, "Scanline Glitch"),
        new(TransitionEffect.NativeFade, "Windows Fade"),
        new(TransitionEffect.None, "None")
    ];

    private static readonly OptionItem<RotationMode>[] RotationOptions =
    [
        new(RotationMode.Off, "Off"),
        new(RotationMode.NoRepeats, "No Repeats"),
        new(RotationMode.Shuffle, "Shuffle"),
        new(RotationMode.InOrder, "In Order")
    ];

    private static readonly OptionItem<WallpaperFitMode>[] FitOptions =
    [
        new(WallpaperFitMode.Fill, "Fill"),
        new(WallpaperFitMode.Fit, "Fit"),
        new(WallpaperFitMode.Stretch, "Stretch"),
        new(WallpaperFitMode.Tile, "Tile"),
        new(WallpaperFitMode.Center, "Center"),
        new(WallpaperFitMode.Span, "Span")
    ];

    private static readonly OptionItem<AppThemeMode>[] ThemeOptions =
    [
        new(AppThemeMode.System, "Match Windows"),
        new(AppThemeMode.Dark, "Dark"),
        new(AppThemeMode.Light, "Light")
    ];

    private readonly ConfigService _config;
    private readonly LibraryService _library;
    private readonly WallpaperService _wallpaper;
    private readonly GlobalHotkeyService _hotkeys;
    private readonly UpdateService _updates;
    private readonly DiagnosticLogService _log;
    private readonly Action _openGallery;

    private List<OptionItem<string>> _monitorOptions = [];
    private ReleaseInfo? _latestRelease;
    private bool _loading = true;

    internal SettingsWindow(
        ConfigService config,
        LibraryService library,
        WallpaperService wallpaper,
        GlobalHotkeyService hotkeys,
        UpdateService updates,
        DiagnosticLogService log,
        Action openGallery)
    {
        InitializeComponent();
        _config = config;
        _library = library;
        _wallpaper = wallpaper;
        _hotkeys = hotkeys;
        _updates = updates;
        _log = log;
        _openGallery = openGallery;

        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;

        nint hwnd = WindowNative.GetWindowHandle(this);
        WindowId winId = Win32Interop.GetWindowIdFromWindow(hwnd);
        AppWindow appWin = AppWindow.GetFromWindowId(winId);
        appWin.Resize(new SizeInt32(980, 680));
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "gladius.ico");
        if (File.Exists(iconPath))
            appWin.SetIcon(iconPath);

        PopulateDropdowns();
        LoadFromConfig();
        NavView.SelectedItem = NavView.MenuItems[0];
        _loading = false;
    }

    private void PopulateDropdowns()
    {
        LayoutCombo.ItemsSource = LayoutOptions;
        BackdropCombo.ItemsSource = BackdropOptions;
        AccentCombo.ItemsSource = GladiusConfig.AccentPalettes;
        TransitionCombo.ItemsSource = TransitionOptions;
        RotationModeCombo.ItemsSource = RotationOptions;
        FitModeCombo.ItemsSource = FitOptions;
        ThemeCombo.ItemsSource = ThemeOptions;

        _monitorOptions = [new("all", "All Monitors")];
        foreach (MonitorTarget m in DesktopWallpaperCom.GetMonitors())
            _monitorOptions.Add(new(m.Index.ToString(), m.Label));
        MonitorCombo.ItemsSource = _monitorOptions;
    }

    private void LoadFromConfig()
    {
        GladiusConfig cfg = _config.Current;

        UpdateLibrarySummary();
        RecursiveToggle.IsOn = cfg.Recursive;
        MonitorCombo.SelectedItem = _monitorOptions.FirstOrDefault(o =>
            string.Equals(o.Value, cfg.TargetMonitor, StringComparison.OrdinalIgnoreCase)) ?? _monitorOptions[0];
        OnSelectCommandBox.Text = cfg.OnSelectCommand ?? string.Empty;

        LayoutCombo.SelectedItem = LayoutOptions.FirstOrDefault(o => o.Value == cfg.GalleryLayout) ?? LayoutOptions[0];
        BackdropCombo.SelectedItem = BackdropOptions.FirstOrDefault(o => o.Value == cfg.Backdrop) ?? BackdropOptions[0];
        VisibleTilesSlider.Value = cfg.NumberOfPictures;
        ShearToggle.IsOn = cfg.Shear;
        DimOpacitySlider.Value = cfg.DimOpacity;
        HintsToggle.IsOn = cfg.ShowHints;
        LoopGalleryToggle.IsOn = cfg.LoopGallery;

        int accentIdx = GladiusConfig.AccentPalettes
            .Select((p, i) => (p, i))
            .FirstOrDefault(x => string.Equals(x.p.Hex, cfg.BorderColor, StringComparison.OrdinalIgnoreCase)).i;
        AccentCombo.SelectedIndex = accentIdx;

        ReduceMemToggle.IsOn = cfg.ReduceMemoryWhenHidden;
        ReduceShadowsToggle.IsOn = cfg.ReduceCardShadows;
        LimitCardsToggle.IsOn = cfg.LimitVisibleCards;
        ExcludeFanToggle.IsOn = cfg.ExcludeFanFromCardLimit;
        ExcludeGridToggle.IsOn = cfg.ExcludeGridFromRandom;
        DontRepeatLayoutsToggle.IsOn = cfg.DontRepeatLayouts;
        FlatCardsToggle.IsOn = cfg.FlatGalleryCards;

        TransitionCombo.SelectedItem = TransitionOptions.FirstOrDefault(o => o.Value == cfg.TransitionEffect) ?? TransitionOptions[0];
        TransitionDurationSlider.Value = cfg.TransitionDurationSeconds;
        TransitionDurationLabel.Text = $"{cfg.TransitionDurationSeconds:0.0}s";

        RotationModeCombo.SelectedItem = RotationOptions.FirstOrDefault(o => o.Value == cfg.RotationMode) ?? RotationOptions[0];
        RotationIntervalBox.Value = cfg.RotationIntervalMinutes;
        FitModeCombo.SelectedItem = FitOptions.FirstOrDefault(o => o.Value == cfg.FitMode) ?? FitOptions[0];
        RotateOnLogonToggle.IsOn = cfg.RotateOnLogon;

        GalleryHotkeyBox.Text = cfg.Hotkey;
        NextHotkeyBox.Text = cfg.NextHotkey;
        ToggleRotationHotkeyBox.Text = cfg.ToggleRotationHotkey;
        CycleRotationModeHotkeyBox.Text = cfg.CycleRotationModeHotkey;
        SuppressFullscreenToggle.IsOn = cfg.SuppressHotkeysInFullscreen;
        UpdateHotkeyStatusBadges();

        RunAtStartupToggle.IsOn = cfg.RunAtStartup;
        StartMinimizedToggle.IsOn = cfg.StartMinimized;
        ShowTrayToggle.IsOn = cfg.ShowTrayIcon;
        ThemeCombo.SelectedItem = ThemeOptions.FirstOrDefault(o => o.Value == cfg.Theme) ?? ThemeOptions[0];
        AutoUpdateToggle.IsOn = cfg.AutoCheckUpdates;

        VersionText.Text = $"Version {AppInfo.Version}";
        ApplyTheme(cfg.Theme);
    }

    private void SaveToConfig()
    {
        if (_loading) return;

        GladiusConfig cfg = _config.Current;
        cfg.Recursive = RecursiveToggle.IsOn;
        if (MonitorCombo.SelectedItem is OptionItem<string> monOpt) cfg.TargetMonitor = monOpt.Value;
        cfg.OnSelectCommand = string.IsNullOrWhiteSpace(OnSelectCommandBox.Text) ? null : OnSelectCommandBox.Text.Trim();

        if (LayoutCombo.SelectedItem is OptionItem<GalleryLayout> layout) cfg.GalleryLayout = layout.Value;
        if (BackdropCombo.SelectedItem is OptionItem<OverlayBackdrop> bd) cfg.Backdrop = bd.Value;
        cfg.NumberOfPictures = (int)Math.Round(VisibleTilesSlider.Value);
        cfg.Shear = ShearToggle.IsOn;
        cfg.DimOpacity = Math.Round(DimOpacitySlider.Value, 2);
        cfg.ShowHints = HintsToggle.IsOn;
        cfg.LoopGallery = LoopGalleryToggle.IsOn;

        if (AccentCombo.SelectedItem is AccentPalette palette)
            cfg.BorderColor = palette.Hex;

        cfg.ReduceMemoryWhenHidden = ReduceMemToggle.IsOn;
        cfg.ReduceCardShadows = ReduceShadowsToggle.IsOn;
        cfg.LimitVisibleCards = LimitCardsToggle.IsOn;
        cfg.ExcludeFanFromCardLimit = ExcludeFanToggle.IsOn;
        cfg.ExcludeGridFromRandom = ExcludeGridToggle.IsOn;
        cfg.DontRepeatLayouts = DontRepeatLayoutsToggle.IsOn;
        cfg.FlatGalleryCards = FlatCardsToggle.IsOn;

        if (TransitionCombo.SelectedItem is OptionItem<TransitionEffect> fx) cfg.TransitionEffect = fx.Value;
        cfg.TransitionDurationSeconds = Math.Round(TransitionDurationSlider.Value, 1);
        TransitionDurationLabel.Text = $"{cfg.TransitionDurationSeconds:0.0}s";

        if (RotationModeCombo.SelectedItem is OptionItem<RotationMode> rm)
        {
            cfg.RotationMode = rm.Value;
            if (rm.Value != RotationMode.Off)
                cfg.LastActiveRotationMode = rm.Value;
        }
        if (!double.IsNaN(RotationIntervalBox.Value))
            cfg.RotationIntervalMinutes = (int)Math.Clamp(RotationIntervalBox.Value, 1, 1440);
        if (FitModeCombo.SelectedItem is OptionItem<WallpaperFitMode> fm) cfg.FitMode = fm.Value;
        cfg.RotateOnLogon = RotateOnLogonToggle.IsOn;

        cfg.SuppressHotkeysInFullscreen = SuppressFullscreenToggle.IsOn;
        cfg.RunAtStartup = RunAtStartupToggle.IsOn;
        cfg.StartMinimized = StartMinimizedToggle.IsOn;
        cfg.ShowTrayIcon = ShowTrayToggle.IsOn;
        if (ThemeCombo.SelectedItem is OptionItem<AppThemeMode> theme)
        {
            cfg.Theme = theme.Value;
            ApplyTheme(theme.Value);
        }
        cfg.AutoCheckUpdates = AutoUpdateToggle.IsOn;

        _config.Save(cfg);
    }

    private void ApplyTheme(AppThemeMode theme)
    {
        if (Content is FrameworkElement root)
        {
            root.RequestedTheme = theme switch
            {
                AppThemeMode.Dark => ElementTheme.Dark,
                AppThemeMode.Light => ElementTheme.Light,
                _ => ElementTheme.Default
            };
        }
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string tag)
            return;

        LibrarySection.Visibility = tag == "Library" ? Visibility.Visible : Visibility.Collapsed;
        GallerySection.Visibility = tag == "Gallery" ? Visibility.Visible : Visibility.Collapsed;
        TransitionsSection.Visibility = tag == "Transitions" ? Visibility.Visible : Visibility.Collapsed;
        RotationSection.Visibility = tag == "Rotation" ? Visibility.Visible : Visibility.Collapsed;
        ShortcutsSection.Visibility = tag == "Shortcuts" ? Visibility.Visible : Visibility.Collapsed;
        GeneralSection.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
        DiagnosticsSection.Visibility = tag == "Diagnostics" ? Visibility.Visible : Visibility.Collapsed;
        AboutSection.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;

        if (tag == "Diagnostics")
            RefreshDiagnosticsView();
    }

    private void OnSettingChanged(object sender, RoutedEventArgs e) => SaveToConfig();
    private void OnSliderChanged(object sender, Microsoft.UI.Xaml.Controls.Primitives.RangeBaseValueChangedEventArgs e) => SaveToConfig();
    private void OnNumberBoxChanged(NumberBox sender, NumberBoxValueChangedEventArgs args) => SaveToConfig();
    private void OnTextSettingLostFocus(object sender, RoutedEventArgs e) => SaveToConfig();

    private void OnHotkeyBoxLostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading) return;
        GladiusConfig cfg = _config.Current;

        string gText = GalleryHotkeyBox.Text.Trim();
        if (HotkeyParser.IsOff(gText))
            cfg.Hotkey = AppInfo.HotkeyOff;
        else if (HotkeyParser.Parse(gText) is { } parsedG)
        {
            cfg.Hotkey = parsedG.Canonical;
            GalleryHotkeyBox.Text = parsedG.Canonical;
        }

        string nText = NextHotkeyBox.Text.Trim();
        if (HotkeyParser.IsOff(nText))
            cfg.NextHotkey = AppInfo.HotkeyOff;
        else if (HotkeyParser.Parse(nText) is { } parsedN)
        {
            cfg.NextHotkey = parsedN.Canonical;
            NextHotkeyBox.Text = parsedN.Canonical;
        }

        string trText = ToggleRotationHotkeyBox.Text.Trim();
        if (HotkeyParser.IsOff(trText))
            cfg.ToggleRotationHotkey = AppInfo.HotkeyOff;
        else if (HotkeyParser.Parse(trText) is { } parsedTr)
        {
            cfg.ToggleRotationHotkey = parsedTr.Canonical;
            ToggleRotationHotkeyBox.Text = parsedTr.Canonical;
        }

        string crText = CycleRotationModeHotkeyBox.Text.Trim();
        if (HotkeyParser.IsOff(crText))
            cfg.CycleRotationModeHotkey = AppInfo.HotkeyOff;
        else if (HotkeyParser.Parse(crText) is { } parsedCr)
        {
            cfg.CycleRotationModeHotkey = parsedCr.Canonical;
            CycleRotationModeHotkeyBox.Text = parsedCr.Canonical;
        }

        _config.Save(cfg);
        UpdateHotkeyStatusBadges();
    }

    private void UpdateHotkeyStatusBadges()
    {
        GalleryHotkeyStatus.Text = HotkeyParser.IsOff(_config.Current.Hotkey)
            ? "Off"
            : (_hotkeys.GalleryHotkeyActive ? "Active" : "In use by another app");

        NextHotkeyStatus.Text = HotkeyParser.IsOff(_config.Current.NextHotkey)
            ? "Off"
            : (_hotkeys.NextHotkeyActive ? "Active" : "In use by another app");

        ToggleRotationHotkeyStatus.Text = HotkeyParser.IsOff(_config.Current.ToggleRotationHotkey)
            ? "Off"
            : (_hotkeys.ToggleRotationHotkeyActive ? "Active" : "In use by another app");

        CycleRotationModeHotkeyStatus.Text = HotkeyParser.IsOff(_config.Current.CycleRotationModeHotkey)
            ? "Off"
            : (_hotkeys.CycleRotationModeHotkeyActive ? "Active" : "In use by another app");
    }

    private void OnChooseFolderClicked(object sender, RoutedEventArgs e)
    {
        nint hwnd = WindowNative.GetWindowHandle(this);
        string? picked = FolderPickerService.PickFolder(hwnd, "Choose your wallpaper folder");
        if (string.IsNullOrWhiteSpace(picked))
            return;

        _config.Current.WallpaperPath = picked;
        _config.Current.HasCompletedSetup = true;
        _config.Save();
        UpdateLibrarySummary();
    }

    private void OnOpenFolderClicked(object sender, RoutedEventArgs e)
    {
        if (Directory.Exists(_config.Current.WallpaperPath))
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_config.Current.WallpaperPath}\"") { UseShellExecute = true });
    }

    private void UpdateLibrarySummary()
    {
        string path = _config.Current.WallpaperPath;
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            LibraryFolderCard.Description = "No folder selected yet. Gladius only reads your images and never moves or edits them.";
            return;
        }

        int count = _library.Scan(path, _config.Current.Recursive).Count;
        LibraryFolderCard.Description = $"{path} ({count} wallpaper{(count == 1 ? "" : "s")})";
    }

    private void OnOpenGalleryClicked(object sender, RoutedEventArgs e) => _openGallery();

    private void OnPreviewTransitionClicked(object sender, RoutedEventArgs e) =>
        _ = _wallpaper.ApplyNextWallpaperAsync(useNativeFadeOnly: false);

    private void RefreshDiagnosticsView()
    {
        IReadOnlyDictionary<LogSeverity, int> counts = _log.GetSeverityCounts();
        SeveritySummaryText.Text =
            $"Fatal: {counts[LogSeverity.Fatal]}  |  Errors: {counts[LogSeverity.Error]}  |  " +
            $"Warnings: {counts[LogSeverity.Warn]}  |  Info: {counts[LogSeverity.Info]}";

        IReadOnlyList<DiagnosticEntry> entries = _log.Snapshot();
        DiagnosticsOutputBox.Text = string.Join(Environment.NewLine, entries.Reverse().Take(250)
            .Select(e => $"[{e.Timestamp:HH:mm:ss}] [{e.Severity}] {e.Category}: {e.Message}"));
    }

    private void OnRefreshLogsClicked(object sender, RoutedEventArgs e) => RefreshDiagnosticsView();

    private void OnCopyLogsClicked(object sender, RoutedEventArgs e)
    {
        DataPackage pkg = new();
        pkg.SetText(_log.ExportAsJsonl());
        Clipboard.SetContent(pkg);
    }

    private void OnOpenLogsFolderClicked(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(_log.LogsDirectory);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_log.LogsDirectory}\"") { UseShellExecute = true });
    }

    private void OnClearLogsClicked(object sender, RoutedEventArgs e)
    {
        _log.ClearInMemory();
        RefreshDiagnosticsView();
    }

    private void OnDeepTracingToggled(object sender, RoutedEventArgs e) =>
        _log.DeepTracingEnabled = DeepTracingToggle.IsOn;

    private async void OnCheckUpdatesClicked(object sender, RoutedEventArgs e)
    {
        CheckUpdatesButton.IsEnabled = false;
        UpdateStatusText.Text = "Checking GitHub for updates...";
        try
        {
            _latestRelease = await _updates.CheckNowAsync(force: true);
            if (_latestRelease is null)
            {
                UpdateStatusText.Text = "Could not reach GitHub right now. Try again in a moment.";
                InstallUpdateButton.Visibility = Visibility.Collapsed;
                ReleaseNotesButton.Visibility = Visibility.Collapsed;
            }
            else if (UpdateService.IsNewer(_latestRelease.TagName))
            {
                UpdateStatusText.Text = $"Version {_latestRelease.TagName} is available (you are on {AppInfo.Version}).";
                InstallUpdateButton.Visibility = string.IsNullOrWhiteSpace(_latestRelease.InstallerDownloadUrl)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
                ReleaseNotesButton.Visibility = Visibility.Visible;
            }
            else
            {
                UpdateStatusText.Text = $"You are on the latest version ({AppInfo.Version}).";
                InstallUpdateButton.Visibility = Visibility.Collapsed;
                ReleaseNotesButton.Visibility = string.IsNullOrWhiteSpace(_latestRelease.Body)
                    ? Visibility.Collapsed
                    : Visibility.Visible;
            }
        }
        finally
        {
            CheckUpdatesButton.IsEnabled = true;
        }
    }

    private async void OnInstallUpdateClicked(object sender, RoutedEventArgs e)
    {
        if (_latestRelease is null)
            return;

        InstallUpdateButton.IsEnabled = false;
        CheckUpdatesButton.IsEnabled = false;
        UpdateProgressBar.Visibility = Visibility.Visible;
        UpdateProgressBar.Value = 0;
        UpdateStatusText.Text = $"Downloading Gladius {_latestRelease.TagName}...";

        try
        {
            Progress<double> progress = new(p => UpdateProgressBar.Value = p * 100.0);
            string setupPath = await _updates.DownloadAndVerifyInstallerAsync(_latestRelease, progress);
            UpdateStatusText.Text = "Download verified. Starting the installer...";
            UpdateService.LaunchInstaller(setupPath);
            Application.Current.Exit();
        }
        catch (Exception ex)
        {
            UpdateStatusText.Text = $"Could not finish the update: {ex.Message}";
            InstallUpdateButton.IsEnabled = true;
            CheckUpdatesButton.IsEnabled = true;
            UpdateProgressBar.Visibility = Visibility.Collapsed;
        }
    }

    private async void OnReleaseNotesClicked(object sender, RoutedEventArgs e)
    {
        if (_latestRelease is null || Content?.XamlRoot is null)
            return;

        ContentDialog dialog = new()
        {
            Title = $"Gladius {_latestRelease.TagName} release notes",
            Content = new ScrollViewer
            {
                MaxHeight = 360,
                Content = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(_latestRelease.Body) ? "No release notes were included for this version." : _latestRelease.Body,
                    TextWrapping = TextWrapping.Wrap
                }
            },
            CloseButtonText = "Close",
            XamlRoot = Content.XamlRoot
        };
        await dialog.ShowAsync();
    }
}
