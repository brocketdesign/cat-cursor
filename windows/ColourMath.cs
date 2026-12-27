using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;

static class ColourMath
{
    public static Color FromHsl(double hue, double saturation, double lightness)
    {
        double chroma=(1-Math.Abs(2*lightness-1))*saturation;
        double value=lightness+chroma/2;
        return FromHsv(hue,value==0?0:chroma/value,value);
    }
    public static void ToHsl(Color colour,ref double hue,out double saturation,out double lightness)
    {
        ToHsv(colour,ref hue,out var sv,out var value);
        double chroma=value*sv; lightness=value-chroma/2;
        saturation=lightness==0||lightness==1?0:chroma/(1-Math.Abs(2*lightness-1));
    }
    public static string Hex(Color c) => $"{c.R:X2}{c.G:X2}{c.B:X2}";
    public static bool TryHex(string text, out Color colour)
    {
        text = (text ?? "").Trim(); if (text.StartsWith("#")) text = text.Substring(1);
        bool valid = text.Length == 6 && int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out _);
        int value = valid ? int.Parse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture) : 0;
        colour = Color.FromRgb((byte)(value >> 16), (byte)(value >> 8), (byte)value); return valid;
    }
    public static Color FromHsv(double h, double s, double v)
    {
        h = (h % 360 + 360) % 360 / 60;
        double c = v * s, x = c * (1 - Math.Abs(h % 2 - 1)), m = v - c;
        double r = h < 1 ? c : h < 2 ? x : h < 4 ? 0 : h < 5 ? x : c;
        double g = h < 1 ? x : h < 3 ? c : h < 4 ? x : 0;
        double b = h < 2 ? 0 : h < 3 ? x : h < 5 ? c : x;
        byte Channel(double a) => (byte)Math.Max(0, Math.Min(255, Math.Round((a + m) * 255)));
        return Color.FromRgb(Channel(r), Channel(g), Channel(b));
    }
    public static void ToHsv(Color colour, ref double hue, out double saturation, out double value)
    {
        double r = colour.R / 255.0, g = colour.G / 255.0, b = colour.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), delta = max - min;
        value = max; saturation = max == 0 ? 0 : delta / max;
        // Greys have no hue; keep the last meaningful one while editing.
        if (delta == 0) return;
        hue = max == r ? (g - b) / delta : max == g ? (b - r) / delta + 2 : (r - g) / delta + 4;
        hue = (hue * 60 + 360) % 360;
    }
}

sealed class ColourPlane : FrameworkElement
{
    public double Hue, Saturation, Value;
    public event Action Changed;
    protected override AutomationPeer OnCreateAutomationPeer() => new FrameworkElementAutomationPeer(this);
    protected override void OnRender(DrawingContext dc)
    {
        var rectangle = new Rect(0, 0, ActualWidth, ActualHeight);
        dc.PushClip(new RectangleGeometry(rectangle, 7, 7));
        dc.DrawRectangle(new SolidColorBrush(ColourMath.FromHsv(Hue, 1, 1)), null, rectangle);
        dc.DrawRectangle(new LinearGradientBrush(Colors.White, Colors.Transparent, 0), null, rectangle);
        dc.DrawRectangle(new LinearGradientBrush(Colors.Transparent, Colors.Black, 90), null, rectangle);
        dc.Pop();
        var point = new Point(Saturation * ActualWidth, (1 - Value) * ActualHeight);
        dc.DrawEllipse(null, new Pen(Brushes.Black, 3), point, 5, 5);
        dc.DrawEllipse(null, new Pen(Brushes.White, 1.8), point, 5, 5);
        if (IsKeyboardFocused) dc.DrawRoundedRectangle(null, new Pen(SystemColors.HighlightBrush, 2), rectangle, 7, 7);
    }
    void Choose(Point point)
    {
        Saturation = Math.Max(0, Math.Min(1, point.X / Math.Max(1, ActualWidth)));
        Value = 1 - Math.Max(0, Math.Min(1, point.Y / Math.Max(1, ActualHeight)));
        Changed?.Invoke();
    }
    protected override void OnMouseDown(MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left) { Focus(); CaptureMouse(); Choose(e.GetPosition(this)); e.Handled = true; } base.OnMouseDown(e); }
    protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Choose(e.GetPosition(this)); base.OnMouseMove(e); }
    protected override void OnMouseUp(MouseButtonEventArgs e) { if (e.ChangedButton == MouseButton.Left && IsMouseCaptured) { ReleaseMouseCapture(); e.Handled = true; } base.OnMouseUp(e); }
    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); base.OnLostKeyboardFocus(e); }
    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); base.OnGotKeyboardFocus(e); }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        double step = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? .1 : .01;
        if (e.Key == Key.Left) Saturation = Math.Max(0, Saturation - step);
        else if (e.Key == Key.Right) Saturation = Math.Min(1, Saturation + step);
        else if (e.Key == Key.Up) Value = Math.Min(1, Value + step);
        else if (e.Key == Key.Down) Value = Math.Max(0, Value - step);
        else { base.OnKeyDown(e); return; }
        Changed?.Invoke(); e.Handled = true;
    }
}
