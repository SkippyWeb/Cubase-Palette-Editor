using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using PaletteEditor.Core;

namespace PaletteEditor;

/// <summary>Saturation/brightness field with a hue bar below it. Drag with the mouse or use the arrow keys.</summary>
public sealed class ColorPicker : FrameworkElement
{
    private const double Bar = 20, Gap = 12;
    private static readonly Brush HueBrush = MakeHue();
    private bool _onBar;
    public Hsv Value { get; private set; } = new(0, 0, 0.5);
    public event Action? DragStarted, Picked;

    public ColorPicker() { Focusable = true; Cursor = Cursors.Cross; }

    private static Brush MakeHue()
    {
        var g = new LinearGradientBrush { StartPoint = new(0, 0), EndPoint = new(1, 0) };
        for (int i = 0; i <= 6; i++) g.GradientStops.Add(new(Ui.Media(ColorMath.FromHsv(new(i * 60, 1, 1))), i / 6.0));
        g.Freeze();
        return g;
    }

    public void Show(Hsv v) { Value = v; InvalidateVisual(); }

    private Rect Field => new(0, 0, ActualWidth, Math.Max(1, ActualHeight - Bar - Gap));
    private Rect HueBar => new(0, ActualHeight - Bar, ActualWidth, Bar);

    protected override void OnRender(DrawingContext dc)
    {
        if (ActualWidth < 1) return;
        var f = Field;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        dc.PushClip(new RectangleGeometry(f, 6, 6));
        dc.DrawRectangle(new SolidColorBrush(Ui.Media(ColorMath.FromHsv(new(Value.H, 1, 1)))), null, f);
        dc.DrawRectangle(new LinearGradientBrush(Colors.White, Color.FromArgb(0, 255, 255, 255), 0), null, f);
        dc.DrawRectangle(new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90), null, f);
        dc.Pop();
        dc.DrawRoundedRectangle(HueBrush, null, HueBar, 6, 6);
        Knob(dc, new Point(Value.S * f.Width, (1 - Value.V) * f.Height));
        Knob(dc, new Point(Value.H / 360 * ActualWidth, HueBar.Top + Bar / 2));
        if (IsKeyboardFocused) dc.DrawRoundedRectangle(null, new Pen(Brushes.White, 1), f, 6, 6);
    }

    private static void Knob(DrawingContext dc, Point p)
    {
        dc.DrawEllipse(null, new Pen(Brushes.Black, 4), p, 7, 7);
        dc.DrawEllipse(null, new Pen(Brushes.White, 2), p, 7, 7);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        Focus();
        _onBar = e.GetPosition(this).Y > Field.Bottom + Gap / 2;
        DragStarted?.Invoke();
        CaptureMouse();
        Pick(e.GetPosition(this));
    }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Pick(e.GetPosition(this)); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) => ReleaseMouseCapture();
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) => InvalidateVisual();

    protected override void OnKeyDown(KeyEventArgs e)
    {
        bool hue = Keyboard.Modifiers == ModifierKeys.Shift;
        if (Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;
        var v = Value;
        Hsv? n = e.Key switch
        {
            Key.Left => hue ? v with { H = Math.Max(0, v.H - 2) } : v with { S = Math.Max(0, v.S - .01) },
            Key.Right => hue ? v with { H = Math.Min(359.9, v.H + 2) } : v with { S = Math.Min(1, v.S + .01) },
            Key.Up => v with { V = Math.Min(1, v.V + .01) },
            Key.Down => v with { V = Math.Max(0, v.V - .01) },
            _ => null,
        };
        if (n == null) return;
        e.Handled = true;
        Show(n.Value);
        Picked?.Invoke();
    }

    private void Pick(Point p)
    {
        double x = Math.Clamp(p.X / ActualWidth, 0, 1);
        Show(_onBar ? Value with { H = Math.Min(x * 360, 359.9) } : Value with { S = x, V = 1 - Math.Clamp(p.Y / Field.Height, 0, 1) });
        Picked?.Invoke();
    }
}
