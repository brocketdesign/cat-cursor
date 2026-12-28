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
    public string[] mutedSounds = Array.Empty<string>();
}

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
        set.mutedSounds = NormalizeMutedSounds(set.mutedSounds);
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
        if (s.IsBuiltin) { s.id = NewId(); if (s.name == old.name) s.name = Lang.L("edit.copyName", "name", old.Title); custom.Add(s); set.selected = s.id; }
        else { int i = custom.FindIndex(x => x.id == s.id); if (i < 0) return; custom[i] = s; }
        Touch();
    }
    static string NewId() => Guid.NewGuid().ToString().ToUpperInvariant();
    public void Add(Style s) { custom.Add(s); Select(s.id); }
    public void Duplicate() { var s = now.Copy(); s.id = NewId(); s.name = CopyName(now.Title); Add(s); }
    /// "My Fox", and not "My My Fox" for a copy of a copy.
    public static string CopyName(string n)
    {
        var around = Lang.L("edit.copyName").Split(new[] { "{name}" }, StringSplitOptions.None); string a = around[0], b = around[around.Length - 1];
        return (a + b) != "" && n.StartsWith(a, StringComparison.Ordinal) && n.EndsWith(b, StringComparison.Ordinal) && n.Length > a.Length + b.Length ? n : Lang.L("edit.copyName", "name", n);
    }
    public void Speak(string id) { set.language = id; Lang.Use(id); SaveSoon(); Spoke?.Invoke(); }
    public void Remove(Style s) { custom.RemoveAll(x => x.id == s.id); if (set.selected == s.id) set.selected = "midnight"; Touch(); }
    public void UsePicture(string file) { string n = NewId() + Path.GetExtension(file); File.Copy(file, Path.Combine(Store.Folder, n)); Edit(s => { s.animal = Animal.picture; s.imageFile = n; }); }

    public void Toggle(bool on) { if (set.enabled == on) return; set.enabled = on; SaveSoon(); Toggled?.Invoke(); }
    static string[] NormalizeMutedSounds(string[] raw)
    {
        if (raw == null || raw.Length == 0) return Array.Empty<string>();
        var valid = new HashSet<string>(SoundEffects.All.Select(k => k.ToString()), StringComparer.Ordinal);
        return raw.Where(x => x != null && valid.Contains(x)).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray();
    }
    public bool IsSoundEnabled(SoundEffect kind)
    {
        var muted = Volatile.Read(ref set.mutedSounds);
        if (muted == null || muted.Length == 0) return true;
        string name = kind.ToString();
        for (int i = 0; i < muted.Length; i++) if (muted[i] == name) return false;
        return true;
    }
    public void SetSoundEnabled(SoundEffect kind, bool on)
    {
        if (IsSoundEnabled(kind) == on) return;
        var cur = Volatile.Read(ref set.mutedSounds) ?? Array.Empty<string>();
        string name = kind.ToString();
        var next = on ? cur.Where(x => x != name).ToArray() : cur.Concat(new[] { name }).ToArray();
        Volatile.Write(ref set.mutedSounds, NormalizeMutedSounds(next));
        SaveSoon();
    }
    public bool ShouldPlaySound(Act a) => set.sounds && SoundEffects.Of(a) is SoundEffect kind && IsSoundEnabled(kind);
    public void Sound(Act a) { if (ShouldPlaySound(a)) Sounds.Play(a, now.animal, set.soundVolume); }
    public Act? PreviewSoundAct
    {
        get
        {
            if (!set.sounds) return null;
            if (IsSoundEnabled(SoundEffect.voice)) return SoundEffect.voice.PreviewAct();
            foreach (var kind in SoundEffects.All) if (IsSoundEnabled(kind)) return kind.PreviewAct();
            return null;
        }
    }
    public void PreviewSound() { if (PreviewSoundAct is Act a) Sounds.Play(a, now.animal, set.soundVolume); }

    public void SaveSoon() { if (saving == null) saving = new Timer(_ => Save()); saving.Change(400, Timeout.Infinite); }
    public void Save()
    {
        saving?.Change(Timeout.Infinite, Timeout.Infinite);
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
