namespace Beshkan.Controls;

using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Beshkan.Models;
using Color = System.Windows.Media.Color;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Point = System.Windows.Point;
using Pen = System.Windows.Media.Pen;
using Rectangle = System.Windows.Shapes.Rectangle;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;
using PixelFormats = System.Windows.Media.PixelFormats;

public partial class RgbColorWheelControl : UserControl
{
    public static readonly DependencyProperty SelectedColorProperty = DependencyProperty.Register(
        nameof(SelectedColor),
        typeof(Color),
        typeof(RgbColorWheelControl),
        new FrameworkPropertyMetadata(
            Color.FromRgb(0x00, 0x54, 0xE3),
            FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
            OnSelectedColorPropertyChanged
        )
    );

    public Color SelectedColor
    {
        get => (Color)GetValue(SelectedColorProperty);
        set => SetValue(SelectedColorProperty, value);
    }

    public event EventHandler<Color>? ColorChanged;

    private bool _isUpdatingInternally;
    private double _currentHue;
    private double _currentSat = 1.0;
    private double _currentVal = 1.0;
    private WriteableBitmap? _wheelBitmap;

    public RgbColorWheelControl()
    {
        InitializeComponent();
        Loaded += OnLoaded;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var (h, s, v) = ColorToHsv(SelectedColor);
        _currentHue = h;
        _currentSat = s;
        _currentVal = v;
        if (BrightnessSlider != null)
        {
            BrightnessSlider.Value = v;
        }
        RenderWheelBitmap();
        UpdatePuckPosition();
        UpdateSwatchAndHex();
    }

    public static Color HsvToColor(double hueDegrees, double saturation, double value)
    {
        double h = ((hueDegrees % 360.0) + 360.0) % 360.0;
        double s = Math.Clamp(saturation, 0.0, 1.0);
        double v = Math.Clamp(value, 0.0, 1.0);

        if (s <= 0.0)
        {
            byte gray = (byte)Math.Clamp((int)Math.Round(v * 255.0), 0, 255);
            return Color.FromRgb(gray, gray, gray);
        }

        double hSector = h / 60.0;
        int sectorIndex = (int)Math.Floor(hSector);
        double fraction = hSector - sectorIndex;

        double p = v * (1.0 - s);
        double q = v * (1.0 - s * fraction);
        double t = v * (1.0 - s * (1.0 - fraction));

        double r = 0, g = 0, b = 0;
        switch (sectorIndex % 6)
        {
            case 0: r = v; g = t; b = p; break;
            case 1: r = q; g = v; b = p; break;
            case 2: r = p; g = v; b = t; break;
            case 3: r = p; g = q; b = v; break;
            case 4: r = t; g = p; b = v; break;
            case 5: r = v; g = p; b = q; break;
        }

        byte rByte = (byte)Math.Clamp((int)Math.Round(r * 255.0), 0, 255);
        byte gByte = (byte)Math.Clamp((int)Math.Round(g * 255.0), 0, 255);
        byte bByte = (byte)Math.Clamp((int)Math.Round(b * 255.0), 0, 255);

        return Color.FromRgb(rByte, gByte, bByte);
    }

    public static (double Hue, double Saturation, double Value) ColorToHsv(Color color)
    {
        double r = color.R / 255.0;
        double g = color.G / 255.0;
        double b = color.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;

        double v = max;
        double s = max <= 0.0 ? 0.0 : delta / max;

        double h = 0.0;
        if (delta > 0.000001)
        {
            if (Math.Abs(max - r) < 0.000001)
            {
                h = 60.0 * (((g - b) / delta) % 6.0);
            }
            else if (Math.Abs(max - g) < 0.000001)
            {
                h = 60.0 * (((b - r) / delta) + 2.0);
            }
            else
            {
                h = 60.0 * (((r - g) / delta) + 4.0);
            }

            if (h < 0.0)
            {
                h += 360.0;
            }
        }

        return (((h % 360.0) + 360.0) % 360.0, Math.Clamp(s, 0.0, 1.0), Math.Clamp(v, 0.0, 1.0));
    }

    private static void OnSelectedColorPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is RgbColorWheelControl control)
        {
            control.HandleSelectedColorChanged((Color)e.NewValue);
        }
    }

    private void HandleSelectedColorChanged(Color newColor)
    {
        if (_isUpdatingInternally)
        {
            return;
        }

        _isUpdatingInternally = true;
        try
        {
            var (h, s, v) = ColorToHsv(newColor);
            _currentHue = h;
            _currentSat = s;
            bool valChanged = Math.Abs(_currentVal - v) > 0.001;
            _currentVal = v;
            if (BrightnessSlider != null && valChanged)
            {
                BrightnessSlider.Value = v;
            }
            if (valChanged || _wheelBitmap == null)
            {
                RenderWheelBitmap();
            }
            UpdatePuckPosition();
            UpdateSwatchAndHex();
            ColorChanged?.Invoke(this, newColor);
        }
        finally
        {
            _isUpdatingInternally = false;
        }
    }

    private void RenderWheelBitmap()
    {
        if (_wheelBitmap == null)
        {
            _wheelBitmap = new WriteableBitmap(176, 176, 96, 96, PixelFormats.Bgra32, null);
            if (WheelImage != null)
            {
                WheelImage.Source = _wheelBitmap;
            }
        }

        int[] pixels = new int[176 * 176];
        double radius = 88.0;

        for (int y = 0; y < 176; y++)
        {
            double dy = y - radius + 0.5;
            int rowOffset = y * 176;
            for (int x = 0; x < 176; x++)
            {
                double dx = x - radius + 0.5;
                double dist = Math.Sqrt(dx * dx + dy * dy);
                if (dist <= radius)
                {
                    double sat = dist / radius;
                    double angle = Math.Atan2(dy, dx) * 180.0 / Math.PI;
                    if (angle < 0.0)
                    {
                        angle += 360.0;
                    }
                    Color c = HsvToColor(angle, sat, _currentVal);
                    pixels[rowOffset + x] = (255 << 24) | (c.R << 16) | (c.G << 8) | c.B;
                }
                else
                {
                    pixels[rowOffset + x] = 0;
                }
            }
        }

        _wheelBitmap.WritePixels(new Int32Rect(0, 0, 176, 176), pixels, 176 * 4, 0);
    }

    private void UpdatePuckPosition()
    {
        if (PuckEllipse != null)
        {
            double radius = 88.0;
            double rad = _currentHue * Math.PI / 180.0;
            double dist = _currentSat * radius;
            double x = radius + dist * Math.Cos(rad) - (PuckEllipse.Width / 2.0);
            double y = radius + dist * Math.Sin(rad) - (PuckEllipse.Height / 2.0);
            Canvas.SetLeft(PuckEllipse, x);
            Canvas.SetTop(PuckEllipse, y);
        }
    }

    private void UpdateSwatchAndHex()
    {
        if (ColorSwatch != null)
        {
            ColorSwatch.Background = new SolidColorBrush(SelectedColor);
        }
        if (HexTextBox != null)
        {
            HexTextBox.Text = ThemePalette.ToHex(SelectedColor);
        }
    }

    private void UpdateFromMousePoint(Point p)
    {
        _isUpdatingInternally = true;
        try
        {
            double radius = 88.0;
            double dx = p.X - radius;
            double dy = p.Y - radius;
            double dist = Math.Sqrt(dx * dx + dy * dy);
            _currentSat = Math.Clamp(dist / radius, 0.0, 1.0);
            double angle = Math.Atan2(dy, dx) * 180.0 / Math.PI;
            if (angle < 0.0)
            {
                angle += 360.0;
            }
            _currentHue = angle;
            Color col = HsvToColor(_currentHue, _currentSat, _currentVal);
            SelectedColor = col;
            UpdatePuckPosition();
            UpdateSwatchAndHex();
            ColorChanged?.Invoke(this, col);
        }
        finally
        {
            _isUpdatingInternally = false;
        }
    }

    private void WheelCanvas_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (WheelCanvas != null)
        {
            WheelCanvas.CaptureMouse();
            UpdateFromMousePoint(e.GetPosition(WheelCanvas));
        }
    }

    private void WheelCanvas_MouseMove(object sender, MouseEventArgs e)
    {
        if (WheelCanvas != null && (WheelCanvas.IsMouseCaptured || e.LeftButton == MouseButtonState.Pressed))
        {
            UpdateFromMousePoint(e.GetPosition(WheelCanvas));
        }
    }

    private void WheelCanvas_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (WheelCanvas != null && WheelCanvas.IsMouseCaptured)
        {
            WheelCanvas.ReleaseMouseCapture();
        }
    }

    private void BrightnessSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_isUpdatingInternally)
        {
            return;
        }

        _isUpdatingInternally = true;
        try
        {
            _currentVal = e.NewValue;
            RenderWheelBitmap();
            Color col = HsvToColor(_currentHue, _currentSat, _currentVal);
            SelectedColor = col;
            UpdateSwatchAndHex();
            ColorChanged?.Invoke(this, col);
        }
        finally
        {
            _isUpdatingInternally = false;
        }
    }

    private void HexTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        ProcessHexInput();
    }

    private void HexTextBox_LostFocus(object sender, RoutedEventArgs e)
    {
        UpdateSwatchAndHex();
    }

    private void ProcessHexInput()
    {
        if (_isUpdatingInternally || HexTextBox == null)
        {
            return;
        }

        string text = HexTextBox.Text?.Trim() ?? string.Empty;
        if (ThemePalette.TryParseHex(text, out Color parsedColor))
        {
            _isUpdatingInternally = true;
            try
            {
                SelectedColor = parsedColor;
                var (h, s, v) = ColorToHsv(parsedColor);
                _currentHue = h;
                _currentSat = s;
                _currentVal = v;
                if (BrightnessSlider != null)
                {
                    BrightnessSlider.Value = v;
                }
                RenderWheelBitmap();
                UpdatePuckPosition();
                if (ColorSwatch != null)
                {
                    ColorSwatch.Background = new SolidColorBrush(parsedColor);
                }
                ColorChanged?.Invoke(this, parsedColor);
            }
            finally
            {
                _isUpdatingInternally = false;
            }
        }
    }
}
