using System.Collections.Concurrent;
using System.Numerics;
using Gladius.Core.Models;
using Gladius.Core.Services;
using Gladius.Interop;
using Gladius.Services;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Graphics.DirectX;
using Windows.System;
using Windows.UI;
using WinRT.Interop;

namespace Gladius.UI;

public sealed partial class GalleryOverlayWindow : Window
{
    private const float DragThreshold = 6f;

    private readonly ConfigService _config;
    private readonly LibraryService _library;
    private readonly ThumbCacheService _thumbs;
    private readonly WallpaperService _wallpaper;
    private readonly UpdateService _updates;
    private readonly DiagnosticLogService _log;
    private readonly LayoutEngine _layoutEngine = new();
    private readonly Action _openSettingsRequested;

    private static readonly TransitionEffect[] AllTransitions =
    [
        TransitionEffect.CircleReveal,
        TransitionEffect.Crossfade,
        TransitionEffect.WipeLeft,
        TransitionEffect.WipeRight,
        TransitionEffect.WipeUp,
        TransitionEffect.WipeDown,
        TransitionEffect.DiagonalWipe,
        TransitionEffect.Blinds,
        TransitionEffect.Dissolve,
        TransitionEffect.ZoomIn,
        TransitionEffect.ZoomOut,
        TransitionEffect.SlidePush,
        TransitionEffect.CurtainSplit,
        TransitionEffect.DiamondIris,
        TransitionEffect.ScanlineGlitch,
        TransitionEffect.NativeFade,
        TransitionEffect.None
    ];

    private readonly ConcurrentDictionary<string, CanvasBitmap> _bitmaps = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, byte> _loadingKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, AnimatedCardState> _animatedCards = [];
    private CanvasBitmap? _screenBackdrop;
    private byte[]? _pendingScreenPixels;
    private int _pendingScreenW;
    private int _pendingScreenH;

    private sealed class AnimatedCardState
    {
        public float CenterX;
        public float CenterY;
        public float Width;
        public float Height;
        public float Scale;
        public float RotationDegrees;
        public float ShearX;
        public float Opacity;
        public float SelectionGlow;
    }

    private IReadOnlyList<WallpaperItem> _items = [];
    private List<MonitorTarget> _monitors = [];
    private GalleryLayout _activeLayout = GalleryLayout.ShearedStrip;
    private int _selectedIndex;
    private float _scrollX;
    private float _targetScrollX;
    private float _scrollY;
    private float _targetScrollY;
    private LayoutViewportResult? _lastFrame;

    private bool _pointerDown;
    private bool _isDragging;
    private Point _dragOrigin;
    private float _dragStartScrollX;
    private float _dragStartScrollY;
    private bool _isPresented;
    private bool _isDismissing;
    private float _visibilityProgress;
    private CancellationTokenSource? _thumbCts;

    private nint _hwnd;
    private AppWindow? _appWindow;

    public bool IsPresented => _isPresented;

    internal GalleryOverlayWindow(
        ConfigService config,
        LibraryService library,
        ThumbCacheService thumbs,
        WallpaperService wallpaper,
        UpdateService updates,
        DiagnosticLogService log,
        Action openSettingsRequested)
    {
        InitializeComponent();
        GalleryCanvas.ClearColor = Colors.Transparent;
        GalleryCanvas.Paused = true;
        _config = config;
        _library = library;
        _thumbs = thumbs;
        _wallpaper = wallpaper;
        _updates = updates;
        _log = log;
        _openSettingsRequested = openSettingsRequested;

        ConfigureOverlayWindow();
        _config.ConfigChanged += _ => DispatcherQueue.TryEnqueue(ApplyBackdrop);
        Closed += (_, _) => ReleaseBitmaps();
    }

    private void ConfigureOverlayWindow()
    {
        _hwnd = WindowNative.GetWindowHandle(this);
        Microsoft.UI.WindowId winId = Win32Interop.GetWindowIdFromWindow(_hwnd);
        _appWindow = AppWindow.GetFromWindowId(winId);

        if (_appWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsAlwaysOnTop = true;
        }

        // WS_EX_TOOLWINDOW keeps komorebi and other tiling WMs from managing the overlay.
        Win32.SetToolWindow(_hwnd);
        Win32.ExtendTransparencyIntoClientArea(_hwnd);
        string iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "gladius.ico");
        if (File.Exists(iconPath))
            _appWindow.SetIcon(iconPath);
        ApplyBackdrop();
    }

    public bool PresentOnActiveMonitor()
    {
        GladiusConfig cfg = _config.Current;
        _items = _library.Scan(cfg.WallpaperPath, cfg.Recursive);
        if (_items.Count == 0)
            return false;

        ApplyBackdrop();
        _monitors = DesktopWallpaperCom.GetMonitors();
        _activeLayout = _layoutEngine.ResolveLayout(cfg);
        _selectedIndex = LibraryService.FindActiveWallpaperIndex(_items, _wallpaper.GetCurrentWallpaper());

        // Capture the live screen behind the active monitor BEFORE showing the overlay
        // so Win2D can render silky GPU-blurred Acrylic/Mica/MicaAlt/Dim/None with smooth blur-in animation.
        Win32.RECT mon = Win32.GetActiveMonitorBounds();
        _pendingScreenPixels = Win32.CaptureScreenBgra(mon);
        _pendingScreenW = mon.Width;
        _pendingScreenH = mon.Height;

        _appWindow?.MoveAndResize(new RectInt32(mon.Left, mon.Top, mon.Width, mon.Height));
        _appWindow?.Show();

        Win32.SetWindowPos(_hwnd, Win32.HWND_TOPMOST, mon.Left, mon.Top, mon.Width, mon.Height, Win32.SWP_SHOWWINDOW);
        Activate();
        Win32.SetForegroundWindow(_hwnd);
        FocusHost.Focus(FocusState.Programmatic);

        float w = (float)Math.Max(1, mon.Width);
        _targetScrollX = LayoutEngine.ComputeTargetScrollX(_activeLayout, _items.Count, _selectedIndex, w, cfg);
        _scrollX = _targetScrollX;
        _scrollY = 0f;
        _targetScrollY = 0f;
        _animatedCards.Clear();

        HintsRow.Visibility = cfg.ShowHints ? Visibility.Visible : Visibility.Collapsed;
        UpdateFooter();
        CheckPendingUpdateBadge();
        StartThumbnailStream();

        _isPresented = true;
        _isDismissing = false;
        _visibilityProgress = 0.01f;
        FooterPanel.Opacity = 0.0;
        GalleryCanvas.Paused = false;
        _log.Info("Gallery", "open", $"Opened {_activeLayout} with {_items.Count} wallpapers.", "ok");
        return true;
    }

    public void Dismiss()
    {
        if (!_isPresented || _isDismissing)
            return;

        _isDismissing = true;
    }

    private void CompleteDismissOnUiThread()
    {
        _isPresented = false;
        _isDismissing = false;
        _visibilityProgress = 0f;
        GalleryCanvas.Paused = true;
        _thumbCts?.Cancel();
        _appWindow?.Hide();

        if (_config.Current.ReduceMemoryWhenHidden)
            ReleaseBitmaps();
    }

    private void ApplyBackdrop()
    {
        // All 5 backdrops (Acrylic, Mica, MicaAlt, Dim, None) render directly in GPU Win2D
        // over the captured live desktop so blur smoothly animates in/out with zero DWM flicker.
        SystemBackdrop = null;
    }

    private void CheckPendingUpdateBadge()
    {
        ReleaseInfo? pending = _updates.GetPendingUpdate();
        if (pending is not null)
        {
            UpdateBadgeText.Text = $"Update {pending.TagName} available";
            UpdateBadgeText.Visibility = Visibility.Visible;
        }
        else
        {
            UpdateBadgeText.Visibility = Visibility.Collapsed;
        }
    }

    private void StartThumbnailStream()
    {
        _thumbCts?.Cancel();
        _thumbCts = new CancellationTokenSource();
        CancellationToken ct = _thumbCts.Token;

        // Prioritize thumbnails near the currently selected wallpaper first.
        List<WallpaperItem> ordered = _items
            .Select((item, idx) => (item, dist: Math.Abs(idx - _selectedIndex)))
            .OrderBy(x => x.dist)
            .Select(x => x.item)
            .ToList();

        _ = Task.Run(async () =>
        {
            foreach (WallpaperItem item in ordered)
            {
                if (ct.IsCancellationRequested)
                    break;
                if (_bitmaps.ContainsKey(item.CacheKey) || !_loadingKeys.TryAdd(item.CacheKey, 0))
                    continue;

                try
                {
                    string? thumbPath = await _thumbs.EnsureThumbnailAsync(item, ct).ConfigureAwait(false);
                    if (thumbPath is null || ct.IsCancellationRequested)
                        continue;

                    CanvasBitmap bmp = await CanvasBitmap.LoadAsync(GalleryCanvas, thumbPath).AsTask(ct).ConfigureAwait(false);
                    _bitmaps[item.CacheKey] = bmp;
                }
                catch
                {
                    // Missing/corrupt image keeps placeholder tile without crashing.
                }
                finally
                {
                    _loadingKeys.TryRemove(item.CacheKey, out _);
                }
            }
        }, ct);
    }

    private void ReleaseBitmaps()
    {
        foreach (var kv in _bitmaps)
        {
            try { kv.Value.Dispose(); } catch { }
        }
        _bitmaps.Clear();
        _loadingKeys.Clear();
        _screenBackdrop?.Dispose();
        _screenBackdrop = null;
    }

    private void OnCanvasCreateResources(CanvasAnimatedControl sender, CanvasCreateResourcesEventArgs args)
    {
        // Bitmaps stream in asynchronously per-tile so first paint is never blocked.
    }

    private void OnCanvasUpdate(ICanvasAnimatedControl sender, CanvasAnimatedUpdateEventArgs args)
    {
        if (!_isPresented || _items.Count == 0)
            return;

        float dt = Math.Clamp((float)args.Timing.ElapsedTime.TotalSeconds, 0.001f, 0.05f);

        // Smooth overlay fade-in (~180ms) and fade-out (~130ms) so it never pops in or out abruptly.
        if (_isDismissing)
        {
            _visibilityProgress = Math.Max(0f, _visibilityProgress - dt / 0.13f);
            float eased = _visibilityProgress * _visibilityProgress;
            DispatcherQueue.TryEnqueue(() => FooterPanel.Opacity = eased);
            if (_visibilityProgress <= 0.001f)
            {
                DispatcherQueue.TryEnqueue(CompleteDismissOnUiThread);
                return;
            }
        }
        else if (_visibilityProgress < 1f)
        {
            _visibilityProgress = Math.Min(1f, _visibilityProgress + dt / 0.18f);
            float inv = 1f - _visibilityProgress;
            float eased = 1f - inv * inv * inv;
            DispatcherQueue.TryEnqueue(() => FooterPanel.Opacity = eased);
        }

        float scrollLerp = 1f - MathF.Exp(-14f * dt);
        _scrollX += (_targetScrollX - _scrollX) * scrollLerp;
        _scrollY += (_targetScrollY - _scrollY) * scrollLerp;

        float w = (float)sender.Size.Width;
        float h = (float)sender.Size.Height;
        if (w <= 1f || h <= 1f)
            return;

        LayoutViewportResult target = LayoutEngine.Compute(
            _activeLayout, _items.Count, _selectedIndex, w, h, _scrollX, _scrollY, _config.Current);
        _lastFrame = target;

        float cardLerp = 1f - MathF.Exp(-16f * dt);
        foreach (LayoutCardFrame card in target.Cards)
        {
            float targetGlow = card.IsSelected ? 1f : 0f;
            if (!_animatedCards.TryGetValue(card.Index, out AnimatedCardState? state))
            {
                _animatedCards[card.Index] = new AnimatedCardState
                {
                    CenterX = card.CenterX,
                    CenterY = card.CenterY,
                    Width = card.Width,
                    Height = card.Height,
                    Scale = card.Scale * 0.92f,
                    RotationDegrees = card.RotationDegrees,
                    ShearX = card.ShearX,
                    Opacity = 0f,
                    SelectionGlow = targetGlow
                };
            }
            else
            {
                state.CenterX += (card.CenterX - state.CenterX) * cardLerp;
                state.CenterY += (card.CenterY - state.CenterY) * cardLerp;
                state.Width += (card.Width - state.Width) * cardLerp;
                state.Height += (card.Height - state.Height) * cardLerp;
                state.Scale += (card.Scale - state.Scale) * cardLerp;
                state.RotationDegrees += (card.RotationDegrees - state.RotationDegrees) * cardLerp;
                state.ShearX += (card.ShearX - state.ShearX) * cardLerp;
                state.Opacity += (card.Opacity - state.Opacity) * cardLerp;
                state.SelectionGlow += (targetGlow - state.SelectionGlow) * cardLerp;
            }
        }
    }

    private void OnCanvasDraw(ICanvasAnimatedControl sender, CanvasAnimatedDrawEventArgs args)
    {
        CanvasDrawingSession ds = args.DrawingSession;
        float w = (float)sender.Size.Width;
        float h = (float)sender.Size.Height;
        GladiusConfig cfg = _config.Current;

        float invVis = 1f - _visibilityProgress;
        float visEase = _isDismissing
            ? _visibilityProgress * _visibilityProgress
            : 1f - invVis * invVis * invVis;

        // Upload freshly captured desktop pixels to GPU on the first draw frame.
        if (_pendingScreenPixels is not null && _pendingScreenW > 0 && _pendingScreenH > 0)
        {
            _screenBackdrop?.Dispose();
            _screenBackdrop = CanvasBitmap.CreateFromBytes(
                sender, _pendingScreenPixels, _pendingScreenW, _pendingScreenH,
                DirectXPixelFormat.B8G8R8A8UIntNormalized);
            _pendingScreenPixels = null;
        }

        DrawLiveBackdrop(ds, w, h, cfg, visEase);

        if (_items.Count == 0)
            return;

        LayoutViewportResult frame = _lastFrame ?? LayoutEngine.Compute(
            _activeLayout, _items.Count, _selectedIndex, w, h, _scrollX, _scrollY, cfg);
        _lastFrame = frame;

        Color accent = ParseColor(cfg.BorderColor, Color.FromArgb(255, 205, 0, 0));
        float entryScale = 0.93f + 0.07f * visEase;

        foreach (LayoutCardFrame target in frame.Cards)
        {
            LayoutCardFrame renderCard = target;
            float glow = target.IsSelected ? 1f : 0f;
            if (_animatedCards.TryGetValue(target.Index, out AnimatedCardState? s))
            {
                renderCard = target with
                {
                    CenterX = s.CenterX,
                    CenterY = s.CenterY + (1f - visEase) * 18f,
                    Width = s.Width,
                    Height = s.Height,
                    Scale = s.Scale * entryScale,
                    RotationDegrees = s.RotationDegrees,
                    ShearX = s.ShearX,
                    Opacity = s.Opacity * visEase
                };
                glow = s.SelectionGlow * visEase;
            }
            DrawCard(ds, renderCard, _items[target.Index], accent, glow, cfg);
        }
    }

    private void DrawLiveBackdrop(CanvasDrawingSession ds, float w, float h, GladiusConfig cfg, float visEase)
    {
        Rect full = new(0, 0, w, h);
        if (_screenBackdrop is null)
        {
            byte fallbackAlpha = (byte)(cfg.DimOpacity * 255f * visEase);
            ds.FillRectangle(full, Color.FromArgb(fallbackAlpha, 12, 12, 16));
            return;
        }

        switch (cfg.Backdrop)
        {
            case OverlayBackdrop.Acrylic:
            {
                float blur = 26f * visEase;
                if (blur > 0.4f)
                {
                    using GaussianBlurEffect fx = new()
                    {
                        Source = _screenBackdrop,
                        BlurAmount = blur,
                        BorderMode = EffectBorderMode.Hard
                    };
                    ds.DrawImage(fx, full, _screenBackdrop.Bounds);
                }
                else
                {
                    ds.DrawImage(_screenBackdrop, full);
                }
                ds.FillRectangle(full, Color.FromArgb((byte)(76 * visEase), 16, 16, 22));
                break;
            }

            case OverlayBackdrop.Mica:
            {
                float blur = 60f * visEase;
                using GaussianBlurEffect fx = new()
                {
                    Source = _screenBackdrop,
                    BlurAmount = MathF.Max(0.1f, blur),
                    BorderMode = EffectBorderMode.Hard
                };
                ds.DrawImage(fx, full, _screenBackdrop.Bounds);
                ds.FillRectangle(full, Color.FromArgb((byte)(162 * visEase), 24, 24, 30));
                break;
            }

            case OverlayBackdrop.MicaAlt:
            {
                float blur = 64f * visEase;
                using GaussianBlurEffect fx = new()
                {
                    Source = _screenBackdrop,
                    BlurAmount = MathF.Max(0.1f, blur),
                    BorderMode = EffectBorderMode.Hard
                };
                ds.DrawImage(fx, full, _screenBackdrop.Bounds);
                ds.FillRectangle(full, Color.FromArgb((byte)(204 * visEase), 16, 16, 22));
                break;
            }

            case OverlayBackdrop.Dim:
                ds.DrawImage(_screenBackdrop, full);
                ds.FillRectangle(full, Color.FromArgb((byte)(cfg.DimOpacity * 255f * visEase), 0, 0, 0));
                break;

            case OverlayBackdrop.None:
                ds.DrawImage(_screenBackdrop, full);
                break;
        }
    }

    private void DrawCard(
        CanvasDrawingSession ds,
        LayoutCardFrame card,
        WallpaperItem item,
        Color accent,
        float selectionGlow,
        GladiusConfig cfg)
    {
        float cw = card.Width * card.Scale;
        float ch = card.Height * card.Scale;
        float halfW = cw * 0.5f;
        float halfH = ch * 0.5f;

        Matrix3x2 transform = Matrix3x2.Identity;
        if (MathF.Abs(card.ShearX) > 0.001f)
            transform *= new Matrix3x2(1f, 0f, card.ShearX, 1f, 0f, 0f);
        if (MathF.Abs(card.RotationDegrees) > 0.01f)
            transform *= Matrix3x2.CreateRotation(card.RotationDegrees * MathF.PI / 180f);
        transform *= Matrix3x2.CreateTranslation(card.CenterX, card.CenterY);

        ds.Transform = transform;
        Rect localRect = new(-halfW, -halfH, cw, ch);
        float radius = MathF.Abs(card.ShearX) > 0.001f ? 4f : 10f;

        // Subtle shadow behind focused or non-reduced cards.
        if (!cfg.ReduceCardShadows || card.IsSelected)
        {
            Rect shadowRect = new(-halfW + 4, -halfH + 8, cw, ch);
            byte shadowA = (byte)(card.Opacity * (card.IsSelected ? 140 : 75));
            ds.FillRoundedRectangle(shadowRect, radius, radius, Color.FromArgb(shadowA, 0, 0, 0));
        }

        using (CanvasGeometry clipGeom = CanvasGeometry.CreateRoundedRectangle(ds, localRect, radius, radius))
        using (ds.CreateLayer(card.Opacity, clipGeom))
        {
            if (_bitmaps.TryGetValue(item.CacheKey, out CanvasBitmap? bmp))
            {
                Rect srcRect = ComputeCoverSourceRect(bmp.SizeInPixels.Width, bmp.SizeInPixels.Height, cw, ch);
                ds.DrawImage(bmp, localRect, srcRect, 1f, CanvasImageInterpolation.HighQualityCubic);
            }
            else
            {
                ds.FillRectangle(localRect, Color.FromArgb(45, 255, 255, 255));
            }
        }

        if (selectionGlow > 0.05f)
        {
            Color glowAccent = Color.FromArgb((byte)(255 * Math.Clamp(selectionGlow, 0f, 1f)), accent.R, accent.G, accent.B);
            ds.DrawRoundedRectangle(localRect, radius, radius, glowAccent, 2.0f + 1.8f * selectionGlow);
        }
        else
        {
            ds.DrawRoundedRectangle(localRect, radius, radius, Color.FromArgb((byte)(card.Opacity * 48), 255, 255, 255), 1f);
        }

        ds.Transform = Matrix3x2.Identity;
    }

    private static Rect ComputeCoverSourceRect(uint srcW, uint srcH, float dstW, float dstH)
    {
        double srcAr = (double)srcW / Math.Max(1u, srcH);
        double dstAr = dstW / Math.Max(1f, dstH);

        if (srcAr > dstAr)
        {
            double cropW = srcH * dstAr;
            return new Rect((srcW - cropW) * 0.5, 0, cropW, srcH);
        }
        else
        {
            double cropH = srcW / dstAr;
            return new Rect(0, (srcH - cropH) * 0.5, srcW, cropH);
        }
    }

    private void OnRootKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (!_isPresented || _items.Count == 0)
            return;

        bool shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
            .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);

        switch (e.Key)
        {
            case VirtualKey.Right:
            case VirtualKey.J:
            case VirtualKey.L:
                MoveSelection(1);
                e.Handled = true;
                break;

            case VirtualKey.Left:
            case VirtualKey.K:
            case VirtualKey.H:
                MoveSelection(-1);
                e.Handled = true;
                break;

            case VirtualKey.Down when _activeLayout == GalleryLayout.Grid:
                MoveSelection(_lastFrame?.GridColumns ?? 4);
                e.Handled = true;
                break;

            case VirtualKey.Up when _activeLayout == GalleryLayout.Grid:
                MoveSelection(-(_lastFrame?.GridColumns ?? 4));
                e.Handled = true;
                break;

            case VirtualKey.D:
            case VirtualKey.PageDown:
                MoveSelection(_activeLayout == GalleryLayout.Grid ? (_lastFrame?.GridColumns ?? 4) * 2 : _config.Current.NumberOfPictures);
                e.Handled = true;
                break;

            case VirtualKey.U:
            case VirtualKey.PageUp:
                MoveSelection(-(_activeLayout == GalleryLayout.Grid ? (_lastFrame?.GridColumns ?? 4) * 2 : _config.Current.NumberOfPictures));
                e.Handled = true;
                break;

            case VirtualKey.Home:
                SelectIndex(0);
                e.Handled = true;
                break;

            case VirtualKey.End:
                SelectIndex(_items.Count - 1);
                e.Handled = true;
                break;

            case VirtualKey.Tab:
                _activeLayout = LayoutEngine.CycleLayout(_activeLayout, shift ? -1 : 1);
                RecenterScroll();
                UpdateFooter();
                e.Handled = true;
                break;

            case VirtualKey.T:
                CycleTransitionEffect(shift ? -1 : 1);
                e.Handled = true;
                break;

            case VirtualKey.M:
                CycleTargetMonitor(shift ? -1 : 1);
                e.Handled = true;
                break;

            case VirtualKey.R:
                ReloadLibrary();
                e.Handled = true;
                break;

            case VirtualKey.S:
                Dismiss();
                _openSettingsRequested();
                e.Handled = true;
                break;

            case VirtualKey.Space:
            case VirtualKey.Enter:
                ApplySelectedAndDismiss();
                e.Handled = true;
                break;

            case VirtualKey.Escape:
                Dismiss();
                e.Handled = true;
                break;
        }
    }

    private void OnPointerWheelChanged(object sender, PointerRoutedEventArgs e)
    {
        if (!_isPresented || _items.Count == 0)
            return;

        int delta = e.GetCurrentPoint(RootGrid).Properties.MouseWheelDelta;
        if (delta == 0)
            return;

        // Scrolling the mouse wheel selects wallpapers smoothly in every layout, including Grid.
        MoveSelection(delta > 0 ? -1 : 1);
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (!_isPresented)
            return;

        _pointerDown = true;
        _isDragging = false;
        _dragOrigin = e.GetCurrentPoint(RootGrid).Position;
        _dragStartScrollX = _targetScrollX;
        _dragStartScrollY = _targetScrollY;
        RootGrid.CapturePointer(e.Pointer);
    }

    private void OnPointerMoved(object sender, PointerRoutedEventArgs e)
    {
        if (!_pointerDown || _lastFrame is null)
            return;

        Point pos = e.GetCurrentPoint(RootGrid).Position;
        float dx = (float)(pos.X - _dragOrigin.X);
        float dy = (float)(pos.Y - _dragOrigin.Y);
        if (MathF.Abs(dx) > DragThreshold || MathF.Abs(dy) > DragThreshold)
            _isDragging = true;

        if (!_isDragging)
            return;

        if (_activeLayout == GalleryLayout.Grid)
        {
            _targetScrollY = Math.Clamp(_dragStartScrollY - dy, 0f, _lastFrame.MaxScrollY);
            _scrollY = _targetScrollY;
        }
        else if (_activeLayout == GalleryLayout.ShearedStrip && _lastFrame.MaxScrollX > 0f)
        {
            _targetScrollX = Math.Clamp(_dragStartScrollX - dx, 0f, _lastFrame.MaxScrollX);
            _scrollX = _targetScrollX;
        }
    }

    private void OnPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        if (!_pointerDown)
            return;

        Point pos = e.GetCurrentPoint(RootGrid).Position;
        bool wasClick = !_isDragging;
        _pointerDown = false;
        _isDragging = false;
        RootGrid.ReleasePointerCapture(e.Pointer);

        if (!wasClick || _lastFrame is null)
            return;

        // Hit-test cards from topmost ZOrder down so overlapping Carousel/Fan/Depth cards select accurately.
        for (int i = _lastFrame.Cards.Count - 1; i >= 0; i--)
        {
            LayoutCardFrame card = _lastFrame.Cards[i];
            float halfW = card.Width * card.Scale * 0.5f;
            float halfH = card.Height * card.Scale * 0.5f;
            if (pos.X >= card.CenterX - halfW && pos.X <= card.CenterX + halfW &&
                pos.Y >= card.CenterY - halfH && pos.Y <= card.CenterY + halfH)
            {
                _selectedIndex = card.Index;
                UpdateFooter();
                ApplySelectedAndDismiss();
                return;
            }
        }

        // Clicking empty dimmed backdrop dismisses the overlay cleanly.
        Dismiss();
    }

    private void MoveSelection(int delta)
    {
        if (_items.Count == 0)
            return;

        int next = _selectedIndex + delta;
        if (_config.Current.LoopGallery)
            next = ((next % _items.Count) + _items.Count) % _items.Count;
        else
            next = Math.Clamp(next, 0, _items.Count - 1);

        SelectIndex(next);
    }

    private void SelectIndex(int index)
    {
        if (_items.Count == 0)
            return;
        _selectedIndex = Math.Clamp(index, 0, _items.Count - 1);
        RecenterScroll();
        UpdateFooter();
    }

    private void RecenterScroll()
    {
        float w = (float)Math.Max(1, GalleryCanvas.Size.Width);
        float h = (float)Math.Max(1, GalleryCanvas.Size.Height);
        _targetScrollX = LayoutEngine.ComputeTargetScrollX(_activeLayout, _items.Count, _selectedIndex, w, _config.Current);

        if (_activeLayout == GalleryLayout.Grid && _lastFrame is not null && _lastFrame.MaxScrollY > 0f)
        {
            int cols = Math.Max(1, _lastFrame.GridColumns);
            int row = _selectedIndex / cols;
            float marginX = Math.Max(48f, w * 0.06f);
            float cardW = (Math.Max(200f, w - marginX * 2f) - 18f * (cols - 1)) / cols;
            float rowStep = cardW * 9f / 16f + 18f;
            float targetY = 72f + row * rowStep - h * 0.35f;
            _targetScrollY = Math.Clamp(targetY, 0f, _lastFrame.MaxScrollY);
        }
    }

    private void CycleTransitionEffect(int delta)
    {
        int idx = Array.IndexOf(AllTransitions, _config.Current.TransitionEffect);
        if (idx < 0) idx = 0;
        int next = ((idx + delta) % AllTransitions.Length + AllTransitions.Length) % AllTransitions.Length;
        _config.Current.TransitionEffect = AllTransitions[next];
        _config.Save();
        UpdateFooter();
    }

    private void CycleTargetMonitor(int delta)
    {
        if (_monitors.Count < 2)
            return;

        // Options: "all", "0", "1", ...
        List<string> choices = ["all"];
        for (int i = 0; i < _monitors.Count; i++)
            choices.Add(i.ToString());

        int cur = choices.FindIndex(c => string.Equals(c, _config.Current.TargetMonitor, StringComparison.OrdinalIgnoreCase));
        if (cur < 0) cur = 0;
        int next = ((cur + delta) % choices.Count + choices.Count) % choices.Count;

        _config.Current.TargetMonitor = choices[next];
        _config.Save();
        UpdateFooter();
    }

    private void ReloadLibrary()
    {
        GladiusConfig cfg = _config.Current;
        _items = _library.Scan(cfg.WallpaperPath, cfg.Recursive);
        _selectedIndex = Math.Clamp(_selectedIndex, 0, Math.Max(0, _items.Count - 1));
        RecenterScroll();
        UpdateFooter();
        StartThumbnailStream();
    }

    private void ApplySelectedAndDismiss()
    {
        if (_items.Count == 0)
            return;

        WallpaperItem chosen = _items[_selectedIndex];
        Dismiss();
        _ = _wallpaper.ApplyWallpaperAsync(chosen.FullPath);
    }

    private void UpdateFooter()
    {
        if (_items.Count == 0)
            return;
        FileNameText.Text = _items[_selectedIndex].FileName;
        CounterText.Text = $"{_selectedIndex + 1} / {_items.Count}";
        LayoutPillText.Text = _activeLayout switch
        {
            GalleryLayout.ShearedStrip => "STRIP",
            GalleryLayout.Carousel => "CAROUSEL",
            GalleryLayout.Depth => "DEPTH",
            GalleryLayout.Fan => "FAN",
            GalleryLayout.Grid => "GRID",
            _ => _activeLayout.ToString().ToUpperInvariant()
        };
        TransitionPillText.Text = _config.Current.TransitionEffect switch
        {
            TransitionEffect.CircleReveal => "CIRCLE REVEAL",
            TransitionEffect.Crossfade => "CROSSFADE",
            TransitionEffect.WipeLeft => "WIPE LEFT",
            TransitionEffect.WipeRight => "WIPE RIGHT",
            TransitionEffect.WipeUp => "WIPE UP",
            TransitionEffect.WipeDown => "WIPE DOWN",
            TransitionEffect.DiagonalWipe => "DIAGONAL WIPE",
            TransitionEffect.Blinds => "BLINDS",
            TransitionEffect.Dissolve => "DISSOLVE",
            TransitionEffect.ZoomIn => "ZOOM IN",
            TransitionEffect.ZoomOut => "ZOOM OUT",
            TransitionEffect.SlidePush => "SLIDE PUSH",
            TransitionEffect.CurtainSplit => "CURTAIN SPLIT",
            TransitionEffect.DiamondIris => "DIAMOND IRIS",
            TransitionEffect.ScanlineGlitch => "SCANLINE GLITCH",
            TransitionEffect.NativeFade => "WINDOWS FADE",
            TransitionEffect.None => "NO TRANSITION",
            _ => _config.Current.TransitionEffect.ToString().ToUpperInvariant()
        };

        bool multiMonitor = _monitors.Count > 1;
        MonitorPillBorder.Visibility = multiMonitor ? Visibility.Visible : Visibility.Collapsed;
        MonitorHintItem.Visibility = multiMonitor ? Visibility.Visible : Visibility.Collapsed;
        if (multiMonitor)
        {
            MonitorTarget? target = DesktopWallpaperCom.ResolveTargetMonitor(_config.Current.TargetMonitor);
            MonitorPillText.Text = target is null ? "ALL MONITORS" : $"MONITOR {target.Index + 1}";
        }
    }

    private static Color ParseColor(string hex, Color fallback)
    {
        try
        {
            string s = hex.Trim().TrimStart('#');
            if (s.Length == 6)
            {
                byte r = Convert.ToByte(s[0..2], 16);
                byte g = Convert.ToByte(s[2..4], 16);
                byte b = Convert.ToByte(s[4..6], 16);
                return Color.FromArgb(255, r, g, b);
            }
        }
        catch { }
        return fallback;
    }
}
