using System.Windows;
using System.Windows.Interop;
using OnceMKBMacro.Interop;
using Drawing = System.Drawing;

namespace OnceMKBMacro;

/// <summary>
/// Non-activating top-center floating pill shown while recording a macro.
/// Remains left-clickable so users can stop recording directly without recording the click.
/// </summary>
public partial class RecordingControlBarWindow : Window
{
    private Drawing.Rectangle _targetBounds;

    public event Action? StopRequested;
    public event Action? PauseResumeRequested;

    public RecordingControlBarWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        Loaded += (_, _) => Recenter();
        SizeChanged += (_, _) => Recenter();
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero)
        {
            return;
        }

        // Non-activating tool window (NOT WS_EX_TRANSPARENT so the Stop button remains clickable).
        var exStyle = NativeMethods.GetWindowLongPtrSafe(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
        _ = NativeMethods.SetWindowLongPtrSafe(hwnd, NativeMethods.GWL_EXSTYLE, new IntPtr(exStyle));
    }

    public void PositionAtTopCenter(Drawing.Rectangle physicalBounds)
    {
        _targetBounds = physicalBounds;
        Recenter();
    }

    private void Recenter()
    {
        if (_targetBounds.Width <= 0 || _targetBounds.Height <= 0)
        {
            return;
        }

        var source = PresentationSource.FromVisual(this);
        var scaleX = source?.CompositionTarget?.TransformFromDevice.M11 ?? 1.0;
        var scaleY = source?.CompositionTarget?.TransformFromDevice.M22 ?? 1.0;

        var screenLeft = _targetBounds.Left * scaleX;
        var screenTop = _targetBounds.Top * scaleY;
        var screenWidth = _targetBounds.Width * scaleX;

        var barWidth = ActualWidth > 0 ? ActualWidth : 400;
        Left = screenLeft + ((screenWidth - barWidth) / 2.0);
        Top = screenTop + 8;
    }

    private void PauseResumeButton_Click(object sender, RoutedEventArgs e)
    {
        PauseResumeRequested?.Invoke();
    }

    private void StopButton_Click(object sender, RoutedEventArgs e)
    {
        StopRequested?.Invoke();
    }
}
