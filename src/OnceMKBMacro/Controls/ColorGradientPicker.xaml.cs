using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Controls;

public partial class ColorGradientPicker : UserControl
{
    public static readonly DependencyProperty SelectedHexProperty = DependencyProperty.Register(
        nameof(SelectedHex),
        typeof(string),
        typeof(ColorGradientPicker),
        new FrameworkPropertyMetadata(
            "#3B82F6",
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnSelectedHexPropertyChanged));

    private double _hue = 217.0;
    private double _saturation = 0.76;
    private double _value = 0.96;
    private bool _isUpdatingInternal;
    private bool _isDraggingSv;
    private bool _isDraggingHue;

    public string SelectedHex
    {
        get => (string)GetValue(SelectedHexProperty);
        set => SetValue(SelectedHexProperty, value);
    }

    public ColorGradientPicker()
    {
        InitializeComponent();
        SyncFromHex(SelectedHex);
        Loaded += (_, _) => UpdateVisuals();
    }

    private static void OnSelectedHexPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ColorGradientPicker picker && !picker._isUpdatingInternal && e.NewValue is string hex)
        {
            picker.SyncFromHex(hex);
        }
    }

    private void SyncFromHex(string? hex)
    {
        if (!ThemeColorMath.TryNormalizeHex(hex, out var normalized))
        {
            return;
        }

        var (r, g, b) = ThemeColorMath.HexToRgb(normalized);
        var (h, s, v) = ThemeColorMath.RgbToHsv(r, g, b);

        // Preserve existing hue on achromatic colors so the hue bar doesn't jump to red.
        if (s > 0.005 && v > 0.005)
        {
            _hue = h;
        }

        _saturation = s;
        _value = v;

        _isUpdatingInternal = true;
        try
        {
            if (HexInputBox is not null && !string.Equals(HexInputBox.Text?.Trim(), normalized, StringComparison.OrdinalIgnoreCase))
            {
                HexInputBox.Text = normalized;
            }
            if (HexErrorText is not null)
            {
                HexErrorText.Visibility = Visibility.Collapsed;
            }
        }
        finally
        {
            _isUpdatingInternal = false;
        }

        UpdateVisuals();
    }

    private void CommitHsv(bool updateTextBox = true)
    {
        var (r, g, b) = ThemeColorMath.HsvToRgb(_hue, _saturation, _value);
        var hex = ThemeColorMath.RgbToHex(r, g, b);

        _isUpdatingInternal = true;
        try
        {
            SelectedHex = hex;
            if (updateTextBox && HexInputBox is not null)
            {
                HexInputBox.Text = hex;
            }
            if (HexErrorText is not null)
            {
                HexErrorText.Visibility = Visibility.Collapsed;
            }
        }
        finally
        {
            _isUpdatingInternal = false;
        }

        UpdateVisuals();
    }

    private void UpdateVisuals()
    {
        if (HueBrush is null || PreviewBrush is null || SvSurface is null || HueSurface is null)
        {
            return;
        }

        var (hr, hg, hb) = ThemeColorMath.HsvToRgb(_hue, 1.0, 1.0);
        HueBrush.Color = Color.FromRgb(hr, hg, hb);

        var (r, g, b) = ThemeColorMath.HsvToRgb(_hue, _saturation, _value);
        PreviewBrush.Color = Color.FromRgb(r, g, b);

        if (RgbReadoutText is not null)
        {
            RgbReadoutText.Text = $"R:{r} G:{g} B:{b}";
        }

        var svW = SvSurface.ActualWidth;
        var svH = SvSurface.ActualHeight;
        if (svW > 0 && svH > 0 && SvThumb is not null)
        {
            Canvas.SetLeft(SvThumb, (_saturation * svW) - (SvThumb.Width / 2.0));
            Canvas.SetTop(SvThumb, ((1.0 - _value) * svH) - (SvThumb.Height / 2.0));
        }

        var hueW = HueSurface.ActualWidth;
        if (hueW > 0 && HueThumb is not null)
        {
            var x = (_hue / 360.0) * hueW;
            Canvas.SetLeft(HueThumb, Math.Clamp(x - (HueThumb.Width / 2.0), 0, Math.Max(0, hueW - HueThumb.Width)));
            Canvas.SetTop(HueThumb, 0);
        }
    }

    private void SvSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingSv = true;
        SvSurface.CaptureMouse();
        UpdateSvFromPoint(e.GetPosition(SvSurface));
    }

    private void SvSurface_MouseMove(object sender, MouseEventArgs e)
    {
        if (_isDraggingSv && e.LeftButton == MouseButtonState.Pressed)
        {
            UpdateSvFromPoint(e.GetPosition(SvSurface));
        }
    }

    private void SvSurface_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingSv)
        {
            _isDraggingSv = false;
            SvSurface.ReleaseMouseCapture();
        }
    }

    private void UpdateSvFromPoint(Point pt)
    {
        if (SvSurface.ActualWidth <= 0 || SvSurface.ActualHeight <= 0)
        {
            return;
        }

        _saturation = Math.Clamp(pt.X / SvSurface.ActualWidth, 0.0, 1.0);
        _value = Math.Clamp(1.0 - (pt.Y / SvSurface.ActualHeight), 0.0, 1.0);
        CommitHsv();
    }

    private void HueSurface_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _isDraggingHue = true;
        HueSurface.CaptureMouse();
        UpdateHueFromPoint(e.GetPosition(HueSurface));
    }

    private void HueSurface_MouseMove(object sender, MouseEventArgs e)
    {
        if (_isDraggingHue && e.LeftButton == MouseButtonState.Pressed)
        {
            UpdateHueFromPoint(e.GetPosition(HueSurface));
        }
    }

    private void HueSurface_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_isDraggingHue)
        {
            _isDraggingHue = false;
            HueSurface.ReleaseMouseCapture();
        }
    }

    private void UpdateHueFromPoint(Point pt)
    {
        if (HueSurface.ActualWidth <= 0)
        {
            return;
        }

        _hue = Math.Clamp((pt.X / HueSurface.ActualWidth) * 360.0, 0.0, 359.99);
        CommitHsv();
    }

    private void SvSurface_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateVisuals();

    private void HueSurface_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateVisuals();

    private void HexInputBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_isUpdatingInternal)
        {
            return;
        }

        var raw = HexInputBox.Text;
        if (ThemeColorMath.TryNormalizeHex(raw, out var normalized))
        {
            var (r, g, b) = ThemeColorMath.HexToRgb(normalized);
            var (h, s, v) = ThemeColorMath.RgbToHsv(r, g, b);
            if (s > 0.005 && v > 0.005)
            {
                _hue = h;
            }
            _saturation = s;
            _value = v;

            _isUpdatingInternal = true;
            try
            {
                SelectedHex = normalized;
                if (HexErrorText is not null)
                {
                    HexErrorText.Visibility = Visibility.Collapsed;
                }
            }
            finally
            {
                _isUpdatingInternal = false;
            }

            UpdateVisuals();
        }
        else if (HexErrorText is not null)
        {
            HexErrorText.Visibility = Visibility.Visible;
        }
    }
}
