using System.Runtime.InteropServices;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Composition.SystemBackdrops;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace Gladius.UI;

/// <summary>
/// Per-pixel transparent or dimmed SystemBackdrop for WinUI 3 windows,
/// enabling true see-through Dim and None overlay modes without an opaque black swap chain.
/// </summary>
internal sealed class TransparentTintBackdrop : SystemBackdrop
{
    private static Windows.UI.Composition.Compositor? _compositor;
    private static object? _dispatcherQueueController;

    private readonly Color _tintColor;
    private Windows.UI.Composition.CompositionColorBrush? _brush;

    public TransparentTintBackdrop(Color tintColor)
    {
        _tintColor = tintColor;
    }

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        EnsureCompositor();
        _brush = _compositor!.CreateColorBrush(_tintColor);
        connectedTarget.SystemBackdrop = _brush;
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        disconnectedTarget.SystemBackdrop = null;
        _brush?.Dispose();
        _brush = null;
    }

    private static void EnsureCompositor()
    {
        if (_compositor is not null)
            return;

        if (Windows.System.DispatcherQueue.GetForCurrentThread() is null)
        {
            DispatcherQueueOptions options = new()
            {
                dwSize = Marshal.SizeOf<DispatcherQueueOptions>(),
                threadType = 2,    // DQTYPE_THREAD_CURRENT
                apartmentType = 2  // DQTAT_COM_STA
            };
            CreateDispatcherQueueController(options, ref _dispatcherQueueController);
        }

        _compositor = new Windows.UI.Composition.Compositor();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DispatcherQueueOptions
    {
        public int dwSize;
        public int threadType;
        public int apartmentType;
    }

    [DllImport("CoreMessaging.dll")]
    private static extern int CreateDispatcherQueueController(
        DispatcherQueueOptions options,
        [MarshalAs(UnmanagedType.IUnknown)] ref object? dispatcherQueueController);
}

/// <summary>
/// Always-active Windows 11 Desktop Acrylic blur backdrop.
/// Keeps IsInputActive=true so WS_EX_TOOLWINDOW overlays never degrade to a flat opaque panel.
/// </summary>
internal sealed class ActiveAcrylicBackdrop : SystemBackdrop
{
    private DesktopAcrylicController? _controller;
    private SystemBackdropConfiguration? _config;

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        if (!DesktopAcrylicController.IsSupported())
            return;

        _config = new SystemBackdropConfiguration
        {
            IsInputActive = true,
            Theme = SystemBackdropTheme.Dark
        };

        _controller = new DesktopAcrylicController
        {
            Kind = DesktopAcrylicKind.Thin,
            TintColor = Color.FromArgb(255, 16, 16, 20),
            TintOpacity = 0.24f,
            LuminosityOpacity = 0.68f,
            FallbackColor = Color.FromArgb(215, 14, 14, 18)
        };
        _controller.AddSystemBackdropTarget(connectedTarget);
        _controller.SetSystemBackdropConfiguration(_config);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        _controller?.Dispose();
        _controller = null;
        _config = null;
    }
}

/// <summary>
/// Always-active Windows 11 Mica / Mica Alt backdrop for WS_EX_TOOLWINDOW overlays.
/// </summary>
internal sealed class ActiveMicaBackdrop : SystemBackdrop
{
    private readonly MicaKind _kind;
    private MicaController? _controller;
    private SystemBackdropConfiguration? _config;

    public ActiveMicaBackdrop(MicaKind kind)
    {
        _kind = kind;
    }

    protected override void OnTargetConnected(ICompositionSupportsSystemBackdrop connectedTarget, XamlRoot xamlRoot)
    {
        base.OnTargetConnected(connectedTarget, xamlRoot);
        if (!MicaController.IsSupported())
            return;

        _config = new SystemBackdropConfiguration
        {
            IsInputActive = true,
            Theme = SystemBackdropTheme.Dark
        };

        _controller = new MicaController { Kind = _kind };
        _controller.AddSystemBackdropTarget(connectedTarget);
        _controller.SetSystemBackdropConfiguration(_config);
    }

    protected override void OnTargetDisconnected(ICompositionSupportsSystemBackdrop disconnectedTarget)
    {
        base.OnTargetDisconnected(disconnectedTarget);
        _controller?.Dispose();
        _controller = null;
        _config = null;
    }
}
