using System.Windows;
using System.Windows.Interop;
using OnceMKBMacro.Interop;
using Drawing = System.Drawing;

namespace OnceMKBMacro;

/// <summary>
/// Click-through, non-activating full-monitor red border shown while recording a macro
/// (styled like Microsoft Teams screen sharing).
/// </summary>
public partial class RecordingBorderOverlayWindow : Window
{
    public RecordingBorderOverlayWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        var exStyle = NativeMethods.GetWindowLongPtrSafe(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle |= NativeMethods.WS_EX_TRANSPARENT
                 | NativeMethods.WS_EX_LAYERED
                 | NativeMethods.WS_EX_TOOLWINDOW
                 | NativeMethods.WS_EX_NOACTIVATE;
        _ = NativeMethods.SetWindowLongPtrSafe(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
    }

    public void PositionOnScreen(Drawing.Rectangle physicalBounds)
    {
        var source = PresentationSource.FromVisual(this);
        var scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        var scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        Left = physicalBounds.Left * scaleX;
        Top = physicalBounds.Top * scaleY;
        Width = physicalBounds.Width * scaleX;
        Height = physicalBounds.Height * scaleY;
    }

    public void SetAccentState(bool isWarningState)
    {
        var outerColor = isWarningState
            ? System.Windows.Media.Color.FromRgb(0xF5, 0x9E, 0x0B)
            : System.Windows.Media.Color.FromRgb(0xEF, 0x44, 0x44);
        var innerColor = isWarningState
            ? System.Windows.Media.Color.FromArgb(0x66, 0xF5, 0x9E, 0x0B)
            : System.Windows.Media.Color.FromArgb(0x66, 0xEF, 0x44, 0x44);

        OuterBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(outerColor);
        InnerBorder.BorderBrush = new System.Windows.Media.SolidColorBrush(innerColor);
    }
}
