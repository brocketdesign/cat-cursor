using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

/// One language file: Languages/*.json inside the app, or one somebody added themselves. It only ever holds text.
sealed class Language
{
    public string id, code, name, author, file;      // `file` is set for added ones
    public Dictionary<string, string> texts;
    public sealed class Problem : Exception { public Problem(string key) : base(key) { } }

    /// Anyone can write one of these files, so nothing in it is trusted: wrong kinds, huge texts and lost {words} are left out.
    public Language(string json, string id, string file = null, Dictionary<string, string> english = null)
    {
        Dictionary<string, object> j = null;
        try { if (json.Length < 1000000) j = new JavaScriptSerializer().DeserializeObject(json.TrimStart('\uFEFF')) as Dictionary<string, object>; } catch (Exception e) when (e is ArgumentException || e is InvalidOperationException) { }
        if (j == null) throw new Problem("language.badJson");
        string Line(string k) { var s = new string(((j.TryGetValue(k, out var v) ? v as string : null) ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim(); return s.Length > 40 ? s.Substring(0, 40) : s; }
        name = Line("language"); code = Line("code"); author = Line("author"); this.id = id; this.file = file; texts = new Dictionary<string, string>();
        foreach (var p in (j.TryGetValue("texts", out var t) ? t as Dictionary<string, object> : null) ?? new Dictionary<string, object>())
            if (p.Value is string s)
            {
                if (english != null && (!(english.TryGetValue(p.Key, out var o) || english.TryGetValue(Base(p.Key), out o)) || string.IsNullOrWhiteSpace(s) || s.Length > 600 || !Slots(o).IsSubsetOf(Slots(s)))) continue;
                texts[p.Key] = s;
            }
        if (name == "" || texts.Count == 0) throw new Problem("language.badEmpty");
    }
    public static string Base(string k) => k.EndsWith(".mac") ? k.Substring(0, k.Length - 4) : k.EndsWith(".windows") ? k.Substring(0, k.Length - 8) : k;
    static HashSet<string> Slots(string s) => new HashSet<string>(Regex.Matches(s, @"\{[a-z]+\}").Cast<Match>().Select(m => m.Value));
    public override string ToString() => file == null || author == "" ? name : name + " (" + author + ")";
}

static class Lang
{
    public static readonly string Folder = Path.Combine(Store.Folder, "Languages");
    public static readonly Language English = new Language(Shipped("en"), "en");
    public static List<Language> All { get; private set; } = Load();
    static volatile Language now = English; public static Language Now => now;       // the cat's thread reads this too

    static string Shipped(string id) { using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("lang." + id + ".json"), Encoding.UTF8)) return r.ReadToEnd(); }
    static List<Language> Load()
    {
        var l = Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.StartsWith("lang.") && n != "lang.en.json").Select(n => n.Substring(5, n.Length - 10)).Select(n => new Language(Shipped(n), n, null, English.texts)).ToList();
        if (Directory.Exists(Folder)) foreach (var f in Directory.GetFiles(Folder, "*.json"))
                try { l.Add(new Language(File.ReadAllText(f), "added/" + Path.GetFileName(f), f, English.texts)); } catch (Exception e) when (e is Language.Problem || e is IOException || e is UnauthorizedAccessException) { }
        return new[] { English }.Concat(l.OrderBy(x => x.name, StringComparer.CurrentCultureIgnoreCase)).ToList();
    }
    /// "" follows the computer.
    public static void Use(string id) => now = All.Find(l => l.id == id) ?? Match(CultureInfo.CurrentUICulture.Name) ?? English;

    /// The first of the computer's languages that we have. Simplified and Traditional Chinese are never mixed up.
    public static Language Match(params string[] wanted)
    {
        string Plain(string s)
        {
            s = s.Replace('_', '-').ToLowerInvariant(); if (s != "zh" && !s.StartsWith("zh-")) return s;
            return s.Contains("hant") || !s.Contains("hans") && new[] { "-tw", "-hk", "-mo" }.Any(s.EndsWith) ? "zh-hant" : "zh-hans";
        }
        string Root(string s) => s.StartsWith("zh") ? s : s.Split('-')[0];
        foreach (var w in wanted.Select(Plain)) if (w != "" && (All.Find(l => Plain(l.code) == w) ?? All.Find(l => l.code != "" && Root(Plain(l.code)) == Root(w))) is Language hit) return hit;
        return null;
    }

    /// Checks a file, keeps a copy and returns it. Adding a newer file by the same author replaces the old one.
    public static Language Add(string path)
    {
        if (new FileInfo(path).Length > 1000000) throw new Language.Problem("language.badJson");
        string json = File.ReadAllText(path); var l = new Language(json, "", null, English.texts);
        string name = string.Join("-", new[] { l.code == "" ? l.name : l.code, l.author }.Select(s => new string(s.Where(c => char.IsLetterOrDigit(c) || c == '-').ToArray())).Where(s => s != "")); if (name == "") name = "language";
        Directory.CreateDirectory(Folder); File.WriteAllText(Path.Combine(Folder, name + ".json"), json); All = Load();
        return All.Find(x => x.id == "added/" + name + ".json") ?? l;
    }
    /// Kept next to the others under another ending, so a mistake can be undone.
    public static void Remove(Language l) { if (l.file == null) return; File.Copy(l.file, l.file + ".removed", true); File.Delete(l.file); All = Load(); }
    /// The English file, ready to be translated.
    public static string Template() => Shipped("en").Replace("\"language\": \"English\"", "\"language\": \"My language\"").Replace("\"code\": \"en\"", "\"code\": \"\"").Replace("\"author\": \"brocketdesign\"", "\"author\": \"\"");

    /// The text for a key in the chosen language, or in English. "key.windows" wins over "key", for words that differ between Mac and Windows.
    /// After the key come pairs: the name of a {word}, and what to put there.
    public static string L(string key, params string[] fill)
    {
        var n = now.texts; var e = English.texts;
        if (!(n.TryGetValue(key + ".windows", out var s) || n.TryGetValue(key, out s) || e.TryGetValue(key + ".windows", out s) || e.TryGetValue(key, out s))) return key;
        return fill.Length == 0 ? s : Regex.Replace(s, @"\{([a-z]+)\}", m => { int i = Array.IndexOf(fill, m.Groups[1].Value); return i >= 0 && i % 2 == 0 ? fill[i + 1] : m.Value; });
    }
    /// Fonts that draw this language the way its readers expect. Chinese and Japanese share characters but not shapes.
    public static string Font => "Segoe UI" + (now.code.StartsWith("ja") ? ", Yu Gothic UI, Meiryo UI" : now.code.StartsWith("zh-Hant") ? ", Microsoft JhengHei UI" : now.code.StartsWith("zh") ? ", Microsoft YaHei UI" : now.code.StartsWith("ko") ? ", Malgun Gothic" : "");
}
