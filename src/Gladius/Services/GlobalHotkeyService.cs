using Gladius.Core.Models;
using Gladius.Core.Services;
using Gladius.Interop;

namespace Gladius.Services;

internal sealed class GlobalHotkeyService : IDisposable
{
    private const int GalleryHotkeyId = 1;
    private const int NextHotkeyId = 2;
    private const uint WM_APP_REBIND = 0x8001;
    private const uint WM_APP_QUIT = 0x8002;

    private readonly DiagnosticLogService _log;
    private readonly Thread _messageThread;
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly Timer _fullscreenPoll;
    private readonly object _stateLock = new();

    private nint _hwnd;
    private ParsedHotkey? _galleryHotkey;
    private ParsedHotkey? _nextHotkey;
    private bool _suppressInFullscreen = true;
    private bool _currentlySuppressed;
    private bool _disposed;

    public bool GalleryHotkeyActive { get; private set; }
    public bool NextHotkeyActive { get; private set; }

    public event Action? GalleryHotkeyPressed;
    public event Action? NextHotkeyPressed;

    public GlobalHotkeyService(DiagnosticLogService log)
    {
        _log = log;
        _messageThread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "GladiusHotkeyLoop"
        };
        _messageThread.Start();
        _ready.Wait(TimeSpan.FromSeconds(3));

        _fullscreenPoll = new Timer(CheckFullscreenSuppression, null, TimeSpan.FromMilliseconds(500), TimeSpan.FromMilliseconds(450));
    }

    public void Configure(GladiusConfig cfg)
    {
        lock (_stateLock)
        {
            _galleryHotkey = HotkeyParser.Parse(cfg.Hotkey);
            _nextHotkey = HotkeyParser.Parse(cfg.NextHotkey);
            _suppressInFullscreen = cfg.SuppressHotkeysInFullscreen;
        }

        if (_hwnd != nint.Zero)
            Win32.PostMessageW(_hwnd, WM_APP_REBIND, 0, nint.Zero);
    }

    private void CheckFullscreenSuppression(object? _)
    {
        if (_disposed || _hwnd == nint.Zero)
            return;

        bool shouldSuppress;
        lock (_stateLock)
        {
            shouldSuppress = _suppressInFullscreen && Win32.IsForegroundAppFullscreenOrMaximized();
            if (shouldSuppress == _currentlySuppressed)
                return;
            _currentlySuppressed = shouldSuppress;
        }

        Win32.PostMessageW(_hwnd, WM_APP_REBIND, 0, nint.Zero);
    }

    private void MessageLoop()
    {
        _hwnd = Win32.CreateWindowExW(
            0, "STATIC", "GladiusHotkeyHost", 0,
            0, 0, 0, 0,
            Win32.HWND_MESSAGE, nint.Zero, nint.Zero, nint.Zero);

        _ready.Set();
        if (_hwnd == nint.Zero)
        {
            _log.Error("Hotkeys", "host_create_failed", "Failed to create hidden hotkey message window.");
            return;
        }

        while (Win32.GetMessageW(out Win32.MSG msg, _hwnd, 0, 0) > 0)
        {
            if (msg.message == WM_APP_QUIT)
                break;

            if (msg.message == WM_APP_REBIND)
            {
                RebindOnLoopThread();
                continue;
            }

            if (msg.message == Win32.WM_HOTKEY)
            {
                int id = (int)msg.wParam;
                _log.Info("Hotkeys", "pressed", id == GalleryHotkeyId ? "Gallery hotkey pressed." : "Next-wallpaper hotkey pressed.", "ok");
                if (id == GalleryHotkeyId)
                    GalleryHotkeyPressed?.Invoke();
                else if (id == NextHotkeyId)
                    NextHotkeyPressed?.Invoke();
            }
        }

        UnregisterAll();
        Win32.DestroyWindow(_hwnd);
        _hwnd = nint.Zero;
    }

    private void RebindOnLoopThread()
    {
        UnregisterAll();

        ParsedHotkey? gallery;
        ParsedHotkey? next;
        bool suppressed;
        lock (_stateLock)
        {
            gallery = _galleryHotkey;
            next = _nextHotkey;
            suppressed = _currentlySuppressed;
        }

        if (suppressed)
        {
            _log.Info("Hotkeys", "suppressed", "Global hotkeys temporarily suppressed while fullscreen app is active.", "suppressed");
            GalleryHotkeyActive = gallery is not null;
            NextHotkeyActive = next is not null;
            return;
        }

        if (gallery is not null)
        {
            GalleryHotkeyActive = Win32.RegisterHotKey(_hwnd, GalleryHotkeyId, gallery.Modifiers, gallery.VirtualKey);
            if (GalleryHotkeyActive)
                _log.Info("Hotkeys", "registered", $"Gallery hotkey {gallery.Canonical} registered.", "ok");
            else
                _log.Warn("Hotkeys", "register_conflict", $"Gallery hotkey {gallery.Canonical} is already in use by another app.");
        }
        else
        {
            GalleryHotkeyActive = false;
        }

        if (next is not null)
        {
            NextHotkeyActive = Win32.RegisterHotKey(_hwnd, NextHotkeyId, next.Modifiers, next.VirtualKey);
            if (!NextHotkeyActive)
                _log.Warn("Hotkeys", "register_conflict", $"Next-wallpaper hotkey {next.Canonical} is already in use by another app.");
        }
        else
        {
            NextHotkeyActive = false;
        }
    }

    private void UnregisterAll()
    {
        if (_hwnd == nint.Zero)
            return;
        Win32.UnregisterHotKey(_hwnd, GalleryHotkeyId);
        Win32.UnregisterHotKey(_hwnd, NextHotkeyId);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _fullscreenPoll.Dispose();
        if (_hwnd != nint.Zero)
            Win32.PostMessageW(_hwnd, WM_APP_QUIT, 0, nint.Zero);
        _messageThread.Join(TimeSpan.FromSeconds(1));
        _ready.Dispose();
    }
}
