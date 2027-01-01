using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Web.Script.Serialization;
using Microsoft.Win32;

static class Store
{
    /// Tests set CATCURSOR_DIR and get their own settings, so they never touch the real ones.
    public static readonly string Folder = Environment.GetEnvironmentVariable("CATCURSOR_DIR") ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Cat Cursor");
    static Store() { Directory.CreateDirectory(Folder); }
    public static void Write(string name, object o)
    {
        string p = Path.Combine(Folder, name), t = p + ".new";
        File.WriteAllText(t, new JavaScriptSerializer().Serialize(o));
        if (File.Exists(p)) File.Replace(t, p, null); else File.Move(t, p);
    }
}

sealed class Settings
{
    public string selected = "midnight", language = "", look = "yarn", toy = "yarn";       // no language follows the computer
    public bool enabled = true, hidePointer = true, showDot = true, hideTyping = true, naps = true, sounds = true;
    public double size = 72, opacity = 1, soundVolume = 0.5;
    /// Own recordings, by style. The cat's thread reads this, so it is replaced and never changed in place.
    public volatile Dictionary<string, Voice> voices = new Dictionary<string, Voice>();
}

/// A recording a character uses when it talks. `file` is our own copy, `name` what the original was called.
sealed class Voice { public string file, name; public bool on = true; }

sealed class Model
{
    public Settings set = new Settings();
    /// The chosen design, for drawings that don't know the model.
    public static volatile bool Red = true;
    public static string Accent => Red ? "C23A54" : "E5B437";
    public void Dress(string look) { set.look = look; Red = look != "parts"; SaveSoon(); }
    public readonly List<Style> custom = new List<Style>();
    volatile Style now = Style.Builtins[0];
    public Style Current => now;                    // the cat's thread reads this, so a style is replaced, never changed in place
    public event Action Changed;                    // the style, or the list of styles
    public event Action Toggled, Spoke;             // Spoke: another language was chosen
    Timer saving;

    public Model()
    {
        var js = new JavaScriptSerializer(); string s = Path.Combine(Store.Folder, "settings.json"), l = Path.Combine(Store.Folder, "styles.json");
        try { if (File.Exists(s)) set = js.Deserialize<Settings>(File.ReadAllText(s)) ?? set; } catch (Exception e) when (e is ArgumentException || e is InvalidOperationException || e is IOException) { }
        set.size = Math.Max(36, Math.Min(150, set.size)); set.opacity = Math.Max(0.3, Math.Min(1, set.opacity)); set.soundVolume = Math.Max(0.05, Math.Min(1, set.soundVolume));
        set.voices = (set.voices ?? new Dictionary<string, Voice>()).Where(x => x.Value?.file != null && x.Value.file == Path.GetFileName(x.Value.file)).ToDictionary(x => x.Key, x => x.Value);      // only ever files in our own folder
        Lang.Use(set.language); Red = set.look != "parts";
        try { if (File.Exists(l)) custom.AddRange(js.Deserialize<List<Dictionary<string, object>>>(File.ReadAllText(l)).Select(Style.FromJson)); }
        catch (Exception e) when (!(e is OutOfMemoryException)) { custom.Clear(); try { File.Copy(l, Path.Combine(Store.Folder, "styles-unreadable-" + DateTime.Now.ToString("yyyyMMddHHmmss") + ".json")); } catch (IOException) { } }
        now = Find();
    }
    Style Find() => custom.Concat(Style.Builtins).FirstOrDefault(x => x.id == set.selected) ?? Style.Builtins[0];
    public IEnumerable<Style> All => Style.Builtins.Concat(custom);
    void Touch() { now = Find(); SaveSoon(); Changed?.Invoke(); }
    public void Select(string id) { set.selected = id; Touch(); }

    /// Changing a built-in style makes a copy first, so the originals always stay.
    public void Edit(Action<Style> change)
    {
        var old = now; var s = old.Copy(); change(s);
        if (s.Key == old.Key) return;
        if (s.IsBuiltin) { s.id = NewId(); Lend(old.id, s.id); if (s.name == old.name) s.name = Lang.L("edit.copyName", "name", old.Title); custom.Add(s); set.selected = s.id; }
        else { int i = custom.FindIndex(x => x.id == s.id); if (i < 0) return; custom[i] = s; }
        Touch();
    }
    static string NewId() => Guid.NewGuid().ToString().ToUpperInvariant();
    public void Add(Style s) { custom.Add(s); Select(s.id); }
    public void Duplicate() { var s = now.Copy(); s.id = NewId(); Lend(now.id, s.id); s.name = CopyName(now.Title); Add(s); }
    /// "My Fox", and not "My My Fox" for a copy of a copy.
    public static string CopyName(string n)
    {
        var around = Lang.L("edit.copyName").Split(new[] { "{name}" }, StringSplitOptions.None); string a = around[0], b = around[around.Length - 1];
        return (a + b) != "" && n.StartsWith(a, StringComparison.Ordinal) && n.EndsWith(b, StringComparison.Ordinal) && n.Length > a.Length + b.Length ? n : Lang.L("edit.copyName", "name", n);
    }
    public void Speak(string id) { set.language = id; Lang.Use(id); SaveSoon(); Spoke?.Invoke(); }
    public void Remove(Style s) { custom.RemoveAll(x => x.id == s.id); Give(s.id, null); if (set.selected == s.id) set.selected = "midnight"; Touch(); }
    public void UsePicture(string file) { string n = NewId() + Path.GetExtension(file); File.Copy(file, Path.Combine(Store.Folder, n)); Edit(s => { s.animal = Animal.picture; s.imageFile = n; }); }

    public void Toggle(bool on) { if (set.enabled == on) return; set.enabled = on; SaveSoon(); Toggled?.Invoke(); }
    /// An own recording has its own switch, so it can play without the clicks and taps of the other sounds.
    public void Sound(Act a)
    {
        var v = a == Act.meow ? Own : null; string f = v != null && v.on ? Path.Combine(Store.Folder, v.file) : null;
        if (f != null && File.Exists(f)) Sounds.PlayFile(f, set.soundVolume); else if (set.sounds) Sounds.Play(a, now.animal, set.soundVolume);
    }
    public Voice Own => set.voices.TryGetValue(now.id, out var v) ? v : null;
    public void UseSound(string file) { string n = NewId() + Path.GetExtension(file); File.Copy(file, Path.Combine(Store.Folder, n)); Give(now.id, new Voice { file = n, name = Path.GetFileName(file) }); }
    public void UseOwn(bool on) { var v = Own; if (v != null) Give(now.id, new Voice { file = v.file, name = v.name, on = on }); }
    void Lend(string from, string to) { if (set.voices.TryGetValue(from, out var v)) Give(to, new Voice { file = v.file, name = v.name, on = v.on }); }
    void Give(string id, Voice v)
    {
        var all = new Dictionary<string, Voice>(set.voices); all.TryGetValue(id, out var was); if (v == null) all.Remove(id); else all[id] = v; set.voices = all; SaveSoon();
        if (was != null && !all.Values.Any(x => x.file == was.file)) try { File.Delete(Path.Combine(Store.Folder, was.file)); } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }     // our copy, and nobody uses it any more
    }

    public void SaveSoon() { if (saving == null) saving = new Timer(_ => Save()); saving.Change(400, Timeout.Infinite); }
    public void Save()
    {
        lock (custom) try { Store.Write("settings.json", set); Store.Write("styles.json", custom.ToArray().Select(s => s.ToJson()).ToArray()); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }        // disk full or locked: try again at the next change
    }

    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public bool AtLogin
    {
        get { using (var k = Registry.CurrentUser.OpenSubKey(Run)) return k?.GetValue("Cat Cursor") is string s && s.IndexOf(Program.Exe, StringComparison.OrdinalIgnoreCase) >= 0; }
        set { using (var k = Registry.CurrentUser.CreateSubKey(Run)) if (value) k.SetValue("Cat Cursor", "\"" + Program.Exe + "\" --background"); else k.DeleteValue("Cat Cursor", false); }
    }
}
