using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Image = System.Windows.Controls.Image;
using Orientation = System.Windows.Controls.Orientation;
using TextBox = System.Windows.Controls.TextBox;
using Skin = global::Style;

/// The window where you pick, change and make characters.
sealed class Studio : Window
{
    Brush Gold => Toy.B(Toy.Accent(model)); Brush Page => Toy.B(Toy.Page(model)); Brush Card => Toy.B(Toy.Card(model)); Brush Soft => Toy.B(Toy.Soft(model)); Brush Dark => Toy.B("111111"); Brush Ink => Toy.B(Toy.Ink(model));
    static Brush B(string hex) { var c = Skin.Rgb(hex); var b = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B)); b.Freeze(); return b; }
    internal static readonly ResourceDictionary Look = (ResourceDictionary)XamlReader.Parse(@"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='focus'><Setter Property='Control.Template'><Setter.Value><ControlTemplate><Border Margin='-2' CornerRadius='15' BorderThickness='2' BorderBrush='#1D1D1F'/></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='pill' TargetType='Button'>
    <Setter Property='Background' Value='#F5F5F3'/><Setter Property='Foreground' Value='#111111'/><Setter Property='FontSize' Value='12.5'/><Setter Property='FocusVisualStyle' Value='{StaticResource focus}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Border x:Name='b' Background='{TemplateBinding Background}' CornerRadius='14' Height='28' Padding='13,0'><ContentPresenter VerticalAlignment='Center' HorizontalAlignment='Center'/></Border>
      <ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='.82'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='.6'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='b' Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='tile' TargetType='Button'>
    <Setter Property='Background' Value='#F5F5F3'/><Setter Property='FocusVisualStyle' Value='{StaticResource focus}'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'><Border Background='{TemplateBinding Background}' CornerRadius='12' Padding='4,6'><ContentPresenter/></Border></ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='page' TargetType='RepeatButton'><Setter Property='Focusable' Value='False'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></Setter.Value></Setter></Style>
  <Style x:Key='grip' TargetType='Thumb'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Thumb'><Border Background='Transparent'><Border x:Name='g' Background='#000000' Opacity='.2' CornerRadius='3' Margin='2'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='g' Property='Opacity' Value='.4'/></Trigger></ControlTemplate.Triggers></ControlTemplate></Setter.Value></Setter></Style>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track' IsDirectionReversed='True'>
      <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Style='{StaticResource page}'/></Track.DecreaseRepeatButton><Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Style='{StaticResource page}'/></Track.IncreaseRepeatButton><Track.Thumb><Thumb Style='{StaticResource grip}'/></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter>
    <Style.Triggers><Trigger Property='Orientation' Value='Horizontal'>
      <Setter Property='Width' Value='Auto'/><Setter Property='Height' Value='10'/><Setter Property='MinHeight' Value='10'/>
      <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Track x:Name='PART_Track'>
        <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageLeftCommand' Style='{StaticResource page}'/></Track.DecreaseRepeatButton><Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageRightCommand' Style='{StaticResource page}'/></Track.IncreaseRepeatButton><Track.Thumb><Thumb Style='{StaticResource grip}'/></Track.Thumb></Track></ControlTemplate></Setter.Value></Setter>
    </Trigger></Style.Triggers>
  </Style>
</ResourceDictionary>");

    readonly Model model; readonly Animator anim = new Animator(); Act act = Act.idle; bool bones, filling; int tab;
    readonly Image stage = new Image { Stretch = Stretch.Fill }, badge = new Image { Width = 36, Height = 36, VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel side = new StackPanel { Margin = new Thickness(14) }, gallery = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 20, 14) };
    readonly ScrollViewer shelf = new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled }, panel = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    readonly PlaySwitch power; readonly Button bone, delete; readonly Button[] tabs = new Button[Tabs.Length]; readonly Border card; readonly Popup talk = new Popup { StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.Fade, Placement = PlacementMode.Bottom }; DateTime hushed; readonly List<Button> looks = new List<Button>();
    static readonly string[,] Names = { { "edit.coat", "coat" }, { "edit.face", "pupilSize" }, { "edit.shape", "ears" }, { "edit.extras", "extras" }, { "edit.sticker", "edge" }, { "tab.cursor", "size" } }; static readonly int[] Tabs = { 0, 1, 2, 3, 4, 5 };
    readonly Dictionary<Act, Button> moves = new Dictionary<Act, Button>();
    WriteableBitmap frame; Surface canvas; TimeSpan last; string shown = "", listed = "", form = ""; Button globe; readonly DispatcherTimer sign = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.3) }; readonly TextBlock turn; readonly List<Button> pills = new List<Button>(); readonly List<Action> words = new List<Action>();

    public Studio(Model m, int firstTab = 0)
    {
        model = m; tab = firstTab; Resources = Look; Title = "Cat Cursor"; Width = 1010; Height = 780; MinWidth = 910; MinHeight = 700; Background = Page; FontSize = 13; UseLayoutRounding = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen; MaxHeight = SystemParameters.WorkArea.Height; MaxWidth = Math.Max(1010, SystemParameters.WorkArea.Width);

        power = new PlaySwitch(model, "", true) { VerticalAlignment = VerticalAlignment.Center }; power.Words.FontSize = 13; AutomationProperties.SetName(power, "Cat cursor");
        power.Click += (o, e) => model.Toggle(power.IsChecked == true);
        var head = new DockPanel { Margin = new Thickness(20, 14, 20, 6) }; DockPanel.SetDock(power, Dock.Right); head.Children.Add(power);
        globe = Bare(null, Globe); globe.VerticalAlignment = VerticalAlignment.Center; globe.Margin = new Thickness(0, 0, 18, 0); DockPanel.SetDock(globe, Dock.Right); head.Children.Add(globe); talk.PlacementTarget = globe; talk.Closed += (o, e) => { talk.Child = null; hushed = DateTime.UtcNow; };
        var pair = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2) };
        foreach (var k in new[] { "yarn", "parts" })
        {
            var b = Bare(new Border { Width = 36, Height = 28, CornerRadius = new CornerRadius(14), Child = k == "yarn" ? new Pic(22, 22, (g, z) => Toy.Ball(g, 11, 11, 10, "C23A54", 0)) : new Pic(24, 24, (g, z) => Toy.Bit(g, "ears", 24, 0.8, model.Current)) }, () => { model.Dress(k); form = ""; Refresh(); });
            b.Tag = k; looks.Add(b); pair.Children.Add(b); words.Add(() => b.ToolTip = L("look.title") + ": " + L("look." + k));
        }
        var both = new Border { CornerRadius = new CornerRadius(16), Background = Toy.B("000000", 0.08), Child = pair, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 14, 0) }; DockPanel.SetDock(both, Dock.Right); head.Children.Add(both); head.Children.Add(badge);
        head.Children.Add(new TextBlock { Text = "Cat Cursor", FontSize = 17, FontWeight = FontWeights.Bold, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });

        // The big preview
        var view = new Canvas { Width = 436, Height = 326, ClipToBounds = true, Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.SizeWE, HorizontalAlignment = HorizontalAlignment.Center };
        var floor = new Ellipse { Width = 300, Height = 126, Fill = new SolidColorBrush(Color.FromArgb(14, 0, 0, 0)) }; Canvas.SetLeft(floor, 68); Canvas.SetTop(floor, 174); view.Children.Add(floor);
        stage.Width = 436; stage.Height = 400; Canvas.SetTop(stage, -57); view.Children.Add(stage);
        double grab = 0; view.MouseLeftButtonDown += (o, e) => { grab = e.GetPosition(view).X; view.CaptureMouse(); }; view.MouseLeftButtonUp += (o, e) => view.ReleaseMouseCapture();
        view.MouseMove += (o, e) => { if (!view.IsMouseCaptured) return; double x = e.GetPosition(view).X; anim.heading = M.wrapAngle(anim.heading + (float)(x - grab) * 0.014f); grab = x; };
        bone = Pill("stage.bones", () => { bones = !bones; Colours(); });
        var corner = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom };
        turn = new TextBlock { FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }; words.Add(() => turn.Text = L("stage.turn")); corner.Children.Add(turn); corner.Children.Add(bone);
        var top = new Grid { Height = 326 }; top.Children.Add(view); top.Children.Add(corner);
        var wrap = new Rows { Margin = new Thickness(0, 12, 0, 0) };
        foreach (Act a in Enum.GetValues(typeof(Act))) { var b = Pill("move." + a, () => { Play(a); model.Sound(a); }); b.Margin = new Thickness(3); moves[a] = b; wrap.Children.Add(b); }
        var left = new StackPanel(); left.Children.Add(top); left.Children.Add(wrap);

        // Style and cursor settings
        var row = new UniformGrid { Rows = 1, Margin = new Thickness(-3, 0, -3, 8) };
        for (int i = 0; i < tabs.Length; i++)
        {
            int n = i; tabs[i] = Bare(new Border { Height = 44, CornerRadius = new CornerRadius(14), Child = new Pic(34, 34, (g, z) => Toy.Bit(g, Names[n, 1], 34, 0.62, model.Current)) }, () => Tab(n)); tabs[i].Margin = new Thickness(3, 0, 3, 0); row.Children.Add(tabs[i]); words.Add(() => tabs[n].ToolTip = L(Names[n, 0]));
        }
        panel.Content = side; card = new Border { CornerRadius = new CornerRadius(16), Child = panel, Padding = new Thickness(0, 4, 2, 4) };
        var right = new DockPanel { Width = 340, Margin = new Thickness(18, 0, 0, 0) }; DockPanel.SetDock(row, Dock.Top); right.Children.Add(row); right.Children.Add(card);
        var mid = new DockPanel { Margin = new Thickness(20, 0, 20, 0) }; DockPanel.SetDock(right, Dock.Right); mid.Children.Add(right); mid.Children.Add(left);

        // The shelf of styles
        delete = Pill("gallery.delete", AskDelete);
        var bar = new DockPanel { Margin = new Thickness(20, 12, 20, 8), LastChildFill = false };
        var styles = new TextBlock { FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center }; words.Add(() => styles.Text = L("gallery.title")); bar.Children.Add(styles);
        foreach (var b in new[] { delete, Pill("gallery.copy", model.Duplicate), Pill("gallery.surprise", () => model.Add(Skin.Surprise())) }) { b.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(b, Dock.Right); bar.Children.Add(b); }
        shelf.Content = gallery; shelf.PreviewMouseWheel += (o, e) => { shelf.ScrollToHorizontalOffset(shelf.HorizontalOffset - e.Delta); e.Handled = true; };
        var foot = new StackPanel(); foot.Children.Add(bar); foot.Children.Add(shelf);

        var all = new DockPanel(); DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(foot, Dock.Bottom); all.Children.Add(head); all.Children.Add(foot); all.Children.Add(mid); Content = all;
        sign.Tick += (o, e) => { sign.Stop(); Icon = Source(Still.AppIcon(model.Current, 128)); };       // the taskbar icon follows once things settle
        Speak(); Play(Act.idle); Tab(tab); Refresh();
        model.Changed += Refresh; model.Toggled += Refresh; model.Spoke += Speak; model.SettingsChanged += Refresh; CompositionTarget.Rendering += Tick;
        Closed += (o, e) => { model.Changed -= Refresh; model.Toggled -= Refresh; model.Spoke -= Speak; model.SettingsChanged -= Refresh; CompositionTarget.Rendering -= Tick; sign.Stop(); talk.IsOpen = false; canvas?.Dispose(); model.Save(); };
    }

    static string L(string key, params string[] fill) => Lang.L(key, fill);
    Button Pill(string key, Action a, bool stays = true) { var b = new Button { Style = (System.Windows.Style)Look["pill"] }; if (key != "") { b.Content = L(key); if (stays) { words.Add(() => b.Content = L(key)); pills.Add(b); } } b.Click += (o, e) => a(); return b; }

    // ---- languages
    void Speak()
    {
        FontFamily = new FontFamily(Lang.Font); try { Language = XmlLanguage.GetLanguage(Lang.Now.code == "" ? "en" : Lang.Now.code); } catch (ArgumentException) { }
        foreach (var w in words) w();
        globe.Content = Hello(L("word.meow"), Lang.Now.name); AutomationProperties.SetName(globe, L("language.title") + ": " + Lang.Now.name); listed = form = ""; Refresh();
    }
    static Button Bare(object content, Action a) { var b = new Button { Style = Toy.Get("bare"), Content = content }; b.Click += (o, e) => a(); return b; }
    static Grid Say(string word, double size, double h, string fill, string ink)
    {
        var g = new Grid { Height = h }; g.Children.Add(new Pic(0, 0, (d, z) => Toy.Bubble(d, z, Toy.B(fill))));
        g.Children.Add(new Viewbox { StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(10, 0, 10, 7), Child = new TextBlock { Text = word, FontSize = size, FontWeight = FontWeights.Black, Foreground = Toy.B(ink) } }); return g;
    }
    /// The cat says hello in the language it speaks. People who can't read the current one still find it by its name.
    static StackPanel Hello(string word, string name)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal }; var b = Say(word, 11.5, 30, "FFFFFF", "111111"); b.Margin = new Thickness(0, 3, 7, 0); p.Children.Add(b);
        p.Children.Add(new TextBlock { Text = name, FontSize = 13, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); return p;
    }
    /// Every language shows how its cats say hello.
    public Border Languages()
    {
        var all = new StackPanel(); all.Children.Add(new TextBlock { Text = L("language.title"), FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) }); var grid = new UniformGrid { Columns = 2, Margin = new Thickness(-6, 0, -6, 0) };
        void Card(string id, global::Language l, string name)
        {
            bool on = id == "" ? Lang.All.All(x => x.id != model.set.language) : id == model.set.language; string word = l.texts.TryGetValue("word.meow", out var w) ? w : Lang.English.texts["word.meow"];
            var p = new StackPanel(); p.Children.Add(Say(word, 17, 46, on ? Toy.Accent(model) : "FFFFFF", on ? Toy.Ink(model) : "111111"));
            var line = new DockPanel { Margin = new Thickness(0, 3, 0, 0) }; line.Children.Add(new Pic(22, 22, (g, z) => Toy.Face(g, 11, 12.8, 0.5, model.Current)) { Margin = new Thickness(0, 0, 5, 0) });
            line.Children.Add(new TextBlock { Text = name, FontSize = 12.5, FontWeight = on ? FontWeights.Bold : FontWeights.Medium, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center }); p.Children.Add(line);
            var b = Bare(p, () => { talk.IsOpen = false; model.Speak(id); }); b.Tag = "language"; b.Margin = new Thickness(6, 0, 6, 12); AutomationProperties.SetName(b, name); if (on) AutomationProperties.SetItemStatus(b, L("state.on")); grid.Children.Add(b);
        }
        Card("", Lang.Match(System.Globalization.CultureInfo.CurrentUICulture.Name) ?? Lang.English, L("language.auto")); foreach (var l in Lang.All) Card(l.id, l, l.ToString());
        all.Children.Add(new ScrollViewer { Content = grid, MaxHeight = 330, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        void Act(string key, Action a) { var b = Bare(new Border { Height = 30, CornerRadius = new CornerRadius(9), Background = Toy.B("000000", 0.06), Padding = new Thickness(11, 0, 11, 0), Child = new TextBlock { Text = L(key), FontSize = 12.5, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center } }, () => { talk.IsOpen = false; Dispatcher.BeginInvoke(a); }); b.Margin = new Thickness(0, 0, 0, 6); all.Children.Add(b); }
        Act("language.add", AddLanguage); Act("language.create", CreateLanguage); if (Lang.Now.file != null) Act("language.remove", () => Try(() => { Lang.Remove(Lang.Now); model.Speak(""); }));
        var box = new Border { Width = 316, Background = Toy.B(Toy.Card(model)), CornerRadius = new CornerRadius(16), BorderBrush = Toy.B("000000", 0.14), BorderThickness = new Thickness(1), Padding = new Thickness(16, 14, 16, 10), Margin = new Thickness(0, 6, 0, 0), Child = all };
        System.Windows.Documents.TextElement.SetFontFamily(box, FontFamily); System.Windows.Documents.TextElement.SetForeground(box, Toy.B("111111")); KeyboardNavigation.SetTabNavigation(box, KeyboardNavigationMode.Cycle);
        box.PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) { talk.IsOpen = false; globe.Focus(); e.Handled = true; } }; box.Loaded += (o, e) => box.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)); return box;
    }
    void Globe() { if ((DateTime.UtcNow - hushed).TotalSeconds < 0.25) return; talk.Child = Languages(); talk.IsOpen = true; }
    void Tell(string s) => System.Windows.MessageBox.Show(this, s, "Cat Cursor");
    void Try(Action a) { try { a(); } catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException) { Tell(e.Message); } }
    void AddLanguage()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = L("language.pick"), Filter = "JSON|*.json" }; if (d.ShowDialog(this) != true) return;
        Try(() =>
        {
            try { var l = Lang.Add(d.FileName); model.Speak(l.id); Tell(L("language.added", "name", l.name, "done", l.texts.Keys.Count(k => Lang.English.texts.ContainsKey(k) && global::Language.Base(k) == k).ToString(), "total", Lang.English.texts.Keys.Count(k => global::Language.Base(k) == k).ToString())); }
            catch (global::Language.Problem e) { Tell(L("language.bad", "reason", L(e.Message))); }
        });
    }
    void CreateLanguage()
    {
        var d = new Microsoft.Win32.SaveFileDialog { FileName = "my-language.json", Filter = "JSON|*.json" }; if (d.ShowDialog(this) != true) return;
        Try(() => { System.IO.File.WriteAllText(d.FileName, Lang.Template()); System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + d.FileName + "\""); Tell(L("language.created")); });
    }
    void Play(Act a) { act = a; Colours(); if (a == Act.play) anim.toys = Toys.Read(model.set.toy); anim.play(a, true); }
    /// The chosen design colours the whole window.
    void Colours()
    {
        Background = Page; turn.Foreground = Soft;
        foreach (var p in pills) { bool on = p == moves[act] || bones && p == bone; p.Background = on ? Gold : Card; p.Foreground = on ? Ink : Dark; }
    }
    void Tab(int i) { tab = i; form = ""; Fill(); panel.ScrollToTop(); }

    void Tick(object o, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime; if (now == last || WindowState == WindowState.Minimized) return;
        float dt = last == TimeSpan.Zero ? 1 / 60f : M.clamp((float)(now - last).TotalSeconds, 0.001f, 0.05f); last = now;
        anim.gait = act == Act.run ? 2.7f : 1.5f; anim.step(dt);
        if (act.Duration() != null && anim.finished) Play(Act.idle);
        double z = 436 / 240.0 * VisualTreeHelper.GetDpi(this).DpiScaleX; int w = (int)(240 * z), h = (int)(220 * z);
        if (canvas == null || canvas.w != w) { canvas?.Dispose(); canvas = new Surface(w, h); frame = new WriteableBitmap(w, h, 96, 96, PixelFormats.Pbgra32, null); stage.Source = frame; }
        Still.Live(canvas, anim, model.Current, (float)z, 0, 0, bones);
        Native.GdiFlush(); frame.WritePixels(new Int32Rect(0, 0, w, h), canvas.bits, w * h * 4, w * 4);
    }

    static readonly Dictionary<string, BitmapSource> thumbs = new Dictionary<string, BitmapSource>();
    static BitmapSource Source(System.Drawing.Bitmap b)
    {
        using (b)
        {
            var d = b.LockBits(new System.Drawing.Rectangle(0, 0, b.Width, b.Height), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            try { var s = BitmapSource.Create(b.Width, b.Height, 96, 96, PixelFormats.Pbgra32, null, d.Scan0, d.Stride * d.Height, d.Stride); s.Freeze(); return s; } finally { b.UnlockBits(d); }
        }
    }
    public static System.Drawing.Bitmap ThumbPicture(Style s, int px) => Still.Image(s, heading: -2.2f, scale: px / (s.animal == Animal.picture ? 136f : 142f) + 0.0001f, crop: s.animal == Animal.picture ? new System.Drawing.RectangleF(52, 40, 136, 136) : new System.Drawing.RectangleF(52, 38, 142, 142));
    public static BitmapSource Thumb(Style s)
    {
        if (thumbs.TryGetValue(s.Key, out var hit)) return hit;
        if (thumbs.Count > 150) thumbs.Clear();
        return thumbs[s.Key] = Source(ThumbPicture(s, 144));
    }

    void Refresh()
    {
        var s = model.Current; power.IsChecked = model.set.enabled; power.Words.Text = L(model.set.enabled ? "state.on" : "state.off"); power.Redraw();
        foreach (var b in looks) { bool on = (string)b.Tag == "yarn" == Toy.Yarn(model); var f = (Border)b.Content; f.Background = on ? Brushes.White : Brushes.Transparent; f.Child.InvalidateVisual(); AutomationProperties.SetName(b, L("look.title") + ": " + L("look." + b.Tag)); AutomationProperties.SetItemStatus(b, on ? L("state.on") : ""); }
        delete.Visibility = s.IsBuiltin ? Visibility.Collapsed : Visibility.Visible; bone.IsEnabled = s.animal != Animal.picture;
        Colours(); string face = s.Key + model.set.look; if (shown != face) { shown = face; badge.Source = Source(Still.Badge(s, 72)); sign.Stop(); sign.Start(); }
        var list = model.custom.AsEnumerable().Reverse().Concat(Skin.Builtins).ToList(); string now = model.set.look + s.id + string.Join("\n", list.Select(x => x.Key));
        if (listed != now)
        {
            listed = now; gallery.Children.Clear(); Button on = null;
            foreach (var x in list)
            {
                var c = new StackPanel { Width = 78 }; c.Children.Add(new Image { Source = Thumb(x), Width = 72, Height = 72 });
                c.Children.Add(new TextBlock { Text = x.Title, FontSize = 11.5, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = x.id == s.id ? FontWeights.Bold : FontWeights.Normal, Foreground = x.id == s.id ? Ink : Dark });
                var b = new Button { Content = c, Style = (System.Windows.Style)Look["tile"], Margin = new Thickness(0, 0, 8, 0), Background = x.id == s.id ? Gold : Card }; AutomationProperties.SetName(b, x.Title);
                string id = x.id; b.Click += (o, e) => model.Select(id); gallery.Children.Add(b); if (x.id == s.id) on = b;
            }
            on?.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (on.IsDescendantOf(shelf)) on.BringIntoView(); }));
        }
        Fill();
    }
    void AskDelete()
    {
        var s = model.Current;
        if (System.Windows.MessageBox.Show(this, L("delete.ask", "name", s.Title) + " " + L("delete.warning"), L("delete.title"), MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) == MessageBoxResult.OK) model.Remove(s);
    }

    // ---- the form on the right. It is only rebuilt when different rows are needed, so typing keeps its place.
    readonly List<Action<Style>> updates = new List<Action<Style>>();
    void Fill()
    {
        var s = model.Current;
        bool pic = s.animal == Animal.picture; int open = pic && tab > 0 && tab < 4 ? 0 : tab; card.Background = Toy.B(Toy.Card(model));
        for (int i = 0; i < tabs.Length; i++) { var b = (Border)tabs[i].Content; b.Background = Toy.B(i == open ? Toy.Accent(model) : Toy.Card(model)); b.Child.InvalidateVisual(); tabs[i].Visibility = pic && i > 0 && i < 4 ? Visibility.Collapsed : Visibility.Visible; AutomationProperties.SetName(tabs[i], L(Names[i, 0])); AutomationProperties.SetItemStatus(tabs[i], i == open ? L("state.on") : ""); }
        string need = open == 5 ? "cursor " + model.set.look : $"{open} {model.set.look} {s.animal} {s.pattern == Pattern.solid} {s.accessory == Accessory.none} {(int)s.pattern >= 6} {s.power}";
        if (need != form)
        {
            string was = Keyboard.FocusedElement is FrameworkElement k && side.IsAncestorOf(k) ? AutomationProperties.GetName(k) : ""; form = need; side.Children.Clear(); updates.Clear();
            side.Children.Add(new TextBlock { Text = L(Names[open, 0]), FontSize = 15, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 10) });
            if (open == 5) CursorForm(); else StyleForm(s, open);
            if (was != "") Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => Inside(side).FirstOrDefault(x => x.Focusable && AutomationProperties.GetName(x) == was)?.Focus()));
        }
        filling = true; foreach (var u in updates) u(s); filling = false;
    }
    void Head(string t) => side.Children.Add(new TextBlock { Text = t, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 10, 0, 6) });
    TextBlock Note(string t) { var n = new TextBlock { Text = t, FontSize = 12, Foreground = Soft, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, -4, 0, 10), LineHeight = 18 }; side.Children.Add(n); return n; }
    static IEnumerable<FrameworkElement> Inside(DependencyObject o) { foreach (var c in LogicalTreeHelper.GetChildren(o).OfType<FrameworkElement>()) { yield return c; foreach (var d in Inside(c)) yield return d; } }
    void Row(string t, FrameworkElement e) { var l = Toy.Name(t); l.Margin = new Thickness(0, 0, 0, 4); AutomationProperties.SetName(e, t); side.Children.Add(l); e.Margin = new Thickness(0, 0, 0, 11); side.Children.Add(e); }
    void Words(string t, Func<Style, string> get, Action<Style, string> put, int max = 40)
    {
        var b = new TextBox { MaxLength = max, Height = 32, VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(7, 0, 7, 0), BorderBrush = Toy.B("000000", 0.2) }; b.Resources.Add(typeof(Border), new System.Windows.Style(typeof(Border)) { Setters = { new Setter(Border.CornerRadiusProperty, new CornerRadius(10)) } });
        b.TextChanged += (o, e) => { if (!filling) model.Edit(s => put(s, b.Text)); }; updates.Add(s => { if (b.Text != get(s)) b.Text = get(s); }); Row(t, b);
    }
    /// Choices as pictures of the character itself.
    void Pick(string t, string[] names, Func<Style, int> get, Action<Style, int> put, Action<Style, int> picture = null)
    {
        var grid = new UniformGrid { Columns = 4 }; var tiles = new List<Tuple<Button, Border, TextBlock, Image>>();
        for (int i = 0; i < names.Length; i++)
        {
            int n = i; var im = new Image { Width = 50, Height = 50 }; var l = new TextBlock { Text = names[i], FontSize = 10.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap }; var p = new StackPanel(); p.Children.Add(im); p.Children.Add(l);
            var f = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(3, 4, 3, 5), Child = p }; var b = Bare(f, () => model.Edit(s => put(s, n))); b.Tag = "tile"; b.Margin = new Thickness(0, 0, 6, 6); AutomationProperties.SetName(b, t + ": " + names[i]); grid.Children.Add(b); tiles.Add(Tuple.Create(b, f, l, im));
        }
        updates.Add(s =>
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                bool on = get(s) == i; var x = tiles[i]; x.Item2.Background = Toy.B(on ? Toy.Accent(model) : Toy.Tile(model)); x.Item3.Foreground = Toy.B(on ? Toy.Ink(model) : "111111"); x.Item3.FontWeight = on ? FontWeights.Bold : FontWeights.Normal; AutomationProperties.SetItemStatus(x.Item1, on ? L("state.on") : "");
                var c = s.Copy(); (picture ?? put)(c, i); c.id = c.name = ""; x.Item4.Source = Thumb(c);
            }
        });
        Row(t, grid); grid.Margin = new Thickness(0, 0, -6, 6);
    }
    /// The hero's power: seven tiles with small drawn icons.
    void PowerPick(string t)
    {
        var grid = new UniformGrid { Columns = 4 }; var tiles = new List<Tuple<Button, Border, TextBlock, Pic>>();
        var all = (Power[])Enum.GetValues(typeof(Power));
        for (int i = 0; i < all.Length; i++)
        {
            Power pw = all[i]; var im = new Pic(50, 50, (g, z) => PowerIcon(g, pw, z.Width, model.Current.accent)) { HorizontalAlignment = HorizontalAlignment.Center };
            var l = new TextBlock { Text = L("power." + pw), FontSize = 10.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap };
            var p = new StackPanel(); p.Children.Add(im); p.Children.Add(l);
            var f = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(3, 4, 3, 5), Child = p };
            var b = Bare(f, () => model.Edit(s => s.power = pw)); b.Tag = "tile"; b.Margin = new Thickness(0, 0, 6, 6); AutomationProperties.SetName(b, t + ": " + L("power." + pw)); grid.Children.Add(b);
            tiles.Add(Tuple.Create(b, f, l, im));
        }
        updates.Add(s =>
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                bool on = s.power == all[i]; var x = tiles[i];
                x.Item2.Background = Toy.B(on ? Toy.Accent(model) : Toy.Tile(model)); x.Item3.Foreground = Toy.B(on ? Toy.Ink(model) : "111111"); x.Item3.FontWeight = on ? FontWeights.Bold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(x.Item1, on ? L("state.on") : ""); x.Item4.InvalidateVisual();
            }
        });
        Row(t, grid); grid.Margin = new Thickness(0, 0, -6, 6);
    }
    static void PowerIcon(DrawingContext g, Power p, double side, string hex)
    {
        if (side <= 0) return;
        g.PushTransform(new ScaleTransform(side / 52, side / 52));
        var b = Toy.B(hex); var pen = Toy.Line(b, 3.4);
        Geometry Poly(params double[] pt) => Toy.Shape(new Point(pt[0], pt[1]), true, c => { for (int i = 2; i < pt.Length; i += 2) c.LineTo(new Point(pt[i], pt[i + 1]), true, true); });
        switch (p)
        {
            case Power.none:
                g.DrawEllipse(null, pen, new Point(26, 26), 13.5, 13.5); g.DrawLine(pen, new Point(16, 36), new Point(36, 16));
                break;
            case Power.lightning:
                g.DrawGeometry(b, pen, Poly(30, 4, 11, 29, 23, 29, 19, 48, 41, 21, 28, 21));
                break;
            case Power.fire:
                g.DrawGeometry(b, pen, Toy.Shape(new Point(26, 47), true, c =>
                {
                    c.BezierTo(new Point(9, 36), new Point(13, 24), new Point(19, 17), true, true);
                    c.BezierTo(new Point(18, 24), new Point(22, 27), new Point(23, 22), true, true);
                    c.BezierTo(new Point(22, 13), new Point(26, 8), new Point(27, 4), true, true);
                    c.BezierTo(new Point(32, 10), new Point(35, 18), new Point(32, 26), true, true);
                    c.BezierTo(new Point(34, 24), new Point(36, 21), new Point(36, 18), true, true);
                    c.BezierTo(new Point(43, 28), new Point(43, 41), new Point(26, 47), true, true);
                }));
                break;
            case Power.ice:
                for (int i = 0; i < 3; i++)
                {
                    double a = i * Math.PI / 3, cx = Math.Cos(a), sy = Math.Sin(a);
                    g.DrawLine(pen, new Point(26 - cx * 19, 26 - sy * 19), new Point(26 + cx * 19, 26 + sy * 19));
                    foreach (double sgn in new[] { -1.0, 1.0 })
                    {
                        double bx = 26 + cx * 13 * sgn, by = 26 + sy * 13 * sgn;
                        foreach (double t in new[] { -1.0, 1.0 }) { double a2 = a + t * Math.PI / 3 * 0.8; g.DrawLine(Toy.Line(b, 2.6), new Point(bx, by), new Point(bx + Math.Cos(a2) * 6 * sgn, by + Math.Sin(a2) * 6 * sgn)); }
                    }
                }
                break;
            case Power.quake:
                g.DrawGeometry(null, pen, Toy.Shape(new Point(4, 42), false, c => { c.LineTo(new Point(17, 18), true, true); c.LineTo(new Point(25, 31), true, true); c.LineTo(new Point(34, 12), true, true); c.LineTo(new Point(48, 42), true, true); }));
                g.DrawLine(pen, new Point(6, 45), new Point(46, 45));
                break;
            case Power.shadow:
                g.DrawEllipse(b, null, new Point(19, 28), 10, 10); g.DrawEllipse(b, null, new Point(33, 24), 11, 11); g.DrawEllipse(b, null, new Point(27, 32), 9, 8);
                g.DrawRoundedRectangle(b, null, new Rect(11, 27, 30, 12), 6, 6);
                break;
            case Power.stars:
                g.DrawGeometry(b, pen, Poly(24, 3, 29, 19, 45, 24, 29, 29, 24, 45, 19, 29, 3, 24, 19, 19));
                g.DrawGeometry(b, null, Poly(39, 31, 41, 38, 48, 40, 41, 42, 39, 49, 37, 42, 30, 40, 37, 38));
                break;
        }
        g.Pop();
    }
    PlaySlider Slide(string t, string bit, double lo, double hi, Func<Style, double> get, Action<Style, double> put) => Slide(t, bit, lo, hi, get, v => model.Edit(s => put(s, v)));
    PlaySlider Slide(string t, string bit, double lo, double hi, Func<Style, double> get, Action<double> put)
    {
        var b = new PlaySlider(model, bit, lo, hi); b.ValueChanged += (o, e) => { if (!filling) put(b.Value); };
        updates.Add(s => { if (Math.Abs(b.Value - get(s)) > 1e-4) b.Value = get(s); b.InvalidateVisual(); }); Row(t, b); return b;
    }
    /// Ready-made colours, and a dialog for any other one.
    static readonly string[] Paints = { "050505", "FFFFFF", "8A5A3C", "F08A2C", "F3CB57", "D8382E", "F2A0B5", "8E4FD0", "3E86D0" };
    void Tint(string t, Func<Style, string> get, Action<Style, string> put)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal }; var dots = new List<Tuple<Button, Pic, string>>();
        var ring = new Pic(27, 27, (g, z) => { for (int i = 0; i < 24; i++) { double a = i * Math.PI / 12, b = a + 0.3; g.DrawGeometry(Hue(i * 15), null, Toy.Shape(new Point(13.5, 13.5), true, c => { c.LineTo(new Point(13.5 + 13.5 * Math.Sin(a), 13.5 - 13.5 * Math.Cos(a)), true, true); c.LineTo(new Point(13.5 + 13.5 * Math.Sin(b), 13.5 - 13.5 * Math.Cos(b)), true, true); })); } g.DrawEllipse(Toy.B(get(model.Current)), new Pen(Brushes.White, 1.5), new Point(13.5, 13.5), 8.5, 8.5); });
        var any = Bare(ring, () => { using (var d = new System.Windows.Forms.ColorDialog { FullOpen = true, Color = Skin.Rgb(get(model.Current)) }) if (d.ShowDialog(new Owner(this)) == System.Windows.Forms.DialogResult.OK) { string h = Skin.Hex(d.Color.R, d.Color.G, d.Color.B); model.Edit(s => put(s, h)); } });
        any.ToolTip = L("edit.anyColour"); AutomationProperties.SetName(any, t + ": " + L("edit.anyColour")); line.Children.Add(any);
        foreach (var h in Paints)
        {
            var p = new Pic(27, 27, (g, z) => { var m = new Point(13.5, 13.5); if (Toy.Yarn(model)) Toy.Ball(g, 13.5, 13.5, 11, h, 0); else g.DrawEllipse(Toy.B(h), new Pen(Toy.B("000000", 0.18), 1), m, 11, 11); if (string.Equals(get(model.Current), h, StringComparison.OrdinalIgnoreCase)) g.DrawEllipse(null, new Pen(Toy.B("111111"), 2), m, 12.5, 12.5); });
            var b = Bare(p, () => model.Edit(s => put(s, h))); b.Tag = "tile"; b.Margin = new Thickness(2.5, 0, 0, 0); AutomationProperties.SetName(b, t + " #" + h); line.Children.Add(b); dots.Add(Tuple.Create(b, p, h));
        }
        updates.Add(s => { ring.InvalidateVisual(); foreach (var d in dots) { d.Item2.InvalidateVisual(); AutomationProperties.SetItemStatus(d.Item1, string.Equals(get(s), d.Item3, StringComparison.OrdinalIgnoreCase) ? L("state.on") : ""); } }); Row(t, line);
    }
    static Brush Hue(int h) { double x = 1 - Math.Abs(h / 60.0 % 2 - 1); byte A(double v) => (byte)(255 * v); var c = h < 60 ? Color.FromRgb(255, A(x), 0) : h < 120 ? Color.FromRgb(A(x), 255, 0) : h < 180 ? Color.FromRgb(0, 255, A(x)) : h < 240 ? Color.FromRgb(0, A(x), 255) : h < 300 ? Color.FromRgb(A(x), 0, 255) : Color.FromRgb(255, 0, A(x)); return new SolidColorBrush(c); }
    sealed class Owner : System.Windows.Forms.IWin32Window { readonly Window w; public Owner(Window w) { this.w = w; } public IntPtr Handle => new System.Windows.Interop.WindowInteropHelper(w).Handle; }
    PlaySwitch Check(string t, Func<bool> get, Action<bool> put)
    {
        var b = new PlaySwitch(model, t) { Margin = new Thickness(0, 0, 0, 7) }; b.Click += (o, e) => put(b.IsChecked == true);
        updates.Add(s => { b.IsChecked = get(); b.Redraw(); }); side.Children.Add(b); return b;
    }

    void StyleForm(Style s, int open)
    {
        if (open == 0)
        {
            Words(L("edit.name"), x => x.Title, (x, v) => { if (v != x.Title) x.name = v; });
            var note = Note(L("edit.copyNote")); updates.Add(x => note.Visibility = x.IsBuiltin ? Visibility.Visible : Visibility.Collapsed);
            Pick(L("edit.character"), Skin.AnimalLabels, x => (int)x.animal, (x, i) => { var a = (Animal)i; if (x.word == Skin.Word(x.animal)) x.word = Skin.Word(a); if (a == Animal.fox) x.fluff = 2.4f; else if (x.animal == Animal.fox) x.fluff = 1; x.animal = a; }, (x, i) => { x.animal = (Animal)i; if (x.animal == Animal.picture && string.IsNullOrEmpty(x.imageFile) && string.IsNullOrEmpty(x.emoji)) x.emoji = "\U0001F438"; });
            if (s.animal == Animal.picture)
            {
                Words(L("edit.emoji"), x => x.emoji, (x, v) => { x.emoji = Last(v); x.imageFile = null; });
                Note(L("edit.emojiNote"));
                var b = Pill("edit.ownPicture", ChoosePicture, false); b.HorizontalAlignment = HorizontalAlignment.Left; b.Background = Toy.B("000000", 0.08); side.Children.Add(b); return;
            }
            Pick(L("edit.pattern"), Skin.PatternLabels, x => (int)x.pattern, (x, i) => x.pattern = (Pattern)i);
            Tint(L("edit.mainColour"), x => x.fur, (x, v) => x.fur = v);
            if (s.pattern != Pattern.solid || s.animal == Animal.bear) Tint(L("edit.secondColour"), x => x.fur2, (x, v) => x.fur2 = v);
            Tint(L("edit.insideEars"), x => x.inner, (x, v) => x.inner = v);
        }
        else if (open == 1)
        {
            Slide(L("edit.eyeSize"), "eyeSize", 0.6, 1.4, x => x.eyeSize, (x, v) => x.eyeSize = (float)v); Slide(L("edit.pupilSize"), "pupilSize", 0.3, 0.95, x => x.pupilSize, (x, v) => x.pupilSize = (float)v);
            Tint(L("edit.eyes"), x => x.eye, (x, v) => x.eye = v); Tint(L("edit.pupils"), x => x.pupil, (x, v) => x.pupil = v);
            if (s.animal == Animal.cat || s.animal == Animal.bunny || s.animal == Animal.bear) Check(L("edit.nose"), () => model.Current.nose, v => model.Edit(x => x.nose = v));
        }
        else if (open == 2)
        {
            Slide(L("edit.body"), "body", 0.8, 1.35, x => x.chub, (x, v) => x.chub = (float)v); Slide(L("edit.head"), "head", 0.8, 1.25, x => x.head, (x, v) => x.head = (float)v);
            Slide(L("edit.ears"), "ears", 0.5, 1.5, x => x.ears, (x, v) => x.ears = (float)v); Slide(L("edit.tail"), "tail", 0.4, 1.3, x => x.tail, (x, v) => x.tail = (float)v);
            if (s.animal != Animal.bunny && s.animal != Animal.bear) Slide(L("edit.fluff"), "fluff", 0.8, 3, x => x.fluff, (x, v) => x.fluff = (float)v);
        }
        else if (open == 3)
        {
            Pick(L("edit.wearing"), Skin.AccessoryLabels, x => (int)x.accessory, (x, i) => x.accessory = (Accessory)i);
            if (s.accessory != Accessory.none || (int)s.pattern >= 6) Tint(L("edit.itsColour"), x => x.accessoryColor, (x, v) => x.accessoryColor = v);
            PowerPick(L("edit.power"));
            if (s.power != Power.none) Tint(L("edit.powerColour"), x => x.accent, (x, v) => x.accent = v);
        }
        else
        {
            Slide(L("edit.edgeWidth"), "edge", 0, 2, x => x.outlineWidth, (x, v) => x.outlineWidth = (float)v); Tint(L("edit.edgeColour"), x => x.outline, (x, v) => x.outline = v);
            Words(L("edit.says"), x => x.Says, (x, v) => { if (v != x.Says) x.word = v; }, 10);
            if (s.power == Power.none) Tint(L("edit.hearts"), x => x.accent, (x, v) => x.accent = v);
        }
    }
    static string Last(string v) { var e = System.Globalization.StringInfo.GetTextElementEnumerator(v); string l = ""; while (e.MoveNext()) { var t = e.GetTextElement(); l = l.EndsWith("\u200D") || t == "\uFE0F" || t == "\u200D" || t.StartsWith("\u200D") ? l + t : t; } return l; }
    void ChoosePicture()
    {
        var d = new Microsoft.Win32.OpenFileDialog { Title = L("picture.pick"), Filter = L("picture.files").Replace("|", "") + "|*.png;*.jpg;*.jpeg;*.gif;*.bmp;*.tif;*.tiff" };
        if (d.ShowDialog(this) != true) return;
        try { using (System.Drawing.Image.FromFile(d.FileName)) { } model.UsePicture(d.FileName); }
        catch (Exception e) when (e is OutOfMemoryException || e is System.IO.IOException || e is UnauthorizedAccessException) { System.Windows.MessageBox.Show(this, L("picture.bad"), "Cat Cursor"); }
    }

    void CursorForm()
    {
        var c = model.set; PlaySlider vol = null; PlaySwitch dot = null;
        PlaySlider Level(string t, string bit, double lo, double hi, Func<double> get, Action<double> put) => Slide(t, bit, lo, hi, s => get(), v => { put(v); model.SaveSoon(); });
        void Line() => side.Children.Add(new Border { Height = 1, Background = Toy.B("000000", 0.1), Margin = new Thickness(0, 4, 0, 12) });
        Level(L("cursor.size"), "size", 36, 150, () => c.size, v => c.size = v); Level(L("cursor.opacity"), "opacity", 0.3, 1, () => c.opacity, v => c.opacity = v); Line(); ToyTiles(); Line();
        Check(L("cursor.hideArrow"), () => c.hidePointer, v => { c.hidePointer = v; dot.IsEnabled = v; model.SaveSoon(); });
        dot = Check(L("cursor.dot"), () => c.showDot, v => { c.showDot = v; model.SaveSoon(); }); dot.IsEnabled = c.hidePointer;
        Check(L("cursor.typing"), () => c.hideTyping, v => { c.hideTyping = v; model.SaveSoon(); }); Check(L("cursor.naps"), () => c.naps, v => { c.naps = v; model.SaveSoon(); });
        Check(L("cursor.hideShot"), () => c.hideShot, v => { c.hideShot = v; model.SaveSoon(); }); Line();
        Check(L("cursor.sounds"), () => c.sounds, v => { c.sounds = v; vol.IsEnabled = v; model.SaveSoon(); model.Sound(Act.meow); });
        vol = Level(L("cursor.volume"), "volume", 0.05, 1, () => c.soundVolume, v => { c.soundVolume = v; model.Sound(Act.meow); }); vol.IsEnabled = c.sounds; Line();
        Check(L("cursor.login"), () => model.AtLogin, v => { try { model.AtLogin = v; } catch (Exception e) when (e is UnauthorizedAccessException || e is System.Security.SecurityException) { System.Windows.MessageBox.Show(this, L("cursor.loginRefused", "reason", e.Message), "Cat Cursor"); } Fill(); }); Line();
        Head(L("cursor.reactsTitle"));
        Note(string.Join("\n", new[] { "click", "drag", "scroll", "volume", "gentle", "hard", "opening", "alone" }.Select(k => L("reacts." + k))));
        Note(L("cursor.shortcut", "keys", "Ctrl + Alt + Shift + C"));
    }

    void ToyTiles()
    {
        var grid = new UniformGrid { Columns = 3 };
        foreach (Plaything k in Enum.GetValues(typeof(Plaything)))
        {
            string name = L("toy." + k); var l = new TextBlock { Text = name, FontSize = 10.5, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap }; var p = new StackPanel(); p.Children.Add(new Image { Source = Source(Toys.Picture(k, 92)), Width = 46, Height = 46 }); p.Children.Add(l);
            var f = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(3, 4, 3, 5), Child = p }; var b = Bare(f, () => { model.set.toy = k.ToString(); model.SaveSoon(); if (k != Plaything.none) Play(Act.play); Fill(); });     // show it at once
            b.Tag = "tile"; b.Margin = new Thickness(0, 0, 6, 6); AutomationProperties.SetName(b, L("toy.title") + ": " + name); grid.Children.Add(b);
            updates.Add(s => { bool on = Toys.Read(model.set.toy) == k; f.Background = Toy.B(on ? Toy.Accent(model) : Toy.Tile(model)); l.Foreground = on ? Ink : Dark; l.FontWeight = on ? FontWeights.Bold : FontWeights.Normal; AutomationProperties.SetItemStatus(b, on ? L("state.on") : ""); });
        }
        Row(L("toy.title"), grid); grid.Margin = new Thickness(0, 0, -6, 6); Note(L("toy.note"));
    }

    /// For the tests: a picture of the window's contents.
    public void Snap(string path)
    {
        var root = (FrameworkElement)Content; var r = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32); var v = new DrawingVisual();
        using (var g = v.RenderOpen()) { g.DrawRectangle(Page, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); g.DrawRectangle(new VisualBrush(root) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(0, 0, root.ActualWidth, root.ActualHeight)); }
        r.Render(v); var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(r)); using (var f = System.IO.File.Create(path)) e.Save(f);
    }
    public static void Snap(FrameworkElement e, string path)
    {
        e.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); e.Arrange(new Rect(e.DesiredSize)); e.UpdateLayout(); var r = new RenderTargetBitmap((int)e.ActualWidth + 2, (int)e.ActualHeight + 8, 96, 96, PixelFormats.Pbgra32); r.Render(e);
        var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(r)); using (var f = System.IO.File.Create(path)) p.Save(f);
    }
    public static int Count(FrameworkElement e, string tag) => Inside(e).Count(x => x is Button && (x.Tag as string) == tag);
    public void OpenTab(int i) => Tab(i);
    public void Dress(string look) { foreach (var b in looks) if ((string)b.Tag == look) b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
    public void OpenLanguages(bool open) { if (open) globe.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); else talk.IsOpen = false; }
    public bool LanguagesOpen => talk.IsOpen;
    /// For the tests: presses every tile, colour and switch, and moves every slider of a tab. Returns how many.
    public int ClickForm(int i)
    {
        Tab(i); int n = 0; var all = Inside(side).ToList();
        foreach (var x in all.OfType<PlaySlider>()) { double was = x.Value; x.Value = x.Maximum; x.Value = x.Minimum; x.Value = was; n++; }
        foreach (var x in all.OfType<Button>()) if ((x.Tag as string) == "tile") { x.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); n++; }
        return n;
    }
    public IEnumerable<string> ClickEverything()     // for the tests: presses every move, tab and style
    {
        void Press(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        foreach (var m in moves) { Press(m.Value); yield return "move " + m.Key; }
        for (int i = 0; i < tabs.Length; i++) { Press(tabs[i]); yield return i == 5 ? "cursor tab" : "tab " + i; } foreach (var b in looks) { Press(b); yield return "look " + b.Tag; } Press(looks[0]); Press(tabs[0]); Press(bone); yield return "bones on"; Press(bone); yield return "bones off";
        for (int i = 0; i < gallery.Children.Count; i++) { Press((Button)gallery.Children[i]); yield return "style " + model.Current.name; }
    }
}

/// Rows that wrap, each one centred.
sealed class Rows : System.Windows.Controls.Panel
{
    Size Place(double width, bool put)
    {
        double y = 0; var row = new List<UIElement>(); double x = 0;
        void Flush() { double h = 0, at = (width - x) / 2; foreach (var c in row) { if (put) c.Arrange(new Rect(new Point(at, y), c.DesiredSize)); at += c.DesiredSize.Width; h = Math.Max(h, c.DesiredSize.Height); } y += h; row.Clear(); x = 0; }
        foreach (UIElement c in Children) { if (x + c.DesiredSize.Width > width && row.Count > 0) Flush(); row.Add(c); x += c.DesiredSize.Width; }
        Flush(); return new Size(width, y);
    }
    protected override Size MeasureOverride(Size s) { foreach (UIElement c in Children) c.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity)); return Place(double.IsInfinity(s.Width) ? 480 : s.Width, false); }
    protected override Size ArrangeOverride(Size s) { Place(s.Width, true); return s; }
}
