using H.NotifyIcon;
using H.NotifyIcon.Core;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Gladius.Services;

internal sealed class TrayService : IDisposable
{
    private readonly TaskbarIcon _trayIcon;
    private readonly MenuFlyoutItem _pauseRotationItem;
    private bool _disposed;

    public event Action? OpenGalleryRequested;
    public event Action? NextWallpaperRequested;
    public event Action? OpenSettingsRequested;
    public event Action? ToggleRotationPauseRequested;
    public event Action? ExitRequested;

    public TrayService()
    {
        MenuFlyout menu = new();

        MenuFlyoutItem openItem = new()
        {
            Text = "Open Gallery",
            Icon = new FontIcon { Glyph = "\uE8B9" }
        };
        openItem.Click += (_, _) => OpenGalleryRequested?.Invoke();

        MenuFlyoutItem nextItem = new()
        {
            Text = "Next Wallpaper",
            Icon = new FontIcon { Glyph = "\uE893" }
        };
        nextItem.Click += (_, _) => NextWallpaperRequested?.Invoke();

        MenuFlyoutItem settingsItem = new()
        {
            Text = "Settings",
            Icon = new FontIcon { Glyph = "\uE713" }
        };
        settingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke();

        _pauseRotationItem = new MenuFlyoutItem
        {
            Text = "Pause Rotation",
            Icon = new FontIcon { Glyph = "\uE769" }
        };
        _pauseRotationItem.Click += (_, _) => ToggleRotationPauseRequested?.Invoke();

        MenuFlyoutItem exitItem = new()
        {
            Text = "Exit Gladius",
            Icon = new FontIcon { Glyph = "\uE7E8" }
        };
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        menu.Items.Add(openItem);
        menu.Items.Add(nextItem);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(settingsItem);
        menu.Items.Add(_pauseRotationItem);
        menu.Items.Add(new MenuFlyoutSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new TaskbarIcon
        {
            ToolTipText = "Gladius — Wallpaper Switcher (Alt+W)",
            ContextFlyout = menu,
            ContextMenuMode = ContextMenuMode.SecondWindow,
            NoLeftClickDelay = true
        };

        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "gladius.ico");
        if (File.Exists(iconPath))
            _trayIcon.IconSource = new BitmapImage(new Uri(iconPath));

        _trayIcon.LeftClickCommand = new SimpleCommand(() => OpenGalleryRequested?.Invoke());
        _trayIcon.ForceCreate();
    }

    public void SetVisible(bool visible)
    {
        _trayIcon.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public void UpdateRotationPaused(bool paused)
    {
        _pauseRotationItem.Text = paused ? "Resume Rotation" : "Pause Rotation";
        _pauseRotationItem.Icon = new FontIcon { Glyph = paused ? "\uE768" : "\uE769" };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _trayIcon.Dispose();
    }

    private sealed class SimpleCommand(Action execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute();
    }
}
