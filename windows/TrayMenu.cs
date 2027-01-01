using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Path = System.Windows.Shapes.Path;

/// The menu behind the tray icon: a cream card on a pink page, drawn the way the Studio window is.
sealed class TrayMenu : Window
{
    static TrayMenu showing;
    readonly Model model; readonly Overlay overlay; readonly Action openStudio, quit;
    readonly StackPanel list = new StackPanel { Margin = new Thickness(2) };
    readonly DispatcherTimer linger = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) };
    Border styleRow; Popup styles; bool closing;

    Brush Card => Toy.B(Toy.Card(model)); Brush Page => Toy.B(Toy.Page(model)); Brush Accent => Toy.B(Toy.Accent(model)); Brush Ink => Toy.B(Toy.Ink(model));
    static readonly Brush Dark = Toy.B("111111"), Clear = Brushes.Transparent, Rule = Toy.B("000000", 0.12);
    Brush Quiet => Toy.B(Toy.Soft(model), 0.7);

    public TrayMenu(Model m, Overlay o, Action studio, Action shut)
    {
        model = m; overlay = o; openStudio = studio; quit = shut;
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
        ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual; FontSize = 13; UseLayoutRounding = true;
        Resources.MergedDictionaries.Add(Studio.Look);

        Fill();
        Content = new Border
        {
            CornerRadius = new CornerRadius(22), Background = Page, Padding = new Thickness(4), Margin = new Thickness(14), MinWidth = 236,
            Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Opacity = 0.22, Direction = 270, Color = Colors.Black },
            Child = new Border { CornerRadius = new CornerRadius(18), Background = Card, Padding = new Thickness(7), Child = list }
        };
        Deactivated += (o, e) => Dismiss();
        PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) { e.Handled = true; Dismiss(); } };
        Closed += (o, e) => { linger.Stop(); if (styles != null) styles.IsOpen = false; if (showing == this) showing = null; };
        linger.Tick += (o, e) =>
        {
            linger.Stop();
            if (styleRow != null && styleRow.IsMouseOver) return;
            if (styles != null && styles.Child is UIElement u && u.IsMouseOver) return;
            if (styles != null) styles.IsOpen = false;
        };
    }

    /// Closing can raise Deactivated again, and a window may only be closed once.
    internal void Dismiss() { if (closing) return; closing = true; Close(); }

    void Fill()
    {
        Add(Lang.L(model.set.enabled ? "menu.off" : "menu.on"), () => model.Toggle(!model.set.enabled), false, "Ctrl+Alt+Shift+C");
        RuleLine();
        styleRow = Row(Lang.L("menu.style") + "  ›", null);
        styleRow.MouseEnter += (o, e) => { linger.Stop(); ShowStyles(); };
        styleRow.MouseLeave += (o, e) => { linger.Stop(); linger.Start(); };
        styleRow.MouseLeftButtonUp += (o, e) => { e.Handled = true; if (styles != null && styles.IsOpen) styles.IsOpen = false; else ShowStyles(); };
        list.Children.Add(styleRow);
        Add(Lang.L(overlay.HasYarn ? "menu.yarnAway" : "menu.yarnThrow"), overlay.ToggleYarn, ok: model.set.enabled);
        Add(Lang.L("menu.sounds"), () => { model.set.sounds = !model.set.sounds; model.NotifySettingsChanged(); model.Sound(Act.meow); }, model.set.sounds);
        Add(Lang.L("menu.hideShot"), () => { model.set.hideShot = !model.set.hideShot; model.NotifySettingsChanged(); }, model.set.hideShot);
        RuleLine();
        Add(Lang.L("menu.customize"), openStudio);
        Add(Lang.L("menu.quit"), quit);
    }

    void RuleLine() => list.Children.Add(new Border { Height = 1, Background = Rule, Margin = new Thickness(8, 5, 8, 5) });

    static Path Tick()
    {
        return new Path
        {
            Data = Geometry.Parse("M 1,5.4 L 4.6,9 L 11.6,1.2"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            Width = 12, Height = 10, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden, IsHitTestVisible = false
        };
    }

    void Add(string text, Action act, bool on = false, string keys = null, bool ok = true) => list.Children.Add(Row(text, act, on, keys, ok));

    Border Row(string text, Action act, bool on = false, string keys = null, bool ok = true)
    {
        var hot = new Border { CornerRadius = new CornerRadius(11), Background = Clear, Padding = new Thickness(8, 7, 8, 7), SnapsToDevicePixels = true, Cursor = Cursors.Hand };
        var tick = Tick(); tick.Stroke = Accent; tick.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        var label = new TextBlock { Text = text, VerticalAlignment = VerticalAlignment.Center, Foreground = Dark, TextTrimming = TextTrimming.CharacterEllipsis };
        var tip = new TextBlock { Text = keys ?? "", FontSize = 11.5, Margin = new Thickness(24, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Quiet };
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(18) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(tick, 0); Grid.SetColumn(label, 1); Grid.SetColumn(tip, 2);
        g.Children.Add(tick); g.Children.Add(label); g.Children.Add(tip); hot.Child = g;

        void Paint(bool on2) { hot.Background = on2 ? Accent : Clear; label.Foreground = on2 ? Ink : Dark; tick.Stroke = on2 ? Ink : Accent; tip.Foreground = on2 ? Ink : Quiet; }
        hot.MouseEnter += (o, e) => Paint(true);
        hot.MouseLeave += (o, e) => Paint(false);
        if (act != null) hot.MouseLeftButtonUp += (o, e) => { e.Handled = true; Dismiss(); act(); };
        if (!ok) { hot.Opacity = 0.4; hot.IsHitTestVisible = false; }
        return hot;
    }

    public void ShowStyles()
    {
        if (styles == null)
        {
            var items = new StackPanel();
            foreach (var s in model.All)
            {
                string id = s.id;
                var pic = new Image { Source = Studio.Thumb(s), Width = 34, Height = 34, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality);
                var label = new TextBlock { Text = s.Title, Margin = new Thickness(9, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = Dark, TextTrimming = TextTrimming.CharacterEllipsis };
                var tick = Tick(); tick.Stroke = Accent; tick.Margin = new Thickness(14, 0, 4, 0); tick.Visibility = id == model.Current.id ? Visibility.Visible : Visibility.Hidden; tick.HorizontalAlignment = HorizontalAlignment.Right;
                var row = new Border { CornerRadius = new CornerRadius(11), Background = Clear, Padding = new Thickness(5, 4, 6, 4), Cursor = Cursors.Hand };
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(pic, 0); Grid.SetColumn(label, 1); Grid.SetColumn(tick, 2);
                g.Children.Add(pic); g.Children.Add(label); g.Children.Add(tick); row.Child = g;
                bool painting = false;
                void Paint(bool on2) { if (painting) return; painting = true; row.Background = on2 ? Accent : Clear; label.Foreground = on2 ? Ink : Dark; tick.Stroke = on2 ? Ink : Accent; painting = false; }
                row.MouseEnter += (o, e) => Paint(true);
                row.MouseLeave += (o, e) => Paint(false);
                row.MouseLeftButtonUp += (o, e) => { e.Handled = true; Dismiss(); model.Select(id); };
                items.Children.Add(row);
            }
            var scroller = new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, MaxHeight = 440 };
            var body = new Border
            {
                CornerRadius = new CornerRadius(18), Background = Card, BorderBrush = Rule, BorderThickness = new Thickness(1), Padding = new Thickness(6), Margin = new Thickness(12), MinWidth = 190,
                Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = 0.2, Direction = 270, Color = Colors.Black }, Child = scroller
            };
            styles = new Popup { Child = body, PlacementTarget = styleRow, Placement = PlacementMode.Right, HorizontalOffset = 14, VerticalOffset = -30, AllowsTransparency = true, StaysOpen = true, PopupAnimation = PopupAnimation.Fade };
            body.MouseEnter += (o, e) => linger.Stop();
            body.MouseLeave += (o, e) => { linger.Stop(); linger.Start(); };
        }
        // Near the tray the menu sits at the right edge of the screen: there is no room on the
        // right, and a Popup placed that way never opens.  Pick the side with room.
        var wa = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).WorkingArea;
        var rowX = styleRow.PointToScreen(new Point(0, 0)).X;
        bool right = rowX + styleRow.ActualWidth + 230 <= wa.Right;
        styles.Placement = right ? PlacementMode.Right : PlacementMode.Left;
        styles.HorizontalOffset = right ? 14 : -14;
        styles.IsOpen = true;
    }

    public bool StylesOpen => styles != null && styles.IsOpen;
    internal bool RowHovered => styleRow != null && styleRow.IsMouseOver;
    internal Point StyleRowPoint() => styleRow.PointToScreen(new Point(styleRow.ActualWidth / 2, styleRow.ActualHeight / 2));
    internal Point StyleListPoint()
    {
        if (styles?.Child is UIElement c) try { return c.PointToScreen(new Point(c.RenderSize.Width / 2, c.RenderSize.Height / 2)); } catch (InvalidOperationException) { return new Point(-2, -2); }
        return new Point(-1, -1);
    }
    internal bool StyleConnected => styles?.Child is UIElement c && PresentationSource.FromVisual(c) != null;
    internal string StyleInfo()
    {
        var c = styles?.Child as UIElement;
        if (c == null) return "no popup";
        var src = PresentationSource.FromVisual(c);
        string pos = "-";
        if (src != null) { try { var p = c.PointToScreen(new Point(0, 0)); pos = p.X + "," + p.Y; } catch { } }
        return "open=" + styles.IsOpen + " connected=" + (src != null) + " size=" + c.RenderSize.Width + "x" + c.RenderSize.Height + " at " + pos + " pt=" + styles.PlacementTarget?.ToString();
    }

    public void ShowAt(System.Drawing.Point p)
    {
        if (showing != null) showing.Dismiss();
        showing = this;
        Left = p.X / 2.0; Top = p.Y / 2.0;
        Show(); UpdateLayout();
        var src = PresentationSource.FromVisual(this);
        double sx = src?.CompositionTarget?.TransformToDevice.M11 ?? 1, sy = src?.CompositionTarget?.TransformToDevice.M22 ?? 1;
        var wa = System.Windows.Forms.Screen.FromPoint(p).WorkingArea;
        double w = ActualWidth * sx, h = ActualHeight * sy;
        double left = p.X - w + 16, top = p.Y - h + 16;      // the menu grows up and left from the pointer
        left = Math.Max(wa.Left + 6, Math.Min(left, wa.Right - 6 - w));
        top = Math.Max(wa.Top + 6, Math.Min(top, wa.Bottom - 6 - h));
        Left = left / sx; Top = top / sy;
        Activate();
    }
}
