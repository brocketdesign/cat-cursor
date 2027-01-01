using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Orientation = System.Windows.Controls.Orientation;
using Skin = global::Style;

/// How the settings look and move. Yarn is what everybody starts with; the other one is "parts".
static class Toy
{
    static readonly Dictionary<string, SolidColorBrush> made = new Dictionary<string, SolidColorBrush>();
    public static Color C(string hex) { var c = Skin.Rgb(hex); return Color.FromRgb(c.R, c.G, c.B); }
    public static SolidColorBrush B(string hex, double a = 1)
    {
        string k = hex + a; if (made.TryGetValue(k, out var b)) return b; if (made.Count > 500) made.Clear();
        b = new SolidColorBrush(C(hex)) { Opacity = a }; b.Freeze(); return made[k] = b;
    }
    public static bool Yarn(Model m) => m.set.look != "parts";
    public static string Accent(Model m) => Yarn(m) ? "C23A54" : "E5B437";
    public static string Card(Model m) => Yarn(m) ? "FBF1E6" : "FFFAEC";
    public static string Page(Model m) => Yarn(m) ? "EDC5C3" : "F1E0B2";          // behind the cards
    public static string Tile(Model m) => Yarn(m) ? "FFFFFF" : "F7EBC8";          // on a card
    public static string Soft(Model m) => Yarn(m) ? "7B4349" : "6E5A2B";          // quiet text on the page
    public static string Ink(Model m) => Yarn(m) ? "FFFFFF" : "111111";           // on top of the accent
    public static bool Moves => SystemParameters.ClientAreaAnimation;

    public static Pen Line(Brush b, double w) { var p = new Pen(b, w) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round }; p.Freeze(); return p; }
    public static Geometry Shape(Point from, bool closed, Action<StreamGeometryContext> draw) { var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(from, closed, closed); draw(c); } g.Freeze(); return g; }
    static Geometry Poly(params double[] p) => Shape(new Point(p[0], p[1]), true, c => { for (int i = 2; i < p.Length; i += 2) c.LineTo(new Point(p[i], p[i + 1]), true, true); });
    static Geometry Curve(double ax, double ay, double bx, double by, double cx, double cy, double dx, double dy) => Shape(new Point(ax, ay), false, c => c.BezierTo(new Point(bx, by), new Point(cx, cy), new Point(dx, dy), true, true));
    static Geometry Bow(double ax, double ay, double bx, double by, double cx, double cy) => Shape(new Point(ax, ay), false, c => c.QuadraticBezierTo(new Point(bx, by), new Point(cx, cy), true, true));

    /// The small drawings: handles of the "cat parts" sliders, and the tabs. Drawn on a square of 52.
    public static void Bit(DrawingContext g, string bit, double side, double f, Skin s)
    {
        g.PushTransform(new ScaleTransform(side / 52, side / 52));
        Brush fur = B(s.fur), two = B(s.fur2), dark = B(s.pupil), shade = B("000000", 0.2); var rim = Line(shade, 1);
        void Oval(Brush b, Pen p, double x, double y, double rx, double ry) => g.DrawEllipse(b, p, new Point(x, y), rx, ry);
        void Paw(double z)
        {
            g.PushTransform(new TranslateTransform(26, 27)); g.PushTransform(new ScaleTransform(z, z));
            foreach (var t in new[] { new[] { 0, 7, 13, 10.5 }, new[] { -15, -4, 4.8, 6.5 }, new[] { -5.5, -12, 4.8, 6.5 }, new[] { 5.5, -12, 4.8, 6.5 }, new[] { 15, -4, 4.8, 6.5 } }) Oval(fur, rim, t[0], t[1], t[2], t[3]);
            g.Pop(); g.Pop();
        }
        switch (bit)
        {
            case "eyeSize": { double r = 8 + 13 * f; Oval(B(s.eye), Line(shade, 1.5), 26, 26, r, r); Oval(dark, null, 26, 26, r * 0.6, r * 0.6); Oval(Brushes.White, null, 28 + 3 * f, 23 - 3 * f, 2 + 2 * f, 2 + 2 * f); break; }
            case "pupilSize": Oval(B(s.eye), Line(shade, 1.5), 26, 26, 20, 20); Oval(dark, null, 26, 26, 3 + 13 * f, 16); Oval(Brushes.White, null, 31, 19, 3.5, 3.5); break;
            case "body": foreach (double x in new[] { 20 - 6 * f, 32 + 6 * f }) Oval(two, rim, x, 39, 4.5, 4.5); g.DrawRoundedRectangle(fur, rim, new Rect(16 - 10 * f, 13, 20 + 20 * f, 26), 13, 13); break;
            case "head": Face(g, 26, 29, 0.62 + 0.5 * f, s); break;
            case "ears": { double t = 30 - 25 * f; foreach (double x in new[] { 14.0, 38 }) { var e = Poly(x - 9, 42, x, t, x + 9, 42); g.DrawGeometry(null, Line(shade, 6), e); g.DrawGeometry(fur, Line(fur, 4), e); g.DrawGeometry(B(s.inner), null, Poly(x - 4, 40, x, t + 10, x + 4, 40)); } break; }
            case "tail": { var p = Curve(10, 42, 14 + 22 * f, 46, 22 + 22 * f, 40 - 10 * f, 18 + 18 * f, 34 - 26 * f); g.DrawGeometry(null, Line(shade, 9.5), p); g.DrawGeometry(null, Line(fur, 8), p); break; }
            case "fluff": { var p = Curve(13, 40, 32, 43, 39, 30, 32, 15); g.DrawGeometry(null, Line(shade, 6.5 + 17 * f), p); g.DrawGeometry(null, Line(fur, 5 + 17 * f), p); g.DrawLine(Line(two, 3 + 14 * f), new Point(33, 18), new Point(32, 14)); break; }
            case "hair": for (int i = 0; i < 12; i++) { double a = i * Math.PI / 6, z = 14 + 9 * f; var p = Poly(26 + 12 * Math.Cos(a - 0.26), 26 + 12 * Math.Sin(a - 0.26), 26 + z * Math.Cos(a), 26 + z * Math.Sin(a), 26 + 12 * Math.Cos(a + 0.26), 26 + 12 * Math.Sin(a + 0.26)); g.DrawGeometry(null, Line(shade, 2.5), p); g.DrawGeometry(fur, Line(fur, 1), p); } Oval(fur, null, 26, 26, 14, 14); break;
            case "edge": { double r = 13 + 4 * f; Oval(null, Line(B("000000", 0.22), 2.5 + 8 * f), 26, 26, r, r); Oval(null, Line(B(s.outline), 1 + 8 * f), 26, 26, r, r); Oval(fur, null, 26, 26, 12, 12); break; }
            case "size": Paw(0.45 + 0.6 * f); break;
            case "opacity": g.PushOpacity(0.15 + 0.85 * f); Paw(0.95); g.Pop(); break;
            case "volume": Oval(dark, null, 14, 26, 4 + 3 * f, 4 + 3 * f); for (int i = 0; i < 3; i++) { double x = 23 + i * 7, h = 7 + i * 4; g.DrawGeometry(null, Line(B(s.pupil, f > i * 0.33 ? 1 : 0.15), 4), Bow(x, 26 - h, x + 7, 26, x, 26 + h)); } break;
            case "coat": { var r = new Rect(8, 11, 36, 30); g.DrawRoundedRectangle(fur, rim, r, 12, 12); g.PushClip(new RectangleGeometry(r, 12, 12)); foreach (double x in new[] { 17.0, 26, 35 }) g.DrawGeometry(null, Line(two, 4.5), Bow(x + 3, 9, x - 4, 20, x + 1, 30)); g.Pop(); break; }
            case "extras": { var k = B(s.accessoryColor); foreach (var p in new[] { Poly(26, 26, 8, 15, 8, 37), Poly(26, 26, 44, 15, 44, 37) }) { g.DrawGeometry(null, Line(shade, 6), p); g.DrawGeometry(k, Line(k, 4), p); } Oval(k, Line(B("000000", 0.35), 1.5), 26, 26, 6, 6); break; }
        }
        g.Pop();
    }
    public static void Face(DrawingContext g, double x, double y, double z, Skin s)
    {
        g.PushTransform(new TranslateTransform(x, y)); g.PushTransform(new ScaleTransform(z, z));
        var e = Poly(-17, -2, -14, -23, -3, -13, 3, -13, 14, -23, 17, -2); Brush fur = B(s.fur), shade = B("000000", 0.22); var o = new Point(0, 0);
        g.DrawGeometry(null, Line(shade, 5), e); g.DrawEllipse(null, Line(shade, 2.4), o, 18, 15); g.DrawGeometry(fur, Line(fur, 3), e); g.DrawEllipse(fur, null, o, 18, 15);
        foreach (double m in new[] { -7.5, 7.5 }) { g.DrawEllipse(B(s.eye), null, new Point(m, 0), 4.5, 4.5); g.DrawEllipse(B(s.pupil), null, new Point(m, 0), 2.8, 2.8); }
        g.Pop(); g.Pop();
    }
    public static void Ball(DrawingContext g, double x, double y, double r, string hex, double turn)
    {
        g.PushTransform(new TranslateTransform(x, y)); g.PushTransform(new RotateTransform(turn)); g.PushTransform(new ScaleTransform(r / 21, r / 21));
        g.DrawEllipse(B(hex), Line(B("000000", 0.18), 1), new Point(0, 0), 21, 21); g.PushClip(new EllipseGeometry(new Point(0, 0), 21, 21));
        Pen dark = Line(B("000000", 0.22), 2.2), light = Line(B("FFFFFF", 0.55), 2.2);
        foreach (var a in new[] { new[] { -6.0, 20, -14, 2, -2, -20 }, new[] { 5.0, 20, -2, 2, 9, -18 } }) g.DrawGeometry(null, dark, Bow(a[0], a[1], a[2], a[3], a[4], a[5]));
        foreach (var a in new[] { new[] { -18.0, -8, 2, -18, 18, -4 }, new[] { -20.0, 1, 2, -11, 21, 4 }, new[] { -17.0, 10, 2, -2, 18, 11 } }) g.DrawGeometry(null, light, Bow(a[0], a[1], a[2], a[3], a[4], a[5]));
        g.Pop(); g.Pop(); g.Pop(); g.Pop();
    }
    /// A speech bubble with a tail.
    public static void Bubble(DrawingContext g, Size z, Brush fill)
    {
        double h = z.Height - 7, w = z.Width - 1; if (h < 4 || w < 4) return;
        var body = new RectangleGeometry(new Rect(0.5, 0.5, w, h), Math.Min(13, h / 2), Math.Min(13, h / 2));
        g.DrawGeometry(fill, new Pen(B("000000", 0.16), 1), new CombinedGeometry(GeometryCombineMode.Union, body, Poly(w * 0.24, h - 3, w * 0.2, h + 6, w * 0.42, h - 3)));
    }

    public static readonly ResourceDictionary Looks = (ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='focus'><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Border Margin='-2' CornerRadius='12' BorderThickness='2' BorderBrush='#1D1D1F'/></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='bare' TargetType='Button'>
    <Setter Property='FocusVisualStyle' Value='{StaticResource focus}'/><Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border x:Name='b' Background='Transparent'><ContentPresenter/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='.86'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='.65'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='switch' TargetType='CheckBox'>
    <Setter Property='FocusVisualStyle' Value='{StaticResource focus}'/><Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'><Border x:Name='b' Background='Transparent'><ContentPresenter/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>");
    public static System.Windows.Style Get(string key) => (System.Windows.Style)Looks[key];
    public static TextBlock Name(string t) => new TextBlock { Text = t, FontSize = 12.5, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
}

/// Any small drawing.
sealed class Pic : FrameworkElement
{
    readonly Action<DrawingContext, Size> draw;
    public Pic(double w, double h, Action<DrawingContext, Size> d) { draw = d; if (w > 0) Width = w; if (h > 0) Height = h; IsHitTestVisible = false; }
    protected override void OnRender(DrawingContext g) => draw(g, RenderSize);
}

/// A slider drawn as a rolling ball of yarn, or as a part of the cat. Keys and screen readers work as with any slider.
sealed class PlaySlider : Slider
{
    readonly Model model; readonly string bit; double grab, push; DateTime from; bool live;
    public PlaySlider(Model m, string b, double lo, double hi)
    {
        model = m; bit = b; Minimum = lo; Maximum = hi; SmallChange = (hi - lo) / 50; LargeChange = (hi - lo) / 10; Height = 40; Template = null; Focusable = true; FocusVisualStyle = Toy.Get("focus"); Cursor = System.Windows.Input.Cursors.Hand;
        Unloaded += (o, e) => Stop();
    }
    double F => Math.Max(0, Math.Min(1, (Value - Minimum) / (Maximum - Minimum)));
    double R => Toy.Yarn(model) ? 18 : 20;
    double Run => Math.Max(1, ActualWidth - 2 * R);
    void Put(double x) => Value = Minimum + Math.Max(0, Math.Min(1, (x - grab - R) / Run)) * (Maximum - Minimum);
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); double x = e.GetPosition(this).X; grab = x - (R + F * Run); if (Math.Abs(grab) > R) grab = 0; Put(x); e.Handled = true; }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (IsMouseCaptured) Put(e.GetPosition(this).X); }
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); e.Handled = true; }
    protected override void OnValueChanged(double old, double now)
    {
        base.OnValueChanged(old, now); InvalidateVisual(); if (model == null || !IsLoaded || !Toy.Moves || !Toy.Yarn(model)) return;
        push = Math.Max(-1, Math.Min(1, Wave(false) + (now - old) / (Maximum - Minimum) * 5)); from = DateTime.UtcNow; if (!live) { live = true; CompositionTarget.Rendering += Tick; }
    }
    double Wave(bool swing) { if (!live) return 0; double t = (DateTime.UtcNow - from).TotalSeconds; return push * Math.Exp(-t * 3.6) * (swing ? Math.Cos(t * 26) : 1); }
    void Tick(object o, EventArgs e) { if ((DateTime.UtcNow - from).TotalSeconds > 1.4) Stop(); InvalidateVisual(); }
    void Stop() { if (live) CompositionTarget.Rendering -= Tick; live = false; }
    protected override void OnRender(DrawingContext g)
    {
        double w = ActualWidth, h = ActualHeight, f = F, x = R + f * Run, y = h / 2; g.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h)); if (w < 60) return;
        if (!IsEnabled) g.PushOpacity(0.45);
        if (Toy.Yarn(model))
        {
            y += 7; int n = Math.Max(1, (int)Math.Round(x / 20)); double s = (x - 4) / n, a = (4.5 + Wave(true) * 12) * (1 + (1 - f) * 0.5);
            var rest = new Pen(Toy.B("D9C6B1"), 3) { DashStyle = new DashStyle(new[] { 0, 3.0 }, 0), DashCap = PenLineCap.Round }; g.DrawLine(rest, new Point(x, y), new Point(w - 4, y));
            var p = Toy.Shape(new Point(4, y), false, c => { for (int i = 0; i < n; i++) c.QuadraticBezierTo(new Point(4 + s * (i + 0.5), y + (i % 2 == 0 ? a : -a)), new Point(4 + s * (i + 1), y), true, true); });
            g.DrawGeometry(null, Toy.Line(Toy.B("C23A54"), 5.5), p); g.DrawGeometry(null, new Pen(Toy.B("FFFFFF", 0.4), 1.8) { DashStyle = new DashStyle(new[] { 1.7, 3.3 }, 0), DashCap = PenLineCap.Flat }, p);
            g.DrawEllipse(Toy.B("8B6A4A"), null, new Point(4.5, y), 4.5, 4.5); Toy.Ball(g, x, h / 2, R - 1, "C23A54", x / R * 57);
        }
        else
        {
            Geometry Wedge(double to) { double t = 1.5 + 5.5 * to / w; return Toy.Shape(new Point(0, y - 1.5), true, c => { c.LineTo(new Point(to, y - t), true, true); c.LineTo(new Point(to, y + t), true, true); c.LineTo(new Point(0, y + 1.5), true, true); }); }
            g.DrawGeometry(Toy.B("E2E0DB"), null, Wedge(w)); g.DrawGeometry(Toy.B("E5B437"), null, Wedge(x));
            for (int i = 3; i > 0; i--) g.DrawEllipse(Toy.B("000000", 0.07), null, new Point(x, y + 1), R - 1 + i * 0.8, R - 1 + i * 0.8);
            g.DrawEllipse(Brushes.White, null, new Point(x, y), R - 0.5, R - 0.5); g.PushTransform(new TranslateTransform(x - 17, y - 17)); Toy.Bit(g, bit, 34, f, model.Current); g.Pop();
        }
        if (!IsEnabled) g.Pop();
    }
}

/// A switch: the ball rolls along its strand, or the cat's head slides across.
sealed class PlaySwitch : CheckBox
{
    static readonly DependencyProperty AtProperty = DependencyProperty.Register("At", typeof(double), typeof(PlaySwitch), new PropertyMetadata(0.0, (o, e) => ((PlaySwitch)o).knob?.InvalidateVisual()));
    readonly Pic knob; public readonly TextBlock Words;
    public PlaySwitch(Model m, string text, bool plain = false)
    {
        Style = Toy.Get("switch"); Words = Toy.Name(text); Words.VerticalAlignment = VerticalAlignment.Center; HorizontalContentAlignment = HorizontalAlignment.Stretch;
        knob = new Pic(54, 30, (g, z) =>
        {
            double at = (double)GetValue(AtProperty); bool on = IsChecked == true;
            if (Toy.Yarn(m)) { g.DrawRoundedRectangle(Toy.B(on ? "C23A54" : "D9C6B1"), null, new Rect(3, 13, 48, 4), 2, 2); Toy.Ball(g, 13.5 + 27 * at, 15, 12.5, on ? "C23A54" : "B9A58F", 250 * at); }
            else { g.DrawRoundedRectangle(Toy.B(on ? "E5B437" : "D2CFC8"), null, new Rect(2, 2, 50, 26), 13, 13); Toy.Face(g, 14 + 26 * at, 16.4, 0.68, m.Current); }
        }) { VerticalAlignment = VerticalAlignment.Center };
        var d = new DockPanel(); DockPanel.SetDock(knob, Dock.Right); if (plain) Words.Margin = new Thickness(0, 0, 9, 0); else Words.Margin = new Thickness(0, 0, 8, 0); d.Children.Add(knob); d.Children.Add(Words); Content = d; AutomationProperties.SetName(this, text);
    }
    public void Redraw() => knob.InvalidateVisual();
    void Go()
    {
        double to = IsChecked == true ? 1 : 0; if (knob == null) return;
        if (IsLoaded && Toy.Moves) BeginAnimation(AtProperty, new DoubleAnimation(to, TimeSpan.FromSeconds(0.32)) { EasingFunction = new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut } });
        else { BeginAnimation(AtProperty, null); SetValue(AtProperty, to); }
        knob.InvalidateVisual();
    }
    protected override void OnChecked(RoutedEventArgs e) { base.OnChecked(e); Go(); }
    protected override void OnUnchecked(RoutedEventArgs e) { base.OnUnchecked(e); Go(); }
}
