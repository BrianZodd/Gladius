using System.Runtime.InteropServices;
using Microsoft.UI.Composition;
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
