using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Island.UI.Views;

/// <summary>
/// Interactive HSV color spectrum and RGB/Hex editor inspired by classic Windows Paint's Edit Colors dialog.
/// </summary>
public partial class ColorPickerWindow : Window
{
    private static readonly string[] BasicHexPalette =
    [
        "#EF4444", "#F87171", "#F59E0B", "#EAB308", "#84CC16", "#34D399", "#10B981", "#06B6D4",
        "#38BDF8", "#5B8DEF", "#6366F1", "#A855F7", "#EC4899", "#F43F5E", "#94A3B8", "#E2E8F0",
        "#DC2626", "#D97706", "#65A30D", "#059669", "#0284C7", "#2563EB", "#7C3AED", "#DB2777"
    ];

    private double _hue;       // 0..360
    private double _sat = 1.0; // 0..1
    private double _val = 1.0; // 0..1
    private bool _suppressTextEvents;
    private bool _draggingSpectrum;
    private bool _draggingHue;

    public string SelectedHexColor { get; private set; } = "#5B8DEF";

    public ColorPickerWindow(string initialHex)
    {
        InitializeComponent();
        PopulateBasicSwatches();

        Loaded += (_, _) =>
        {
            SetFromHex(initialHex);
        };
    }

    private void PopulateBasicSwatches()
    {
        foreach (var hex in BasicHexPalette)
        {
            if (ColorConverter.ConvertFromString(hex) is not Color c)
            {
                continue;
            }

            var btn = new Button
            {
                Width = 30,
                Height = 20,
                Margin = new Thickness(2),
                Cursor = Cursors.Hand,
                ToolTip = hex,
                Background = new SolidColorBrush(c),
                Tag = hex
            };
            AutomationProperties.SetName(btn, $"Basic swatch {hex}");

            var borderFactory = new FrameworkElementFactory(typeof(Border));
            borderFactory.SetValue(Border.BackgroundProperty, new SolidColorBrush(c));
            borderFactory.SetValue(Border.BorderBrushProperty, new SolidColorBrush(Color.FromArgb(80, 255, 255, 255)));
            borderFactory.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            borderFactory.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            btn.Template = new ControlTemplate(typeof(Button)) { VisualTree = borderFactory };

            btn.Click += (_, _) => SetFromHex(hex);
            BasicSwatchesGrid.Children.Add(btn);
        }
    }

    private void SetFromHex(string? hex)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(hex) && ColorConverter.ConvertFromString(hex.Trim()) is Color color)
            {
                SetFromRgb(color.R, color.G, color.B);
                return;
            }
        }
        catch
        {
            // Fallback safely below.
        }

        SetFromRgb(91, 141, 239);
    }

    private void SetFromRgb(byte r, byte g, byte b)
    {
        RgbToHsv(r, g, b, out _hue, out _sat, out _val);
        UpdateVisualsFromHsv(updateTextInputs: true);
    }

    private void UpdateVisualsFromHsv(bool updateTextInputs)
    {
        var pureHueColor = HsvToColor(_hue, 1.0, 1.0);
        HueBaseRect.Fill = new SolidColorBrush(pureHueColor);

        var finalColor = HsvToColor(_hue, _sat, _val);
        SelectedHexColor = $"#{finalColor.R:X2}{finalColor.G:X2}{finalColor.B:X2}";
        PreviewColorBorder.Background = new SolidColorBrush(finalColor);

        if (SpectrumGrid.ActualWidth > 0 && SpectrumGrid.ActualHeight > 0)
        {
            var x = _sat * SpectrumGrid.ActualWidth;
            var y = (1.0 - _val) * SpectrumGrid.ActualHeight;
            Canvas.SetLeft(SpectrumCursorOuter, x - 6.5);
            Canvas.SetTop(SpectrumCursorOuter, y - 6.5);
            Canvas.SetLeft(SpectrumCursorInner, x - 4.5);
            Canvas.SetTop(SpectrumCursorInner, y - 4.5);
        }

        if (HueBarGrid.ActualHeight > 0)
        {
            var hy = (_hue / 360.0) * HueBarGrid.ActualHeight;
            Canvas.SetLeft(HueMarker, -1);
            Canvas.SetTop(HueMarker, Math.Clamp(hy - 2, 0, Math.Max(0, HueBarGrid.ActualHeight - 4)));
        }

        if (updateTextInputs)
        {
            _suppressTextEvents = true;
            try
            {
                RedBox.Text = finalColor.R.ToString();
                GreenBox.Text = finalColor.G.ToString();
                BlueBox.Text = finalColor.B.ToString();
                HexBox.Text = SelectedHexColor;
            }
            finally
            {
                _suppressTextEvents = false;
            }
        }
    }

    private void SpectrumGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _draggingSpectrum = true;
        SpectrumGrid.CaptureMouse();
        UpdateSpectrumPoint(e.GetPosition(SpectrumGrid));
    }

    private void SpectrumGrid_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingSpectrum)
        {
            UpdateSpectrumPoint(e.GetPosition(SpectrumGrid));
        }
    }

    private void SpectrumGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _draggingSpectrum = false;
        SpectrumGrid.ReleaseMouseCapture();
    }

    private void UpdateSpectrumPoint(Point pt)
    {
        if (SpectrumGrid.ActualWidth <= 0 || SpectrumGrid.ActualHeight <= 0)
        {
            return;
        }

        _sat = Math.Clamp(pt.X / SpectrumGrid.ActualWidth, 0.0, 1.0);
        _val = Math.Clamp(1.0 - (pt.Y / SpectrumGrid.ActualHeight), 0.0, 1.0);
        UpdateVisualsFromHsv(updateTextInputs: true);
    }

    private void HueBarGrid_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _draggingHue = true;
        HueBarGrid.CaptureMouse();
        UpdateHuePoint(e.GetPosition(HueBarGrid));
    }

    private void HueBarGrid_MouseMove(object sender, MouseEventArgs e)
    {
        if (_draggingHue)
        {
            UpdateHuePoint(e.GetPosition(HueBarGrid));
        }
    }

    private void HueBarGrid_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        _draggingHue = false;
        HueBarGrid.ReleaseMouseCapture();
    }

    private void UpdateHuePoint(Point pt)
    {
        if (HueBarGrid.ActualHeight <= 0)
        {
            return;
        }

        _hue = Math.Clamp((pt.Y / HueBarGrid.ActualHeight) * 360.0, 0.0, 359.9);
        UpdateVisualsFromHsv(updateTextInputs: true);
    }

    private void RgbBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressTextEvents)
        {
            return;
        }

        if (byte.TryParse(RedBox.Text, out var r) &&
            byte.TryParse(GreenBox.Text, out var g) &&
            byte.TryParse(BlueBox.Text, out var b))
        {
            _suppressTextEvents = true;
            try
            {
                RgbToHsv(r, g, b, out _hue, out _sat, out _val);
                UpdateVisualsFromHsv(updateTextInputs: false);
                HexBox.Text = SelectedHexColor;
            }
            finally
            {
                _suppressTextEvents = false;
            }
        }
    }

    private void HexBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressTextEvents)
        {
            return;
        }

        var raw = HexBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(raw) || !raw.StartsWith('#') || (raw.Length != 7 && raw.Length != 9))
        {
            return;
        }

        try
        {
            if (ColorConverter.ConvertFromString(raw) is Color c)
            {
                _suppressTextEvents = true;
                try
                {
                    RgbToHsv(c.R, c.G, c.B, out _hue, out _sat, out _val);
                    UpdateVisualsFromHsv(updateTextInputs: false);
                    RedBox.Text = c.R.ToString();
                    GreenBox.Text = c.G.ToString();
                    BlueBox.Text = c.B.ToString();
                }
                finally
                {
                    _suppressTextEvents = false;
                }
            }
        }
        catch
        {
            // Ignore partial/invalid hex edits while typing.
        }
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private static void RgbToHsv(byte r, byte g, byte b, out double h, out double s, out double v)
    {
        var rf = r / 255.0;
        var gf = g / 255.0;
        var bf = b / 255.0;
        var max = Math.Max(rf, Math.Max(gf, bf));
        var min = Math.Min(rf, Math.Min(gf, bf));
        var delta = max - min;

        v = max;
        s = max == 0 ? 0 : delta / max;

        if (delta == 0)
        {
            h = 0;
        }
        else if (Math.Abs(max - rf) < 1e-6)
        {
            h = 60.0 * (((gf - bf) / delta) % 6);
        }
        else if (Math.Abs(max - gf) < 1e-6)
        {
            h = 60.0 * (((bf - rf) / delta) + 2);
        }
        else
        {
            h = 60.0 * (((rf - gf) / delta) + 4);
        }

        if (h < 0)
        {
            h += 360.0;
        }
    }

    private static Color HsvToColor(double h, double s, double v)
    {
        var c = v * s;
        var x = c * (1 - Math.Abs(((h / 60.0) % 2) - 1));
        var m = v - c;

        var (rp, gp, bp) = h switch
        {
            < 60 => (c, x, 0.0),
            < 120 => (x, c, 0.0),
            < 180 => (0.0, c, x),
            < 240 => (0.0, x, c),
            < 300 => (x, 0.0, c),
            _ => (c, 0.0, x)
        };

        return Color.FromRgb(
            (byte)Math.Round((rp + m) * 255),
            (byte)Math.Round((gp + m) * 255),
            (byte)Math.Round((bp + m) * 255));
    }
}
