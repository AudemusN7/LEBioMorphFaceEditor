using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MorphFaceEditor.Controls;

public sealed class ColorWheelControl : FrameworkElement
{
    private static readonly Lazy<ImageBrush> Spectrum = new(CreateSpectrum);
    private bool _settingPoint;

    public static readonly DependencyProperty HueProperty = DependencyProperty.Register(
        nameof(Hue), typeof(double), typeof(ColorWheelControl),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender, OnColourChanged, CoerceHue));

    public static readonly DependencyProperty SaturationProperty = DependencyProperty.Register(
        nameof(Saturation), typeof(double), typeof(ColorWheelControl),
        new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender, OnColourChanged, CoerceUnit));

    public static readonly DependencyProperty BrightnessProperty = DependencyProperty.Register(
        nameof(Brightness), typeof(double), typeof(ColorWheelControl),
        new FrameworkPropertyMetadata(1d, FrameworkPropertyMetadataOptions.AffectsRender));

    public event EventHandler? ColourChanged;

    public double Hue
    {
        get => (double)GetValue(HueProperty);
        set => SetValue(HueProperty, value);
    }

    public double Saturation
    {
        get => (double)GetValue(SaturationProperty);
        set => SetValue(SaturationProperty, value);
    }

    public double Brightness
    {
        get => (double)GetValue(BrightnessProperty);
        set => SetValue(BrightnessProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = Math.Min(availableSize.Width, availableSize.Height);
        if (double.IsInfinity(size)) size = 220;
        return new Size(size, size);
    }

    // Sample the same HSV coordinates used for picking. A shared, frozen disc
    // avoids seams between wedges and rebuilding the spectrum during a drag.
    private static ImageBrush CreateSpectrum()
    {
        const int size = 512;
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var (hue, saturation) = Coordinates(x + .5 - size / 2, y + .5 - size / 2, size / 2);
            var colour = FromHsv(hue, saturation, 1);
            var offset = (y * size + x) * 4;
            pixels[offset] = colour.B;
            pixels[offset + 1] = colour.G;
            pixels[offset + 2] = colour.R;
        }
        var brush = new ImageBrush(BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgr32, null, pixels, size * 4));
        brush.Freeze();
        return brush;
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        base.OnRender(drawingContext);
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var radius = Math.Max(0, Math.Min(ActualWidth, ActualHeight) / 2 - 3);
        drawingContext.DrawEllipse(Brushes.Black, null, center, radius, radius);
        drawingContext.PushOpacity(Math.Clamp(Brightness, 0, 1));
        drawingContext.DrawEllipse(Spectrum.Value, null, center, radius, radius);
        drawingContext.Pop();

        drawingContext.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb(180, 255, 255, 255)), 1), center, radius, radius);
        var selected = PointOnCircle(center, radius * Saturation, Hue);
        var ring = IsMouseCaptured ? TryFindResource("Highlight") as Brush : null;
        drawingContext.DrawEllipse(null, new Pen(Brushes.Black, 1), selected, 7.5, 7.5);
        drawingContext.DrawEllipse(null, new Pen(ring ?? Brushes.White, IsMouseCaptured ? 3 : 2), selected, 6, 6);
    }

    protected override void OnIsMouseCapturedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsMouseCapturedChanged(e);
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        if (Focusable) Focus();
        CaptureMouse();
        SetFromPoint(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
        {
            SetFromPoint(e.GetPosition(this));
            e.Handled = true;
        }
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (IsMouseCaptured)
        {
            SetFromPoint(e.GetPosition(this));
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }

    private void SetFromPoint(Point point)
    {
        var x = point.X - ActualWidth / 2;
        var y = point.Y - ActualHeight / 2;
        var radius = Math.Max(1, Math.Min(ActualWidth, ActualHeight) / 2 - 3);
        var (hue, saturation) = Coordinates(x, y, radius);
        if (hue == Hue && saturation == Saturation) return;
        _settingPoint = true;
        try { Saturation = saturation; Hue = hue; }
        finally { _settingPoint = false; }
        ColourChanged?.Invoke(this, EventArgs.Empty);
    }

    private static (double Hue, double Saturation) Coordinates(double x, double y, double radius)
    {
        var degrees = Math.Atan2(y, x) * 180 / Math.PI;
        return (degrees < 0 ? degrees + 360 : degrees, Math.Min(1, Math.Sqrt(x * x + y * y) / radius));
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            var direction = e.Key is Key.Left or Key.Down ? -1 : 1;
            var step = direction * (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 10 : 1);
            if (e.Key is Key.Left or Key.Right) Hue = (Hue + step + 360) % 360;
            else Saturation = Math.Clamp(Saturation + step / 100d, 0, 1);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    private static Point PointOnCircle(Point center, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Point(center.X + Math.Cos(radians) * radius, center.Y + Math.Sin(radians) * radius);
    }

    public static Color FromHsv(double hue, double saturation, double value)
    {
        var chroma = value * saturation;
        var x = chroma * (1 - Math.Abs((hue / 60) % 2 - 1));
        var match = value - chroma;
        var (r, g, b) = hue switch
        {
            < 60 => (chroma, x, 0d),
            < 120 => (x, chroma, 0d),
            < 180 => (0d, chroma, x),
            < 240 => (0d, x, chroma),
            < 300 => (x, 0d, chroma),
            _ => (chroma, 0d, x)
        };
        return Color.FromRgb(ToByte(r + match), ToByte(g + match), ToByte(b + match));
    }

    public static (double Hue, double Saturation, double Value) ToHsv(double red, double green, double blue)
    {
        var max = Math.Max(red, Math.Max(green, blue));
        var min = Math.Min(red, Math.Min(green, blue));
        var delta = max - min;
        var hue = delta == 0 ? 0 : max == red
            ? 60 * (((green - blue) / delta) % 6)
            : max == green
                ? 60 * (((blue - red) / delta) + 2)
                : 60 * (((red - green) / delta) + 4);
        if (hue < 0) hue += 360;
        return (hue, max == 0 ? 0 : delta / max, max);
    }

    private static void OnColourChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var wheel = (ColorWheelControl)sender;
        if (!wheel._settingPoint) wheel.ColourChanged?.Invoke(sender, EventArgs.Empty);
    }

    private static object CoerceHue(DependencyObject sender, object value) => Math.Clamp((double)value, 0, 359.999);
    private static object CoerceUnit(DependencyObject sender, object value) => Math.Clamp((double)value, 0, 1);
    private static byte ToByte(double value) => (byte)Math.Round(Math.Clamp(value, 0, 1) * byte.MaxValue);
}
