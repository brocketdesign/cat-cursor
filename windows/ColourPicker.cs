using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

// Hosted inside Studio: no Window/Popup and no extra HWND. All edits are drafts.
sealed class ColourPicker : Border
{
    readonly Window owner;
    readonly Model model;
    readonly TextBox hex = new TextBox();
    readonly TextBox[] rgb = { new TextBox(), new TextBox(), new TextBox() };
    readonly TextBox[] hsl = { new TextBox(), new TextBox(), new TextBox() };
    readonly Slider hue = new Slider { Minimum = 0, Maximum = 360, SmallChange = 1, LargeChange = 15, Height = 22 };
    readonly ColourPlane plane = new ColourPlane { Height = 140, Focusable = true };
    readonly Border preview = new Border();
    readonly TextBlock error = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 11, Margin = new Thickness(0, 8, 0, 0), Visibility = Visibility.Collapsed };
    readonly Button apply, retry, add;
    readonly Button[] custom = new Button[16];
    readonly UniformGrid recents = new UniformGrid { Columns = 8, Width = 240, HorizontalAlignment = HorizontalAlignment.Left };
    readonly TextBlock noRecent = new TextBlock { FontSize = 11, Margin = new Thickness(0, 8, 0, 0) };
    readonly Brush edge, ink, accent;
    UIElement original;
    bool originalEnabled, syncing, loaded, closed;
    Grid host;
    IInputElement previousFocus;
    Action<string> confirmed;
    ColourPalette palette;
    int selectedSlot;
    double h, s, v;
    public string SelectedHex { get; private set; }
    static string L(string key) => Lang.L("colour." + key);
    // The original Windows dialog's 48 basic colours, in the same order.
    internal static readonly string[] Basic = {
        "FF8080","FFFF80","80FF80","00FF80","80FFFF","0080FF","FF80C0","FF80FF",
        "FF0000","FFFF00","80FF00","00FF40","00FFFF","0080C0","8080C0","FF00FF",
        "804040","FF8040","00FF00","008080","004080","8080FF","800040","FF0080",
        "800000","FF8000","008000","008040","0000FF","0000A0","800080","8000FF",
        "400000","804000","004000","004040","000080","000040","400040","400080",
        "000000","808000","808040","808080","408080","C0C0C0","400040","FFFFFF"
    };

    public ColourPicker(Window owner, Model model, string label, string initial, string[] swatches)
    {
        this.owner = owner; this.model = model;
        ink = SystemParameters.HighContrast ? SystemColors.WindowTextBrush : Toy.B("252525");
        edge = SystemParameters.HighContrast ? ink : Toy.B("D8D2CC");
        accent = SystemParameters.HighContrast ? SystemColors.HighlightBrush : Toy.B(Toy.Accent(model));
        Background = SystemParameters.HighContrast ? SystemColors.WindowBrush : Toy.B(Toy.Card(model));
        BorderBrush = edge; BorderThickness = new Thickness(1); CornerRadius = new CornerRadius(14); Padding = new Thickness(20);
        Margin = new Thickness(24); Width = MaxWidth = 780; HorizontalAlignment = HorizontalAlignment.Center; VerticalAlignment = VerticalAlignment.Center;
        TextElement.SetForeground(this, ink); TextElement.SetFontFamily(this, new FontFamily(Lang.Font)); TextElement.SetFontSize(this, 12);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle); Focusable = true; UseLayoutRounding = true;
        Identify(this, "dialog", label); ConfigureStyles();
        var content = new StackPanel();
        Child = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 14) };
        var close = new Button { Content = "×", Width = 28, Height = 28, Padding = new Thickness(0), FontSize = 20 };
        Identify(close, "close", L("cancel")); close.Click += (o,e) => Close(); DockPanel.SetDock(close, Dock.Right); title.Children.Add(close);
        title.Children.Add(new TextBlock { Text = label, FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center }); content.Children.Add(title);
        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(260) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) }); body.ColumnDefinitions.Add(new ColumnDefinition());
        var left = new StackPanel(); body.Children.Add(left);
        left.Children.Add(Label(L("presets")));
        var basic = new UniformGrid { Columns = 8, Width = 240, HorizontalAlignment = HorizontalAlignment.Left }; Identify(basic,"basic", L("presets"));
        foreach (var colour in Basic) basic.Children.Add(ColourButton(colour, "basic-" + colour)); left.Children.Add(basic);
        left.Children.Add(Label(L("recent"), 8)); Identify(recents,"recent",L("recent")); left.Children.Add(recents);
        noRecent.Text = L("noRecent"); left.Children.Add(noRecent);
        left.Children.Add(Label(L("custom"),8));
        var slots = new UniformGrid { Columns = 8, Width = 240, HorizontalAlignment = HorizontalAlignment.Left }; Identify(slots,"custom",L("custom")); left.Children.Add(slots);
        for (int i = 0; i < custom.Length; i++) {
            int slot = i; var button = new Button { Width = 26, Height = 26, Padding = new Thickness(2), Margin = new Thickness(2,1,2,1) };
            Identify(button,"slot-" + i,L("custom") + " " + (i+1));
            button.Click += (o,e) => { selectedSlot = slot; if (palette?.custom[slot] is string value) SelectHex(value); DrawSlots(); };
            slots.Children.Add(button); custom[i] = button;
        }
        add = new Button { Content = L("add"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
        Identify(add,"add",L("add")); add.Click += (o,e) => { if (!Valid()) return; palette.custom[selectedSlot] = SelectedHex; selectedSlot = (selectedSlot+1)%16; DrawSlots(); }; left.Children.Add(add);
        var right = new StackPanel(); Grid.SetColumn(right,2); body.Children.Add(right);
        Identify(plane,"plane",L("plane")); AutomationProperties.SetHelpText(plane,L("planeKeys"));
        plane.Changed += () => { s = plane.Saturation; v = plane.Value; Refresh(ColourMath.FromHsv(h,s,v),null); };
        right.Children.Add(plane); Identify(hue,"hue",L("hue")); hue.Margin = new Thickness(0,8,0,0);
        hue.Template = HueTemplate(); hue.ValueChanged += (o,e) => { if (!syncing) { h = hue.Value; Refresh(ColourMath.FromHsv(h,s,v),null); } }; right.Children.Add(hue);
        var previews = new Grid { Margin = new Thickness(0,12,0,0) };
        previews.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) }); previews.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(66) }); previews.ColumnDefinitions.Add(new ColumnDefinition());
        var old = new Border { Background = Toy.B(initial), Height = 34, CornerRadius = new CornerRadius(5), BorderBrush = edge, BorderThickness = new Thickness(.5) };
        preview.Height = 34; preview.CornerRadius = new CornerRadius(5); preview.BorderBrush = edge; preview.BorderThickness = new Thickness(.5);
        previews.Children.Add(Field(L("current"),old,0)); previews.Children.Add(Field(L("new"),preview,1));
        Identify(hex,"hex",L("hex")); hex.MaxLength = 7; previews.Children.Add(Field("HEX",hex,2)); right.Children.Add(previews);
        var numbers = new Grid { Margin = new Thickness(0,12,0,0) };
        for (int i=0;i<3;i++) numbers.ColumnDefinitions.Add(new ColumnDefinition());
        numbers.RowDefinitions.Add(new RowDefinition()); numbers.RowDefinitions.Add(new RowDefinition());
        string[] names = { "h","s","l","red","green","blue" };
        for (int i=0;i<6;i++) {
            var input = i < 3 ? hsl[i] : rgb[i-3]; input.MaxLength = 3;
            Identify(input,names[i],L(names[i])); input.ToolTip = i < 3 ? (i == 0 ? "0–239" : "0–240") : "0–255";
            var field = Field(L(names[i]),input,i%3); Grid.SetRow(field,i/3); if (i>=3) ((FrameworkElement)field).Margin = new Thickness(i%3>0?8:0,10,0,0); numbers.Children.Add(field);
            input.TextChanged += (o,e) => { if (!syncing) EditNumber(input); };
        }
        right.Children.Add(numbers); content.Children.Add(body);
        error.Foreground = SystemParameters.HighContrast ? ink : Toy.B("9C2537"); AutomationProperties.SetLiveSetting(error,AutomationLiveSetting.Polite); right.Children.Add(error);
        var actions = new DockPanel { LastChildFill = false, Margin = new Thickness(0,12,0,0) };
        retry = new Button { Content = L("retry"), Visibility = Visibility.Collapsed }; Identify(retry,"retry",L("retry")); retry.Click += (o,e) => { LoadPalette(); Valid(); }; actions.Children.Add(retry);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal }; DockPanel.SetDock(buttons,Dock.Right); actions.Children.Add(buttons);
        var cancel = new Button { Content = L("cancel"), MinWidth = 82 }; Identify(cancel,"cancel",L("cancel")); cancel.Click += (o,e) => Close(); buttons.Children.Add(cancel);
        apply = new Button { Content = L("apply"), MinWidth = 86, Margin = new Thickness(8,0,0,0), Background = accent,
            Foreground = SystemParameters.HighContrast ? SystemColors.HighlightTextBrush : Toy.B(Toy.Ink(model)) };
        Identify(apply,"apply",L("apply")); apply.Click += (o,e) => Confirm(); buttons.Children.Add(apply); right.Children.Add(actions);
        hex.TextChanged += (o,e) => { if (!syncing) { if (ColourMath.TryHex(hex.Text,out var colour)) { ColourMath.ToHsv(colour,ref h,out s,out v); Refresh(colour,hex); } else Valid(); } };
        LoadPalette(); SelectHex(initial);
    }
    public void Show(Action<string> applyColour)
    {
        if (owner.Content is Grid existing && existing.Tag is ColourPicker) throw new InvalidOperationException("A colour editor is already open");
        confirmed = applyColour; previousFocus = Keyboard.FocusedElement;
        original = (UIElement)owner.Content; originalEnabled = original.IsEnabled; owner.Content = null;
        host = new Grid { Tag = this }; host.Children.Add(original); original.IsEnabled = false;
        var scrim = new Grid { Background = new SolidColorBrush(Color.FromArgb(100,0,0,0)) }; host.Children.Add(scrim); scrim.Children.Add(this); owner.Content = host;
        owner.PreviewKeyDown += Key; owner.Closed += OwnerClosed;
        MaxHeight = Math.Max(180, owner.ActualHeight - SystemParameters.CaptionHeight - 48); MaxWidth=Math.Max(200,owner.ActualWidth-48); owner.SizeChanged += Resize;
        Loaded += (o,e) => { hex.Focus(); hex.SelectAll(); };
    }
    void Resize(object sender, SizeChangedEventArgs e) { MaxHeight = Math.Max(180,owner.ActualHeight - SystemParameters.CaptionHeight - 48); MaxWidth=Math.Max(200,owner.ActualWidth-48); }
    void OwnerClosed(object sender,EventArgs e) { Detach(); }
    void Key(object sender,KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Escape) { Close(); e.Handled=true; }
        else if (e.Key == System.Windows.Input.Key.Enter && Keyboard.FocusedElement is TextBox && !e.IsRepeat) { Confirm(); e.Handled=true; }
    }
    void Detach() { owner.PreviewKeyDown -= Key; owner.Closed -= OwnerClosed; owner.SizeChanged -= Resize; }
    public void Close()
    {
        if (closed) return; closed=true; Detach(); if (host == null) return;
        owner.Content = null; host.Children.Remove(original); original.IsEnabled = originalEnabled; owner.Content = original; owner.UpdateLayout();
        if (previousFocus is UIElement element && element.IsVisible && element.IsEnabled) element.Focus();
    }
    void Confirm()
    {
        if (!Valid()) return;
        try { palette.Save(SelectedHex); }
        catch (Exception problem) when (problem is System.IO.IOException || problem is UnauthorizedAccessException) { error.Text=L("saveError"); error.Visibility=Visibility.Visible; return; }
        confirmed?.Invoke(SelectedHex); Close();
    }
    void LoadPalette()
    {
        try { palette=ColourPalette.Load(); loaded=true; error.Text=""; }
        catch (Exception problem) when (problem is System.IO.IOException || problem is UnauthorizedAccessException || problem is ArgumentException || problem is InvalidOperationException) { palette=new ColourPalette(); loaded=false; error.Text=L("loadError"); }
        retry.Visibility=loaded?Visibility.Collapsed:Visibility.Visible; DrawSlots(); recents.Children.Clear();
        foreach (var value in palette.recent) recents.Children.Add(ColourButton(value,"recent-"+value));
        noRecent.Visibility=loaded && palette.recent.Length==0?Visibility.Visible:Visibility.Collapsed;
    }
    void DrawSlots()
    {
        for(int i=0;i<16;i++) {
            custom[i].IsEnabled=loaded; custom[i].Background=i==selectedSlot?accent:Background;
            custom[i].Content = new Border { Width=22,Height=22,CornerRadius=new CornerRadius(4),Background=palette.custom[i]==null?Toy.B(Toy.Tile(model)):Toy.B(palette.custom[i]),BorderBrush=edge,BorderThickness=new Thickness(.6),
                Child=palette.custom[i]==null?PlusMark():null };
            custom[i].ToolTip=palette.custom[i]==null?L("emptySlot"):"#"+palette.custom[i];
        }
    }
    UIElement PlusMark()
    {
        var mark=new Grid { Width=10,Height=10,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,SnapsToDevicePixels=true };
        mark.Children.Add(new Border { Width=8,Height=1,Background=ink,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center });
        mark.Children.Add(new Border { Width=1,Height=8,Background=ink,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center });
        return mark;
    }
    Button ColourButton(string value,string id)
    {
        var button=new Button { Width=26,Height=26,Padding=new Thickness(2),Margin=new Thickness(2,1,2,1),ToolTip="#"+value,Background=Background };
        Identify(button,id,L("choose")+" #"+value);
        button.Content=new Border { Width=22,Height=22,CornerRadius=new CornerRadius(4),Background=Toy.B(value),BorderBrush=edge,BorderThickness=new Thickness(.5) };
        button.Click+=(o,e)=>SelectHex(value); return button;
    }
    TextBlock Label(string text,int top=0) => new TextBlock { Text=text,FontSize=11,Margin=new Thickness(0,top,0,6) };
    static void Identify(DependencyObject control,string id,string name) { AutomationProperties.SetAutomationId(control,"colour-"+id); AutomationProperties.SetName(control,name); }
    UIElement Field(string label,FrameworkElement control,int column)
    {
        var panel=new StackPanel { Margin=new Thickness(column>0?8:0,0,0,0) };
        panel.Children.Add(new Label { Content=label,Target=control,Padding=new Thickness(0,0,0,5),FontSize=11 }); panel.Children.Add(control); Grid.SetColumn(panel,column); return panel;
    }
    void SelectHex(string text) { ColourMath.TryHex(text,out var colour); ColourMath.ToHsv(colour,ref h,out s,out v); Refresh(colour,null); }
    static bool Number(TextBox input,int maximum,out int value) => int.TryParse(input.Text,NumberStyles.None,CultureInfo.InvariantCulture,out value) && value>=0 && value<=maximum;
    void EditNumber(TextBox source)
    {
        Color colour;
        if (hsl.Contains(source)) {
            if (!Number(hsl[0],239,out var hh)||!Number(hsl[1],240,out var ss)||!Number(hsl[2],240,out var ll)) { Valid(); return; }
            h=hh*1.5; colour=ColourMath.FromHsl(h,ss/240.0,ll/240.0);
        } else {
            if (!Number(rgb[0],255,out var r)||!Number(rgb[1],255,out var g)||!Number(rgb[2],255,out var b)) { Valid(); return; }
            colour=Color.FromRgb((byte)r,(byte)g,(byte)b);
        }
        ColourMath.ToHsv(colour,ref h,out s,out v); Refresh(colour,source);
    }
    void Refresh(Color colour,TextBox source)
    {
        syncing=true; SelectedHex=ColourMath.Hex(colour); if(source!=hex) hex.Text="#"+SelectedHex;
        var channels=new[]{colour.R,colour.G,colour.B}; for(int i=0;i<3;i++) if(source!=rgb[i]) rgb[i].Text=channels[i].ToString(CultureInfo.InvariantCulture);
        double hl=h; ColourMath.ToHsl(colour,ref hl,out var sat,out var light);
        var values=new[]{(int)Math.Round(hl/1.5)%240,(int)Math.Round(sat*240),(int)Math.Round(light*240)};
        for(int i=0;i<3;i++) if(!hsl.Contains(source)) hsl[i].Text=values[i].ToString(CultureInfo.InvariantCulture);
        hue.Value=h; plane.Hue=h; plane.Saturation=s; plane.Value=v; plane.InvalidateVisual();
        AutomationProperties.SetItemStatus(plane,$"S: {s*100:0}%, V: {v*100:0}%"); preview.Background=Toy.B(SelectedHex); syncing=false; Valid();
    }
    bool Valid()
    {
        bool goodHex=ColourMath.TryHex(hex.Text,out _),goodRgb=rgb.All(x=>Number(x,255,out _));
        bool goodHsl=Number(hsl[0],239,out _)&&Number(hsl[1],240,out _)&&Number(hsl[2],240,out _);
        apply.IsEnabled=loaded&&goodHex&&goodRgb&&goodHsl; add.IsEnabled=apply.IsEnabled;
        error.Text=!loaded?L("loadError"):!goodHex?L("hexError"):!goodRgb?L("rgbError"):!goodHsl?L("hslError"):"";
        error.Visibility=error.Text.Length==0?Visibility.Collapsed:Visibility.Visible;
        foreach(var input in new[]{hex}.Concat(rgb).Concat(hsl)) {
            bool valid=input==hex?goodHex:rgb.Contains(input)?Number(input,255,out _):Number(input,input==hsl[0]?239:240,out _);
            if(valid) input.ClearValue(Control.BorderBrushProperty); else input.BorderBrush=error.Foreground;
        }
        return apply.IsEnabled;
    }
    void ConfigureStyles()
    {
        var field=new System.Windows.Style(typeof(TextBox));
        field.Setters.Add(new Setter(Control.BackgroundProperty,SystemParameters.HighContrast?SystemColors.WindowBrush:Toy.B(Toy.Tile(model))));
        field.Setters.Add(new Setter(Control.ForegroundProperty,ink)); field.Setters.Add(new Setter(Control.BorderBrushProperty,edge)); field.Setters.Add(new Setter(Control.BorderThicknessProperty,new Thickness(1)));
        field.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(8,6,8,6))); field.Setters.Add(new Setter(Control.MinHeightProperty,32.0));
        field.Setters.Add(new Setter(Control.TemplateProperty,XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TextBox'><Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' CornerRadius='6'><ScrollViewer x:Name='PART_ContentHost'/></Border></ControlTemplate>")));
        var focus=new Trigger { Property=IsKeyboardFocusWithinProperty,Value=true }; focus.Setters.Add(new Setter(Control.BorderBrushProperty,ink)); field.Triggers.Add(focus); Resources.Add(typeof(TextBox),field);
        var buttons=new System.Windows.Style(typeof(Button));
        buttons.Setters.Add(new Setter(Control.BackgroundProperty,SystemParameters.HighContrast?SystemColors.ControlBrush:Toy.B(Toy.Tile(model)))); buttons.Setters.Add(new Setter(Control.ForegroundProperty,ink)); buttons.Setters.Add(new Setter(Control.PaddingProperty,new Thickness(14,8,14,8)));
        buttons.Setters.Add(new Setter(Control.TemplateProperty,XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'><Border x:Name='surface' Background='{TemplateBinding Background}' CornerRadius='6' Padding='{TemplateBinding Padding}'><ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/></Border><ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='surface' Property='Opacity' Value='.82'/></Trigger><Trigger Property='IsPressed' Value='True'><Setter TargetName='surface' Property='Opacity' Value='.65'/></Trigger><Trigger Property='IsEnabled' Value='False'><Setter TargetName='surface' Property='Opacity' Value='.45'/></Trigger></ControlTemplate.Triggers></ControlTemplate>"))); Resources.Add(typeof(Button),buttons);
    }
    static ControlTemplate HueTemplate() => (ControlTemplate)XamlReader.Parse(@"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Slider'><Grid Background='Transparent'><Border Height='10' CornerRadius='5' VerticalAlignment='Center' Margin='6,0'><Border.Background><LinearGradientBrush><GradientStop Color='Red' Offset='0'/><GradientStop Color='Yellow' Offset='.166667'/><GradientStop Color='Lime' Offset='.333333'/><GradientStop Color='Cyan' Offset='.5'/><GradientStop Color='Blue' Offset='.666667'/><GradientStop Color='Magenta' Offset='.833333'/><GradientStop Color='Red' Offset='1'/></LinearGradientBrush></Border.Background></Border><Track x:Name='PART_Track'><Track.DecreaseRepeatButton><RepeatButton Command='Slider.DecreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton><Track.IncreaseRepeatButton><RepeatButton Command='Slider.IncreaseLarge' Focusable='False'><RepeatButton.Template><ControlTemplate><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton><Track.Thumb><Thumb Width='14' Height='20'><Thumb.Template><ControlTemplate><Border CornerRadius='7' BorderBrush='#353535' BorderThickness='1' Background='White' Margin='1'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track></Grid></ControlTemplate>");
}
