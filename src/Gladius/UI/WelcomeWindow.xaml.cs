using Gladius.Core.Models;
using Gladius.Core.Services;
using Gladius.Services;
using Microsoft.UI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using WinRT.Interop;

namespace Gladius.UI;

public sealed partial class WelcomeWindow : Window
{
    private readonly ConfigService _config;
    private readonly LibraryService _library;
    private readonly Action<bool> _onCompleted;
    private string _selectedFolder = string.Empty;

    public WelcomeWindow(ConfigService config, LibraryService library, Action<bool> onCompleted)
    {
        InitializeComponent();
        _config = config;
        _library = library;
        _onCompleted = onCompleted;

        SystemBackdrop = new MicaBackdrop();
        ExtendsContentIntoTitleBar = true;

        nint hwnd = WindowNative.GetWindowHandle(this);
        WindowId winId = Win32Interop.GetWindowIdFromWindow(hwnd);
        AppWindow appWin = AppWindow.GetFromWindowId(winId);
        appWin.Resize(new SizeInt32(560, 440));
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "gladius.ico");
        if (File.Exists(iconPath))
            appWin.SetIcon(iconPath);
        CenterOnPrimaryDisplay(appWin);

        SubfoldersCheck.IsChecked = _config.Current.Recursive;
        StartupCheck.IsChecked = _config.Current.RunAtStartup;
        MinimizedCheck.IsChecked = _config.Current.StartMinimized;

        if (!string.IsNullOrWhiteSpace(_config.Current.WallpaperPath) && Directory.Exists(_config.Current.WallpaperPath))
            SetSelectedFolder(_config.Current.WallpaperPath);
    }

    private void OnBrowseClicked(object sender, RoutedEventArgs e)
    {
        nint hwnd = WindowNative.GetWindowHandle(this);
        string? picked = FolderPickerService.PickFolder(hwnd, "Choose your Gladius wallpapers folder");
        if (!string.IsNullOrWhiteSpace(picked))
            SetSelectedFolder(picked);
    }

    private void SetSelectedFolder(string folder)
    {
        _selectedFolder = folder;
        FolderBox.Text = folder;

        bool recursive = SubfoldersCheck.IsChecked ?? true;
        int count = _library.Scan(folder, recursive).Count;
        if (count > 0)
        {
            StatusText.Text = $"Found {count} wallpaper{(count == 1 ? "" : "s")} in this folder.";
            WarningBar.IsOpen = false;
            ContinueButton.IsEnabled = true;
        }
        else
        {
            StatusText.Text = "0 supported images found in this folder.";
            WarningBar.Title = "No wallpapers found yet";
            WarningBar.Message = "Pick another folder or add images to this folder before continuing.";
            WarningBar.IsOpen = true;
            ContinueButton.IsEnabled = false;
        }
    }

    private void OnContinueClicked(object sender, RoutedEventArgs e)
    {
        GladiusConfig cfg = _config.Current;
        cfg.WallpaperPath = _selectedFolder;
        cfg.Recursive = SubfoldersCheck.IsChecked ?? true;
        cfg.RunAtStartup = StartupCheck.IsChecked ?? true;
        cfg.StartMinimized = MinimizedCheck.IsChecked ?? true;
        cfg.HasCompletedSetup = true;
        _config.Save(cfg);
        StartupService.SetEnabled(cfg.RunAtStartup);

        _onCompleted(true);
        Close();
    }

    private void OnCancelClicked(object sender, RoutedEventArgs e)
    {
        _onCompleted(false);
        Close();
    }

    private static void CenterOnPrimaryDisplay(AppWindow appWin)
    {
        DisplayArea display = DisplayArea.GetFromWindowId(appWin.Id, DisplayAreaFallback.Primary);
        int x = display.WorkArea.X + (display.WorkArea.Width - appWin.Size.Width) / 2;
        int y = display.WorkArea.Y + (display.WorkArea.Height - appWin.Size.Height) / 2;
        appWin.Move(new PointInt32(x, y));
    }
}
