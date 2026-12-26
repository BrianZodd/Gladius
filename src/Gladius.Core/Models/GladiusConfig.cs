using System.Text.Json.Serialization;

namespace Gladius.Core.Models;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum GalleryLayout
{
    ShearedStrip,
    Carousel,
    Depth,
    Fan,
    Grid,
    Random
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TransitionEffect
{
    None,
    NativeFade,
    Crossfade,
    CircleReveal,
    WipeLeft,
    WipeRight,
    WipeUp,
    WipeDown,
    DiagonalWipe,
    Blinds,
    Dissolve,
    ZoomIn,
    ZoomOut,
    SlidePush,
    CurtainSplit,
    DiamondIris,
    ScanlineGlitch
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum RotationMode
{
    Off,
    NoRepeats,
    Shuffle,
    InOrder
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum WallpaperFitMode
{
    Fill,
    Fit,
    Stretch,
    Tile,
    Center,
    Span
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum OverlayBackdrop
{
    Acrylic,
    Mica,
    MicaAlt,
    Dim,
    None
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AppThemeMode
{
    System,
    Dark,
    Light
}

public sealed record AccentPalette(string Name, string Hex);

public sealed class GladiusConfig
{
    public static readonly IReadOnlyList<AccentPalette> AccentPalettes =
    [
        new("Gladius Crimson", "#CD0000"),
        new("Terracotta",      "#C27B63"),
        new("Indigo",          "#6F83B7"),
        new("Coral",           "#E06C75"),
        new("Emerald",         "#4CAF84"),
        new("Amber",           "#E5C07B"),
        new("Sky",             "#61AFEF"),
        new("Violet",          "#9B72CF"),
        new("Cyan",            "#56B6C2"),
        new("Rose",            "#E85D75"),
        new("Slate",           "#94A3B8"),
        new("Pure White",      "#FFFFFF")
    ];

    // Library
    [JsonPropertyName("wallpaper_path")]
    public string WallpaperPath { get; set; } = string.Empty;

    [JsonPropertyName("recursive")]
    public bool Recursive { get; set; } = true;

    [JsonPropertyName("on_select_command")]
    public string? OnSelectCommand { get; set; }

    [JsonPropertyName("target_monitor")]
    public string TargetMonitor { get; set; } = "all";

    // Gallery appearance & layouts
    [JsonPropertyName("gallery_layout")]
    public GalleryLayout GalleryLayout { get; set; } = GalleryLayout.ShearedStrip;

    [JsonPropertyName("number_of_pictures")]
    public int NumberOfPictures { get; set; } = 7;

    [JsonPropertyName("shear")]
    public bool Shear { get; set; } = true;

    [JsonPropertyName("border_color")]
    public string BorderColor { get; set; } = "#CD0000";

    [JsonPropertyName("backdrop")]
    public OverlayBackdrop Backdrop { get; set; } = OverlayBackdrop.Acrylic;

    [JsonPropertyName("dim_opacity")]
    public double DimOpacity { get; set; } = 0.7;

    [JsonPropertyName("show_hints")]
    public bool ShowHints { get; set; } = true;

    [JsonPropertyName("loop_gallery")]
    public bool LoopGallery { get; set; } = true;

    [JsonPropertyName("theme")]
    public AppThemeMode Theme { get; set; } = AppThemeMode.System;

    // Advanced gallery & performance options (WallFlip parity)
    [JsonPropertyName("reduce_memory_when_hidden")]
    public bool ReduceMemoryWhenHidden { get; set; } = true;

    [JsonPropertyName("reduce_card_shadows")]
    public bool ReduceCardShadows { get; set; } = true;

    [JsonPropertyName("limit_visible_cards")]
    public bool LimitVisibleCards { get; set; } = true;

    [JsonPropertyName("exclude_fan_from_card_limit")]
    public bool ExcludeFanFromCardLimit { get; set; } = true;

    [JsonPropertyName("exclude_grid_from_random")]
    public bool ExcludeGridFromRandom { get; set; } = true;

    [JsonPropertyName("dont_repeat_layouts")]
    public bool DontRepeatLayouts { get; set; } = true;

    [JsonPropertyName("flat_gallery_cards")]
    public bool FlatGalleryCards { get; set; } = false;

    [JsonPropertyName("cache_batch_size")]
    public int CacheBatchSize { get; set; } = 8;

    // Transitions
    [JsonPropertyName("transition_effect")]
    public TransitionEffect TransitionEffect { get; set; } = TransitionEffect.CircleReveal;

    [JsonPropertyName("transition_duration_seconds")]
    public double TransitionDurationSeconds { get; set; } = 0.9;

    // Rotation & wallpaper fit
    [JsonPropertyName("fit_mode")]
    public WallpaperFitMode FitMode { get; set; } = WallpaperFitMode.Fill;

    [JsonPropertyName("rotation_mode")]
    public RotationMode RotationMode { get; set; } = RotationMode.Off;

    [JsonPropertyName("last_active_rotation_mode")]
    public RotationMode LastActiveRotationMode { get; set; } = RotationMode.NoRepeats;

    [JsonPropertyName("rotation_interval_minutes")]
    public int RotationIntervalMinutes { get; set; } = 30;

    [JsonPropertyName("rotate_on_logon")]
    public bool RotateOnLogon { get; set; } = false;

    // Shortcuts
    [JsonPropertyName("hotkey")]
    public string Hotkey { get; set; } = AppInfo.DefaultGalleryHotkey;

    [JsonPropertyName("next_hotkey")]
    public string NextHotkey { get; set; } = AppInfo.DefaultNextHotkey;

    [JsonPropertyName("toggle_rotation_hotkey")]
    public string ToggleRotationHotkey { get; set; } = AppInfo.DefaultToggleRotationHotkey;

    [JsonPropertyName("cycle_rotation_mode_hotkey")]
    public string CycleRotationModeHotkey { get; set; } = AppInfo.DefaultCycleRotationModeHotkey;

    [JsonPropertyName("suppress_hotkeys_in_fullscreen")]
    public bool SuppressHotkeysInFullscreen { get; set; } = true;

    // Startup & tray
    [JsonPropertyName("run_at_startup")]
    public bool RunAtStartup { get; set; } = true;

    [JsonPropertyName("start_minimized")]
    public bool StartMinimized { get; set; } = true;

    [JsonPropertyName("show_tray_icon")]
    public bool ShowTrayIcon { get; set; } = true;

    [JsonPropertyName("auto_check_updates")]
    public bool AutoCheckUpdates { get; set; } = true;

    [JsonPropertyName("has_completed_setup")]
    public bool HasCompletedSetup { get; set; } = false;

    public GladiusConfig Clone() => (GladiusConfig)MemberwiseClone();

    public void Sanitize()
    {
        NumberOfPictures = Math.Clamp(NumberOfPictures, 3, 15);
        DimOpacity = Math.Clamp(DimOpacity, 0.0, 1.0);
        CacheBatchSize = Math.Clamp(CacheBatchSize, 1, 32);
        TransitionDurationSeconds = Math.Clamp(Math.Round(TransitionDurationSeconds, 2), 0.2, 3.0);
        RotationIntervalMinutes = Math.Clamp(RotationIntervalMinutes, 1, 1440);

        if (string.IsNullOrWhiteSpace(BorderColor) || !BorderColor.StartsWith('#'))
            BorderColor = "#CD0000";

        if (string.IsNullOrWhiteSpace(Hotkey))
            Hotkey = AppInfo.DefaultGalleryHotkey;

        if (string.IsNullOrWhiteSpace(NextHotkey))
            NextHotkey = AppInfo.DefaultNextHotkey;

        if (string.IsNullOrWhiteSpace(ToggleRotationHotkey))
            ToggleRotationHotkey = AppInfo.DefaultToggleRotationHotkey;

        if (string.IsNullOrWhiteSpace(CycleRotationModeHotkey))
            CycleRotationModeHotkey = AppInfo.DefaultCycleRotationModeHotkey;

        if (LastActiveRotationMode == RotationMode.Off)
            LastActiveRotationMode = RotationMode.NoRepeats;

        if (!string.IsNullOrWhiteSpace(WallpaperPath))
            WallpaperPath = WallpaperPath.Trim();
    }
}
