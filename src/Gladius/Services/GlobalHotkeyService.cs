using Gladius.Core.Models;
using Gladius.Core.Services;
using Gladius.Interop;

namespace Gladius.Services;

internal sealed class GlobalHotkeyService : IDisposable
{
    private const int GalleryHotkeyId = 1;
    private const int NextHotkeyId = 2;
    private const int ToggleRotationHotkeyId = 3;
    private const int CycleRotationModeHotkeyId = 4;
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
    private ParsedHotkey? _toggleRotationHotkey;
    private ParsedHotkey? _cycleRotationModeHotkey;
    private bool _suppressInFullscreen = true;
    private bool _currentlySuppressed;
    private bool _disposed;

    public bool GalleryHotkeyActive { get; private set; }
    public bool NextHotkeyActive { get; private set; }
    public bool ToggleRotationHotkeyActive { get; private set; }
    public bool CycleRotationModeHotkeyActive { get; private set; }

    public event Action? GalleryHotkeyPressed;
    public event Action? NextHotkeyPressed;
    public event Action? ToggleRotationHotkeyPressed;
    public event Action? CycleRotationModeHotkeyPressed;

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
            _toggleRotationHotkey = HotkeyParser.Parse(cfg.ToggleRotationHotkey);
            _cycleRotationModeHotkey = HotkeyParser.Parse(cfg.CycleRotationModeHotkey);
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
                switch (id)
                {
                    case GalleryHotkeyId:
                        _log.Info("Hotkeys", "pressed", "Gallery hotkey pressed.", "ok");
                        GalleryHotkeyPressed?.Invoke();
                        break;
                    case NextHotkeyId:
                        _log.Info("Hotkeys", "pressed", "Next-wallpaper hotkey pressed.", "ok");
                        NextHotkeyPressed?.Invoke();
                        break;
                    case ToggleRotationHotkeyId:
                        _log.Info("Hotkeys", "pressed", "Toggle-rotation hotkey pressed.", "ok");
                        ToggleRotationHotkeyPressed?.Invoke();
                        break;
                    case CycleRotationModeHotkeyId:
                        _log.Info("Hotkeys", "pressed", "Cycle-rotation-mode hotkey pressed.", "ok");
                        CycleRotationModeHotkeyPressed?.Invoke();
                        break;
                }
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
        ParsedHotkey? toggleRot;
        ParsedHotkey? cycleRot;
        bool suppressed;
        lock (_stateLock)
        {
            gallery = _galleryHotkey;
            next = _nextHotkey;
            toggleRot = _toggleRotationHotkey;
            cycleRot = _cycleRotationModeHotkey;
            suppressed = _currentlySuppressed;
        }

        if (suppressed)
        {
            _log.Info("Hotkeys", "suppressed", "Global hotkeys temporarily paused while a fullscreen app is active.", "suppressed");
            GalleryHotkeyActive = gallery is not null;
            NextHotkeyActive = next is not null;
            ToggleRotationHotkeyActive = toggleRot is not null;
            CycleRotationModeHotkeyActive = cycleRot is not null;
            return;
        }

        GalleryHotkeyActive = RegisterOne(GalleryHotkeyId, gallery, "Gallery");
        NextHotkeyActive = RegisterOne(NextHotkeyId, next, "Next wallpaper");
        ToggleRotationHotkeyActive = RegisterOne(ToggleRotationHotkeyId, toggleRot, "Toggle rotation");
        CycleRotationModeHotkeyActive = RegisterOne(CycleRotationModeHotkeyId, cycleRot, "Cycle rotation mode");
    }

    private bool RegisterOne(int id, ParsedHotkey? hk, string label)
    {
        if (hk is null)
            return false;

        bool ok = Win32.RegisterHotKey(_hwnd, id, hk.Modifiers, hk.VirtualKey);
        if (ok)
            _log.Info("Hotkeys", "registered", $"{label} hotkey {hk.Canonical} registered.", "ok");
        else
            _log.Warn("Hotkeys", "register_conflict", $"{label} hotkey {hk.Canonical} is already in use by another app.");
        return ok;
    }

    private void UnregisterAll()
    {
        if (_hwnd == nint.Zero)
            return;
        Win32.UnregisterHotKey(_hwnd, GalleryHotkeyId);
        Win32.UnregisterHotKey(_hwnd, NextHotkeyId);
        Win32.UnregisterHotKey(_hwnd, ToggleRotationHotkeyId);
        Win32.UnregisterHotKey(_hwnd, CycleRotationModeHotkeyId);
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
