using System.Diagnostics;
using System.Numerics;
using Gladius.Core.Models;
using Gladius.Core.Services;
using Gladius.Interop;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Geometry;
using Microsoft.Graphics.Canvas.UI;
using Microsoft.Graphics.Canvas.UI.Xaml;
using Microsoft.UI;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Windows.Foundation;
using Windows.Graphics;
using Windows.UI;
using WinRT.Interop;

namespace Gladius.Services;

internal sealed class DesktopTransitionService
{
    private readonly DispatcherQueue _dispatcher;
    private readonly DiagnosticLogService _log;

    public DesktopTransitionService(DispatcherQueue dispatcher, DiagnosticLogService log)
    {
        _dispatcher = dispatcher;
        _log = log;
    }

    public async Task<bool> RunTransitionAsync(
        string oldWallpaperPath,
        string newWallpaperPath,
        TransitionEffect effect,
        TimeSpan duration,
        Func<Task<bool>> applyWallpaperUnderneath,
        Win32.RECT? singleMonitorBounds = null)
    {
        nint workerW = Win32.FindOrSpawnDesktopWorkerW();
        if (workerW == nint.Zero)
        {
            _log.Warn("Transitions", "workerw_unavailable", "Desktop WorkerW layer unavailable; falling back to direct wallpaper apply.");
            return false;
        }

        List<Win32.RECT> monitors = singleMonitorBounds is { } b
            ? [b]
            : Win32.GetAllMonitorBounds();
        if (monitors.Count == 0)
            return false;

        _log.Info("Transitions", "started", $"Playing {effect} ({duration.TotalSeconds:0.0}s) on WorkerW 0x{workerW:X} across {monitors.Count} monitor(s).", "ok");
        TaskCompletionSource<bool> tcs = new(TaskCreationOptions.RunContinuationsAsynchronously);

        _dispatcher.TryEnqueue(async () =>
        {
            List<TransitionLayerWindow> windows = [];
            try
            {
                foreach (Win32.RECT mon in monitors)
                {
                    TransitionLayerWindow win = new(mon, workerW, effect, duration, _log);
                    if (await win.PrepareAsync(oldWallpaperPath, newWallpaperPath))
                        windows.Add(win);
                    else
                        win.SafeClose();
                }

                if (windows.Count == 0)
                {
                    tcs.TrySetResult(false);
                    return;
                }

                foreach (TransitionLayerWindow win in windows)
                    win.RevealAndStart();

                // Wait until frame 0 (old wallpaper) is painted and uncloaked so Explorer is fully covered.
                await Task.WhenAll(windows.Select(w => w.WaitForFirstFrameAsync()));

                // Apply the real Windows wallpaper underneath immediately while our GPU transition plays on top.
                Stopwatch applyClock = Stopwatch.StartNew();
                Task<bool> applyTask = Task.Run(applyWallpaperUnderneath);

                await Task.WhenAll(windows.Select(w => w.WaitForCompletionAsync()));
                bool applied = await applyTask;

                // Windows 11 Explorer plays its own ~750ms fade after SetWallpaper; keep our 100% final
                // frame covering the desktop until at least 950ms have elapsed so Explorer's fade is invisible.
                int remainingMs = 950 - (int)applyClock.ElapsedMilliseconds;
                if (remainingMs > 0)
                    await Task.Delay(remainingMs);

                foreach (TransitionLayerWindow win in windows)
                    win.SafeClose();

                tcs.TrySetResult(applied);
            }
            catch (Exception ex)
            {
                foreach (TransitionLayerWindow win in windows)
                    win.SafeClose();
                _log.Error("Transitions", "render_failed", ex.Message, "fallback");
                tcs.TrySetResult(false);
            }
        });

        return await tcs.Task.ConfigureAwait(false);
    }

    private sealed class TransitionLayerWindow : Window
    {
        private readonly Win32.RECT _bounds;
        private readonly nint _workerW;
        private readonly TransitionEffect _effect;
        private readonly double _durationSec;
        private readonly DiagnosticLogService _log;
        private readonly CanvasAnimatedControl _canvas;
        private readonly Stopwatch _clock = new();
        private readonly TaskCompletionSource _deviceReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _firstFramePainted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private nint _hwnd;
        private CanvasBitmap? _oldBmp;
        private CanvasBitmap? _newBmp;
        private float _progress;
        private bool _started;
        private bool _revealed;

        public TransitionLayerWindow(Win32.RECT bounds, nint workerW, TransitionEffect effect, TimeSpan duration, DiagnosticLogService log)
        {
            _bounds = bounds;
            _workerW = workerW;
            _effect = effect;
            _durationSec = Math.Clamp(duration.TotalSeconds, 0.2, 3.0);
            _log = log;

            _canvas = new CanvasAnimatedControl
            {
                ClearColor = Colors.Black,
                Paused = true
            };
            _canvas.CreateResources += OnCreateResources;
            _canvas.Update += OnUpdate;
            _canvas.Draw += OnDraw;
            Content = _canvas;

            _hwnd = WindowNative.GetWindowHandle(this);
            Microsoft.UI.WindowId winId = Win32Interop.GetWindowIdFromWindow(_hwnd);
            AppWindow appWin = AppWindow.GetFromWindowId(winId);
            if (appWin.Presenter is OverlappedPresenter p)
                p.SetBorderAndTitleBar(false, false);

            // Cloak before activating so Win2D initializes its GPU device invisibly without flashing.
            Win32.SetCloaked(_hwnd, true);
            Win32.SetToolWindow(_hwnd);
            appWin.MoveAndResize(new RectInt32(_bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height));
        }

        private void OnCreateResources(CanvasAnimatedControl sender, CanvasCreateResourcesEventArgs args)
        {
            _deviceReady.TrySetResult();
        }

        public async Task<bool> PrepareAsync(string oldPath, string newPath)
        {
            try
            {
                // Activate while cloaked so WinUI 3 initializes the CanvasAnimatedControl D3D device.
                Activate();

                Task timeout = Task.Delay(2500);
                if (await Task.WhenAny(_deviceReady.Task, timeout) != _deviceReady.Task)
                {
                    _log.Warn("Transitions", "device_timeout", "Timed out waiting for Win2D CanvasDevice.");
                    return false;
                }

                _oldBmp = await CanvasBitmap.LoadAsync(_canvas, oldPath);
                _newBmp = await CanvasBitmap.LoadAsync(_canvas, newPath);

                // Attach behind desktop icons as a child of WorkerW using WorkerW-relative coordinates.
                long style = Win32.GetWindowLongPtr(_hwnd, Win32.GWL_STYLE).ToInt64();
                style = (style & ~(long)(Win32.WS_POPUP | Win32.WS_CAPTION | Win32.WS_THICKFRAME)) | Win32.WS_CHILD;
                Win32.SetWindowLongPtr(_hwnd, Win32.GWL_STYLE, new nint(style));
                Win32.SetParent(_hwnd, _workerW);

                int relX = _bounds.Left;
                int relY = _bounds.Top;
                if (Win32.GetWindowRect(_workerW, out Win32.RECT parentRect))
                {
                    relX = _bounds.Left - parentRect.Left;
                    relY = _bounds.Top - parentRect.Top;
                }

                Win32.SetWindowPos(_hwnd, nint.Zero, relX, relY, _bounds.Width, _bounds.Height,
                    Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE | Win32.SWP_FRAMECHANGED | Win32.SWP_SHOWWINDOW);

                return true;
            }
            catch (Exception ex)
            {
                _log.Error("Transitions", "prepare_failed", ex.Message, "fallback");
                return false;
            }
        }

        public void RevealAndStart()
        {
            _started = true;
            _clock.Restart();
            _canvas.Paused = false;
            // Uncloaking happens inside OnDraw right after frame 0 (_oldBmp) renders — zero black flash.
        }

        public Task WaitForFirstFrameAsync() => _firstFramePainted.Task;
        public Task WaitForCompletionAsync() => _completed.Task;

        public void SafeClose()
        {
            try
            {
                _canvas.Paused = true;
                _oldBmp?.Dispose();
                _newBmp?.Dispose();
                Close();
            }
            catch { }
        }

        private void OnUpdate(ICanvasAnimatedControl sender, CanvasAnimatedUpdateEventArgs args)
        {
            if (!_started)
                return;

            float t = (float)Math.Clamp(_clock.Elapsed.TotalSeconds / _durationSec, 0.0, 1.0);
            _progress = t < 0.5f ? 4f * t * t * t : 1f - MathF.Pow(-2f * t + 2f, 3f) / 2f;

            if (t >= 1.0f)
            {
                _canvas.Paused = true;
                _completed.TrySetResult();
            }
        }

        private void OnDraw(ICanvasAnimatedControl sender, CanvasAnimatedDrawEventArgs args)
        {
            if (_oldBmp is null || _newBmp is null)
                return;

            if (!_revealed)
            {
                _revealed = true;
                DispatcherQueue.TryEnqueue(() =>
                {
                    Win32.SetCloaked(_hwnd, false);
                    _firstFramePainted.TrySetResult();
                });
            }

            CanvasDrawingSession ds = args.DrawingSession;
            float w = (float)sender.Size.Width;
            float h = (float)sender.Size.Height;
            Rect full = new(0, 0, w, h);
            float p = _progress;

            switch (_effect)
            {
                case TransitionEffect.Crossfade:
                    DrawCover(ds, _oldBmp, full, 1f);
                    DrawCover(ds, _newBmp, full, p);
                    break;

                case TransitionEffect.CircleReveal:
                {
                    DrawCover(ds, _oldBmp, full, 1f);
                    float maxR = MathF.Sqrt(w * w + h * h) * 0.55f;
                    using CanvasGeometry circle = CanvasGeometry.CreateCircle(ds, w * 0.5f, h * 0.5f, MathF.Max(1f, maxR * p));
                    using (ds.CreateLayer(1f, circle))
                        DrawCover(ds, _newBmp, full, 1f);
                    break;
                }

                case TransitionEffect.WipeLeft:
                    DrawWipe(ds, full, new Rect(0, 0, w * p, h));
                    break;

                case TransitionEffect.WipeRight:
                    DrawWipe(ds, full, new Rect(w * (1f - p), 0, w * p, h));
                    break;

                case TransitionEffect.WipeUp:
                    DrawWipe(ds, full, new Rect(0, 0, w, h * p));
                    break;

                case TransitionEffect.WipeDown:
                    DrawWipe(ds, full, new Rect(0, h * (1f - p), w, h * p));
                    break;

                case TransitionEffect.DiagonalWipe:
                {
                    DrawCover(ds, _oldBmp, full, 1f);
                    float reach = (w + h) * p;
                    Vector2[] pts = [new(0, 0), new(reach, 0), new(0, reach)];
                    using CanvasGeometry tri = CanvasGeometry.CreatePolygon(ds, pts);
                    using (ds.CreateLayer(1f, tri))
                        DrawCover(ds, _newBmp, full, 1f);
                    break;
                }

                case TransitionEffect.Blinds:
                {
                    DrawCover(ds, _oldBmp, full, 1f);
                    const int bands = 12;
                    float bandW = w / bands;
                    for (int i = 0; i < bands; i++)
                    {
                        Rect slice = new(i * bandW, 0, bandW * p, h);
                        using (ds.CreateLayer(1f, slice))
                            DrawCover(ds, _newBmp, full, 1f);
                    }
                    break;
                }

                case TransitionEffect.Dissolve:
                {
                    DrawCover(ds, _oldBmp, full, 1f);
                    const int cols = 16;
                    const int rows = 9;
                    float cw = w / cols;
                    float ch = h / rows;
                    for (int r = 0; r < rows; r++)
                    {
                        for (int c = 0; c < cols; c++)
                        {
                            float threshold = ((r * 37 + c * 17) % (cols * rows)) / (float)(cols * rows);
                            if (p >= threshold)
                            {
                                Rect cell = new(c * cw, r * ch, cw + 1f, ch + 1f);
                                using (ds.CreateLayer(1f, cell))
                                    DrawCover(ds, _newBmp, full, 1f);
                            }
                        }
                    }
                    break;
                }

                case TransitionEffect.ZoomIn:
                {
                    DrawCover(ds, _oldBmp, full, 1f);
                    float scale = 0.86f + 0.14f * p;
                    ds.Transform = Matrix3x2.CreateScale(scale, new Vector2(w * 0.5f, h * 0.5f));
                    DrawCover(ds, _newBmp, full, p);
                    ds.Transform = Matrix3x2.Identity;
                    break;
                }

                case TransitionEffect.ZoomOut:
                {
                    DrawCover(ds, _oldBmp, full, 1f);
                    float scale = 1.18f - 0.18f * p;
                    ds.Transform = Matrix3x2.CreateScale(scale, new Vector2(w * 0.5f, h * 0.5f));
                    DrawCover(ds, _newBmp, full, p);
                    ds.Transform = Matrix3x2.Identity;
                    break;
                }

                case TransitionEffect.SlidePush:
                {
                    ds.Transform = Matrix3x2.CreateTranslation(-w * p, 0);
                    DrawCover(ds, _oldBmp, full, 1f);
                    ds.Transform = Matrix3x2.CreateTranslation(w * (1f - p), 0);
                    DrawCover(ds, _newBmp, full, 1f);
                    ds.Transform = Matrix3x2.Identity;
                    break;
                }

                case TransitionEffect.CurtainSplit:
                {
                    DrawCover(ds, _oldBmp, full, 1f);
                    float halfW = w * 0.5f * p;
                    using (ds.CreateLayer(1f, new Rect(w * 0.5f - halfW, 0, halfW * 2f, h)))
                        DrawCover(ds, _newBmp, full, 1f);
                    break;
                }

                case TransitionEffect.DiamondIris:
                {
                    DrawCover(ds, _oldBmp, full, 1f);
                    float rx = w * 1.1f * p;
                    float ry = h * 1.1f * p;
                    Vector2[] pts = [new(w * 0.5f, h * 0.5f - ry), new(w * 0.5f + rx, h * 0.5f), new(w * 0.5f, h * 0.5f + ry), new(w * 0.5f - rx, h * 0.5f)];
                    using CanvasGeometry diamond = CanvasGeometry.CreatePolygon(ds, pts);
                    using (ds.CreateLayer(1f, diamond))
                        DrawCover(ds, _newBmp, full, 1f);
                    break;
                }

                case TransitionEffect.ScanlineGlitch:
                {
                    DrawCover(ds, _oldBmp, full, 1f);
                    const int slices = 24;
                    float sh = h / slices;
                    for (int i = 0; i < slices; i++)
                    {
                        float jitter = (1f - p) * ((i % 2 == 0 ? 1 : -1) * 42f);
                        float sliceProgress = Math.Clamp((p * 1.35f) - (i / (float)slices) * 0.35f, 0f, 1f);
                        if (sliceProgress > 0f)
                        {
                            Rect strip = new(0, i * sh, w, sh + 1f);
                            using (ds.CreateLayer(sliceProgress, strip))
                            {
                                ds.Transform = Matrix3x2.CreateTranslation(jitter, 0);
                                DrawCover(ds, _newBmp, full, 1f);
                                ds.Transform = Matrix3x2.Identity;
                            }
                        }
                    }
                    break;
                }

                default:
                    DrawCover(ds, _newBmp, full, 1f);
                    break;
            }
        }

        private void DrawWipe(CanvasDrawingSession ds, Rect full, Rect clip)
        {
            DrawCover(ds, _oldBmp!, full, 1f);
            using (ds.CreateLayer(1f, clip))
                DrawCover(ds, _newBmp!, full, 1f);
        }

        private static void DrawCover(CanvasDrawingSession ds, CanvasBitmap bmp, Rect dst, float opacity)
        {
            uint srcW = bmp.SizeInPixels.Width;
            uint srcH = bmp.SizeInPixels.Height;
            double srcAr = (double)srcW / Math.Max(1u, srcH);
            double dstAr = dst.Width / Math.Max(1.0, dst.Height);

            Rect src = srcAr > dstAr
                ? new Rect((srcW - srcH * dstAr) * 0.5, 0, srcH * dstAr, srcH)
                : new Rect(0, (srcH - srcW / dstAr) * 0.5, srcW, srcW / dstAr);

            ds.DrawImage(bmp, dst, src, opacity, CanvasImageInterpolation.HighQualityCubic);
        }
    }
}
