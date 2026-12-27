using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

static class ColourPickerTests
{
    static readonly StringBuilder log = new StringBuilder();
    static bool ok;
    static void Check(string name, bool value) { log.AppendLine((value ? "PASS " : "FAIL ") + name); ok &= value; }
    static IEnumerable<DependencyObject> Inside(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in Inside(VisualTreeHelper.GetChild(root, i))) yield return child;
    }
    static T Control<T>(ColourPicker picker, string id) where T : DependencyObject => (T)Inside(picker).First(x => AutomationProperties.GetAutomationId(x) == "colour-" + id);
    static bool Open(Window owner, Model model, string initial, Action<ColourPicker> inspect)
    {
        bool applied = false;
        var picker = new ColourPicker(owner, model, Lang.L("edit.mainColour"), initial,
            new[] { "050505", "FFFFFF", "8A5A3C", "F08A2C", "F3CB57", "D8382E", "F2A0B5", "8E4FD0", "3E86D0" });
        picker.Show(colour => { applied = true; model.Edit(style => style.fur = colour); });
        owner.UpdateLayout();
        try { inspect(picker); }
        catch (Exception error) { Check(error.ToString(), false); }
        finally { picker.Close(); }
        return applied;
    }
    static void Press(ColourPicker picker, string id) => Control<Button>(picker, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
    public static bool Run(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path)));
        log.Clear(); ok = true;
        var application = Application.Current ?? new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        foreach (var value in new[] { "000000", "FFFFFF", "FF0000", "00FF00", "0000FF", "8E97A3", "050505", "F08A2C", "#a1b2c3" }) {
            Check("parses " + value, ColourMath.TryHex(value, out var colour));
            double h = 280; ColourMath.ToHsv(colour, ref h, out var s, out var v);
            Check("HSV round trip " + value, ColourMath.FromHsv(h,s,v) == colour);
            ColourMath.ToHsl(colour, ref h, out s, out v);
            Check("HSL round trip " + value, ColourMath.FromHsl(h,s,v) == colour);
        }
        foreach (var invalid in new[] { "", "#", "FFF", "#11223344", "GG0000", "12345Z", "-12345" }) Check("rejects HEX " + invalid, !ColourMath.TryHex(invalid, out _));
        Check("hue wraps to red", ColourMath.Hex(ColourMath.FromHsv(360,1,1)) == "FF0000");
        Environment.SetEnvironmentVariable("CATCURSOR_DIR", Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)), "isolated-" + Guid.NewGuid().ToString("N")));
        var model = new Model(); model.set.sounds = false; model.Select("smoke");
        string original = model.Current.Key; int count = model.custom.Count;
        var owner = new Window { Width = 1010, Height = 780, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = new Button { Content = "Underlying Studio" } }; owner.Show();
        var originalContent = (UIElement)owner.Content;
        foreach (string language in new[] { "en", "zh-Hans", "ja", "fr", "es" }) {
            Lang.Use(language);
            foreach (string look in new[] { "yarn", "parts" }) {
                model.Dress(look);
                var result = Open(owner, model, "8E97A3", picker => {
                    Check(language + "/" + look + " opens with current colour", picker.SelectedHex == "8E97A3" && Control<TextBox>(picker,"hex").Text == "#8E97A3");
                    Check(language + "/" + look + " localized buttons", !Control<Button>(picker,"apply").Content.ToString().StartsWith("colour."));
                    Press(picker,"cancel");
                });
                Check(language + "/" + look + " cancel discards", result != true && model.Current.Key == original && model.custom.Count == count);
            }
        }
        Lang.Use("en");
        Open(owner, model, "8E97A3", picker => {
            Control<TextBox>(picker,"hex").Text = "#123abc";
            Check("HEX synchronizes all RGB inputs", picker.SelectedHex == "123ABC" && Control<TextBox>(picker,"red").Text == "18" && Control<TextBox>(picker,"green").Text == "58" && Control<TextBox>(picker,"blue").Text == "188");
            Control<TextBox>(picker,"green").Text = "255";
            Check("RGB synchronizes HEX", Control<TextBox>(picker,"hex").Text == "#12FFBC");
            Control<TextBox>(picker,"red").Text = "999";
            Check("out of range disables Apply", !Control<Button>(picker,"apply").IsEnabled);
            Control<TextBox>(picker,"red").Text = "";
            Check("blank channel remains a draft", Control<TextBox>(picker,"red").Text == "" && !Control<Button>(picker,"apply").IsEnabled);
            Control<TextBox>(picker,"red").Text = "0";
            Check("zero channel is valid", picker.SelectedHex == "00FFBC" && Control<Button>(picker,"apply").IsEnabled);
            Control<TextBox>(picker,"hex").Text = "#GG0000";
            Check("invalid HEX retained without applying", Control<TextBox>(picker,"hex").Text == "#GG0000" && picker.SelectedHex == "00FFBC" && !Control<Button>(picker,"apply").IsEnabled);
            Control<TextBox>(picker,"hex").Text = "#000000";
            Check("black is valid", Control<Button>(picker,"apply").IsEnabled && picker.SelectedHex == "000000");
            Control<Slider>(picker,"hue").Value = 215;
            Check("black retains chosen hue", picker.SelectedHex == "000000" && Control<Slider>(picker,"hue").Value == 215);
            Control<TextBox>(picker,"hex").Text = "#808080";
            Check("grey retains chosen hue", Control<Slider>(picker,"hue").Value == 215);
            var plane = Control<ColourPlane>(picker,"plane");
            var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(picker), Environment.TickCount, Key.Right) { RoutedEvent = Keyboard.KeyDownEvent };
            plane.RaiseEvent(key);
            Check("plane supports keyboard saturation", plane.Saturation > 0 && picker.SelectedHex != "808080");
            Press(picker,"basic-FFFFFF");
            Check("preset synchronizes fields", picker.SelectedHex == "FFFFFF" && Control<TextBox>(picker,"blue").Text == "255");
            Check("editing never mutates model", model.Current.Key == original && model.custom.Count == count);
            picker.Close();
        });
        Check("window close discards edits", model.Current.Key == original && model.custom.Count == count);
        string selected = null;
        bool? applied = Open(owner, model, "8E97A3", picker => { Control<TextBox>(picker,"hex").Text = "#12AB34"; selected = picker.SelectedHex; Press(picker,"apply"); });

        Check("Apply commits one custom style", applied == true && model.Current.fur == "12AB34" && model.custom.Count == count + 1);
        model.Save();
        var restarted = new Model(); Check("applied colour survives restart", restarted.Current.fur == "12AB34");
        Open(owner, restarted, restarted.Current.fur, picker => { Check("reopen initializes new colour", Control<TextBox>(picker,"hex").Text == "#12AB34"); Press(picker,"cancel"); });
        Check("built-in colour remains unchanged", Style.Builtins.First(s => s.id == "smoke").fur == "8E97A3");
        Check("cancel restores original content", ReferenceEquals(owner.Content, originalContent) && originalContent.IsEnabled);
        Open(owner, model, "8E97A3", picker => {
            Check("no additional native window", Application.Current.Windows.Count == 1 && Window.GetWindow(picker) == owner);
            Check("underlying Studio blocked", !originalContent.IsEnabled);
            var basicGrid=Control<UniformGrid>(picker,"basic"); var recents=Control<UniformGrid>(picker,"recent"); var customGrid=Control<UniformGrid>(picker,"custom");
            Check("48 basic colours retained", Control<UniformGrid>(picker,"basic").Children.Count == 48);
            Check("16 custom slots in two rows", Control<UniformGrid>(picker,"custom").Columns == 8 && Control<UniformGrid>(picker,"custom").Children.Count == 16);
            Check("recent colours stay on one row of eight", recents.Columns == 8 && recents.ActualWidth >= 230);
            Check("recent and custom rows are below the basic matrix", recents.TranslatePoint(new Point(),picker).Y>=basicGrid.TranslatePoint(new Point(0,basicGrid.ActualHeight),picker).Y && customGrid.TranslatePoint(new Point(),picker).Y>=recents.TranslatePoint(new Point(0,recents.ActualHeight),picker).Y);
            var slot0=Control<Button>(picker,"slot-0"); var slot7=Control<Button>(picker,"slot-7"); var slot8=Control<Button>(picker,"slot-8");
            Check("custom slots actually render eight across and wrap", Math.Abs(slot0.TranslatePoint(new Point(),picker).Y-slot7.TranslatePoint(new Point(),picker).Y)<1 && slot8.TranslatePoint(new Point(),picker).Y>slot7.TranslatePoint(new Point(),picker).Y);
            var empty=(Border)Control<Button>(picker,"slot-15").Content; var plus=(Grid)empty.Child; var centre=plus.TranslatePoint(new Point(plus.ActualWidth/2,plus.ActualHeight/2),empty);
            Check("empty-slot plus is geometrically centred", Math.Abs(centre.X-empty.ActualWidth/2)<=.6 && Math.Abs(centre.Y-empty.ActualHeight/2)<=.6);
            var blue=Control<TextBox>(picker,"blue"); var apply=Control<Button>(picker,"apply");
            double gap=apply.TranslatePoint(new Point(),picker).Y-blue.TranslatePoint(new Point(0,blue.ActualHeight),picker).Y;
            Check("footer follows numeric fields with a compact gap", gap>=8 && gap<=16);
            Check("Windows HSL scales retained", Control<TextBox>(picker,"h").Text == "143" && Control<TextBox>(picker,"s").Text == "25" && Control<TextBox>(picker,"l").Text == "144");
            Control<TextBox>(picker,"h").Text = "240";
            Check("out of range hue rejected", !Control<Button>(picker,"apply").IsEnabled);
            Control<TextBox>(picker,"h").Text = "0";
            Control<TextBox>(picker,"s").Text = "240";
            Control<TextBox>(picker,"l").Text = "120";
            Check("HSL synchronizes RGB and HEX", picker.SelectedHex == "FF0000" && Control<TextBox>(picker,"red").Text == "255");
            Control<TextBox>(picker,"l").Text = "0";
            Check("HSL black supported", picker.SelectedHex == "000000");
            Control<TextBox>(picker,"l").Text = "240";
            Check("HSL white supported", picker.SelectedHex == "FFFFFF");
            Control<TextBox>(picker,"hex").Text = "#AABBCC";
            Press(picker,"slot-15"); Press(picker,"add");
            Check("custom draft does not save early", ColourPalette.Load().custom[15] == null);
            Press(picker,"cancel");
        });
        Check("cancel discards custom draft", ColourPalette.Load().custom[15] == null);
        Open(owner, model, "8E97A3", picker => {
            Control<TextBox>(picker,"hex").Text = "#AABBCC"; Press(picker,"slot-15"); Press(picker,"add"); Press(picker,"apply");
        });
        Check("Apply persists selected custom slot", ColourPalette.Load().custom[15] == "AABBCC");
        Open(owner, model, "8E97A3", picker => {
            Press(picker,"slot-15"); Check("reopening restores custom colour", picker.SelectedHex == "AABBCC"); Press(picker,"cancel");
        });
        for (int i=0;i<10;i++) Open(owner,model,"8E97A3",picker => { Control<TextBox>(picker,"hex").Text = "#1122"+i.ToString("X2"); Press(picker,"apply"); });
        Check("recent colours capped at eight, newest first", ColourPalette.Load().recent.Length==8 && ColourPalette.Load().recent[0]=="112209" && ColourPalette.Load().recent[7]=="112202");
        Open(owner,model,"8E97A3",picker => { Control<TextBox>(picker,"hex").Text="#112205"; Press(picker,"apply"); });
        Check("recent colours deduplicated", ColourPalette.Load().recent.Length==8 && ColourPalette.Load().recent[0]=="112205" && ColourPalette.Load().recent.Distinct().Count()==8);
        string saved=File.ReadAllText(ColourPalette.FilePath);
        Open(owner,model,"8E97A3",picker => { Control<TextBox>(picker,"hex").Text="#ABCDEF"; Press(picker,"add"); picker.Close(); });
        Check("close leaves palette byte-for-byte unchanged", File.ReadAllText(ColourPalette.FilePath)==saved);
        Open(owner,model,"8E97A3",picker => {
            string before=model.Current.fur;
            Control<TextBox>(picker,"hex").Text="#C0FFEE"; Press(picker,"add");
            using(var locked=File.Open(ColourPalette.FilePath,FileMode.Open,FileAccess.ReadWrite,FileShare.None)) Press(picker,"apply");
            Check("save failure retains draft and model", Window.GetWindow(picker)==owner && picker.SelectedHex=="C0FFEE" && model.Current.fur==before);
            Press(picker,"apply");
        });
        Check("retry after write failure succeeds", ColourPalette.Load().recent[0]=="C0FFEE");
        File.WriteAllText(ColourPalette.FilePath,"broken json");
        Open(owner,model,"8E97A3",picker => { Check("corrupt palette disables Apply", !Control<Button>(picker,"apply").IsEnabled); Press(picker,"cancel"); });
        Check("corrupt palette is not overwritten", File.ReadAllText(ColourPalette.FilePath)=="broken json");
        Open(owner,model,"8E97A3",picker => {
            File.WriteAllText(ColourPalette.FilePath,saved); Press(picker,"retry");
            Check("retry reloads repaired palette", Control<Button>(picker,"apply").IsEnabled && Control<Button>(picker,"slot-15").IsEnabled);
            Press(picker,"cancel");
        });
        owner.Width=910; owner.Height=700;
        Open(owner,model,"8E97A3",picker => {
            owner.UpdateLayout();
            var button=Control<Button>(picker,"apply"); var point=button.TranslatePoint(new Point(0,0),owner);
            Check("minimum Studio size keeps confirmation visible", point.X>=0 && point.Y>=0 && point.X+button.ActualWidth<=owner.ActualWidth && point.Y+button.ActualHeight<=owner.ActualHeight);
            var key=new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(owner),Environment.TickCount,Key.Escape) { RoutedEvent=Keyboard.PreviewKeyDownEvent };
            owner.RaiseEvent(key);
            Check("Escape restores underlying content", ReferenceEquals(owner.Content,originalContent));
        });
        Keyboard.Focus((Button)originalContent);
        Open(owner,model,"8E97A3",picker => { Press(picker,"close"); });
        Check("closing returns keyboard focus to trigger", ReferenceEquals(Keyboard.FocusedElement,originalContent));
        bool enter=Open(owner,model,"8E97A3",picker => {
            var input=Control<TextBox>(picker,"hex"); input.Text="#11CC22"; Keyboard.Focus(input);
            owner.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice,PresentationSource.FromVisual(owner),Environment.TickCount,Key.Enter) { RoutedEvent=Keyboard.PreviewKeyDownEvent });
        });
        Check("Enter in a field confirms once", enter && model.Current.fur=="11CC22");
        Check("all drafts leave built-in unchanged", Style.Builtins.First(s=>s.id=="smoke").fur=="8E97A3");
        owner.Close(); File.WriteAllText(path, log.ToString()); return ok;
    }
}
