using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace PadGlow;

public sealed class ColourField : FrameworkElement
{
    private static readonly Brush Shade = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black,
        new Point(0, 0), new Point(0, 1));

    private double hue;
    public double Saturation { get; private set; } = 0.45;
    public double Value { get; private set; } = 1;
    public event RoutedEventHandler? Changed;

    public void Set(double newHue, double saturation, double value)
    {
        hue = newHue;
        Saturation = saturation;
        Value = value;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext drawing)
    {
        var bounds = new Rect(RenderSize);
        if (bounds.Width < 1 || bounds.Height < 1)
            return;

        drawing.PushClip(new RectangleGeometry(bounds, 11, 11));
        drawing.DrawRectangle(new LinearGradientBrush(Colors.White, Rgb.FromHsv(hue, 1, 1).Color,
            new Point(0, 0), new Point(1, 0)), null, bounds);
        drawing.DrawRectangle(Shade, null, bounds);
        var cursor = new Point(7 + Saturation * Math.Max(0, bounds.Width - 14),
            7 + (1 - Value) * Math.Max(0, bounds.Height - 14));
        drawing.DrawEllipse(new SolidColorBrush(Rgb.FromHsv(hue, Saturation, Value).Color),
            new Pen(Brushes.Black, 2), cursor, 6, 6);
        drawing.DrawEllipse(null, new Pen(Brushes.White, 1.5), cursor, 6, 6);
        if (IsKeyboardFocused)
            drawing.DrawRoundedRectangle(null, new Pen(Brushes.White, 1.5), bounds, 11, 11);
        drawing.Pop();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        CaptureMouse();
        UpdateFromPointer(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed)
            UpdateFromPointer(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (IsMouseCaptured)
        {
            UpdateFromPointer(e.GetPosition(this));
            ReleaseMouseCapture();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        var step = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) ? 0.10 : 0.01;
        var (saturation, value) = e.Key switch
        {
            Key.Left => (Saturation - step, Value),
            Key.Right => (Saturation + step, Value),
            Key.Up => (Saturation, Value + step),
            Key.Down => (Saturation, Value - step),
            _ => (Saturation, Value)
        };
        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            Pick(saturation, value);
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    private void UpdateFromPointer(Point point) => Pick(
        (point.X - 7) / Math.Max(1, ActualWidth - 14),
        1 - (point.Y - 7) / Math.Max(1, ActualHeight - 14));

    private void Pick(double saturation, double value)
    {
        Set(hue, Math.Clamp(saturation, 0, 1), Math.Clamp(value, 0, 1));
        Changed?.Invoke(this, new RoutedEventArgs());
    }

    protected override void OnIsKeyboardFocusedChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnIsKeyboardFocusedChanged(e);
        InvalidateVisual();
    }
}
