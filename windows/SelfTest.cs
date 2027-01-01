using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Threading;

/// The Mac app's checks, plus a few that only make sense on Windows. A scripted mouse is used, so the real pointer never moves.
static class SelfTest
{
    static readonly StringBuilder log = new StringBuilder(); static bool ok = true;
    static void Check(string n, bool b, object note = null) { log.AppendLine((b ? "PASS " : "FAIL ") + n + "  " + note); ok &= b; }
    static MouseSample At(double x, double y) => new MouseSample { p = new P2(x, y) };
    static HashSet<Act> Go(double secs, Follower f, Func<double, int, MouseSample> g) { var s = new HashSet<Act>(); for (int i = 0; i < (int)(secs * 60); i++) { f.step(1 / 60.0, g(i / 60.0, i)); s.Add(f.anim.act); } return s; }
    static Follower Fresh() { var f = new Follower { size = 0.72 }; f.jump(new P2(500, 500)); Go(1.5, f, (t, i) => At(500, 500)); return f; }
    static List<Act> Cues(double secs, Func<double, int, MouseSample> g) { var f = Fresh(); var l = new List<Act>(); for (int i = 0; i < (int)(secs * 60); i++) { f.step(1 / 60.0, g(i / 60.0, i)); if (f.cue is Act a) l.Add(a); } return l; }

    public static bool Logic(string path)
    {
        var f = Fresh(); Check("settles to idle", f.anim.act == Act.idle, f.anim.act);
        var paw = Rig.ProjectGround(M.cos(f.anim.heading) * 33, M.sin(f.anim.heading) * 33);
        Check("paws rest on the pointer", M.hypot(f.pos.x + paw.x * 0.72 - 500, f.pos.y + paw.y * 0.72 - 501) < 2);
        foreach (var (n, x, y) in new[] { ("right", 900.0, 500.0), ("left", 100, 500), ("up", 500, 900), ("down", 500, 100) }) { f = Fresh(); var r = Go(0.6, f, (t, i) => At(x, y)); Check("runs " + n, r.Contains(Act.run)); Check("catches up " + n, M.hypot(f.pos.x - x, f.pos.y - y) < 45, f.gap); }
        foreach (var (n, a) in new[] { ("right", 0f), ("left", M.PI), ("up", M.PI / 2), ("down", -M.PI / 2) }) foreach (var v in new[] { 60.0, 150, 400 })
            { f = Fresh(); Go(1, f, (t, i) => At(500 + Math.Cos(a) * v * t, 500 + Math.Sin(a) * v * t)); Check($"faces {n} when going {n} at {v}", M.abs(M.wrapAngle(f.anim.heading - a)) < 0.3f, f.anim.heading); }
        f = Fresh(); float worst = 0; Go(20, f, (t, i) =>
        {
            var m = At(500 + 380 * Math.Sin(t * 3.1) * Math.Cos(t * 1.7), 500 + 300 * Math.Sin(t * 2.3)); m.leftClicks = i % 47 == 0 ? 1 : 0; m.scroll = i % 200 < 30 ? 6 : 0;
            var p = f.anim.pose; worst = new[] { worst, p.head.Length, p.hip.Length, p.chest.Length, p.fl.Length }.Max(); if (float.IsNaN(worst)) worst = 999; return m;
        }); Check("body holds together", worst < 95, worst);
        f = Fresh(); for (int i = 0; i < 40; i++) { var m = At(900, 500); m.leftClicks = 1; f.step(0.5, m); } Check("survives a slow computer", f.anim.pose.head.Length < 95);
        f = Fresh(); Check("slow move walks", Go(1, f, (t, i) => At(500 + 90 * t, 500)).Contains(Act.walk));
        MouseSample Still500(Action<int, Box> c, int i) { var b = new Box { m = At(500, 500) }; c(i, b); return b.m; }
        bool Does(double secs, Act a, Action<int, Box> c) { f = Fresh(); return Go(secs, f, (t, i) => Still500(c, i)).Contains(a); }
        Check("left click", Does(0.1, Act.leftPaw, (i, b) => b.m.leftClicks = i == 2 ? 1 : 0)); Check("right click", Does(0.1, Act.rightPaw, (i, b) => b.m.rightClicks = i == 2 ? 1 : 0)); Check("middle click", Does(0.1, Act.bothPaws, (i, b) => b.m.otherClicks = i == 2 ? 1 : 0));
        f = Fresh(); Check("drag", Go(0.5, f, (t, i) => { var m = At(500 + 100 * t, 500); m.left = true; m.leftClicks = i == 0 ? 1 : 0; return m; }).Contains(Act.drag));
        f = Fresh(); Go(1, f, (t, i) => { var m = At(500 + 100 * t, 500); m.left = true; m.leftClicks = i == 0 ? 1 : 0; return m; }); float slowDrag = f.anim.gait;
        f = Fresh(); Go(1, f, (t, i) => { var m = At(500 + 500 * t, 500); m.left = true; m.leftClicks = i == 0 ? 1 : 0; return m; }); float quickDrag = f.anim.gait;
        Check("drag legs keep up with the pointer", f.anim.act == Act.drag && quickDrag > slowDrag + 0.2f, slowDrag + " " + quickDrag);
        f = Fresh(); Go(0.6, f, (t, i) => { var m = At(500 + 500 * t, 500); m.left = true; m.leftClicks = i == 0 ? 1 : 0; return m; }); Go(0.5, f, (t, i) => { var m = At(800, 500); m.left = true; return m; });
        Check("drag legs stop when the hand stops", f.anim.act == Act.drag && f.anim.gait < 0.05f, f.anim.gait);
        Go(1, f, (t, i) => At(550, 500)); Check("drag ends", f.anim.act == Act.idle, f.anim.act);
        Check("scroll rolls", Does(0.4, Act.roll, (i, b) => b.m.scroll = 4)); Go(1, f, (t, i) => At(500, 500)); Check("roll ends", f.anim.act == Act.idle, f.anim.act);
        Check("volume talks", Does(0.1, Act.meow, (i, b) => b.m.volume = i == 1 ? 0.5f : (float?)null)); Check("busy waits", Does(0.2, Act.loading, (i, b) => b.m.busy = true));
        f = Fresh(); var s = Go(1.6, f, (t, i) => At(500 + 35 * Math.Sin(t * 2 * Math.PI * 3), 500)); Check("gentle shake purrs", s.Contains(Act.purr) && !s.Contains(Act.fall));
        f = Fresh(); s = Go(1.6, f, (t, i) => At(500 + 150 * Math.Sin(t * 2 * Math.PI * 4), 500)); Check("hard shake falls", s.Contains(Act.fall) && !s.Contains(Act.purr));
        foreach (var (n, wide, fast, a) in new[] { ("spinning", 150.0, 4.0, Act.fall), ("purring", 35.0, 3.0, Act.purr) })
        {
            f = Fresh(); for (int i = 0; i < 200 && f.anim.act != a; i++) f.step(1 / 60.0, At(500 + wide * Math.Sin(i / 60.0 * 2 * Math.PI * fast), 500));
            int stalls = 0, busy = 0; double far = 0; for (int i = 0; i < 100; i++) { double q = i / 60.0 * 2.2; var p = f.pos; f.step(1 / 60.0, At(500 + 400 * Math.Sin(q), 900 - 400 * Math.Cos(q))); if (f.anim.act == a) busy++; if (i > 30) { far = Math.Max(far, f.gap); if (M.hypot(f.pos.x - p.x, f.pos.y - p.y) < 2) stalls++; } }
            Check("glides along while " + n, stalls == 0 && busy == 100 && far < 260, $"{stalls} stalls, {busy} frames, {far:0} away");
        }
        f = Fresh(); s = Go(60, f, (t, i) => At(500, 500)); Check("sits, then sleeps", s.Contains(Act.sit) && f.anim.act == Act.sleep); Check("wakes", Go(0.3, f, (t, i) => At(530, 500)).Contains(Act.wake));
        f = Fresh(); f.allowSleep = false; Check("no nap when off", !Go(60, f, (t, i) => At(500, 500)).Contains(Act.sleep));
        Follower Left(Plaything toy) { var q = Fresh(); q.toy = toy; return q; }
        f = Left(Plaything.yarn); Check("does not play too soon", !Go(8, f, (t, i) => At(500, 500)).Contains(Act.play)); s = Go(40, f, (t, i) => At(500, 500));
        Check("plays when left alone, with breaks", s.Contains(Act.play) && s.Contains(Act.sit) && !s.Contains(Act.sleep)); Go(40, f, (t, i) => At(500, 500)); Check("sleeps after playing", f.anim.act == Act.sleep);
        f = Left(Plaything.fish); Check("plays nothing while you type", !Go(60, f, (t, i) => { var m = At(500, 500); m.typed = i % 60 == 0; return m; }).Contains(Act.play));
        foreach (var toy in Toys.Real)
        {
            f = Left(toy); Go(18, f, (t, i) => At(500, 500)); Check("plays with " + toy, f.anim.act == Act.play && f.anim.toy == toy && f.anim.toyShow > 0.95f);
            float jump = 0, body = 0; var old = toy.At(0).p; for (int i = 1; i < 3000; i++) { var here = toy.At(i / 120f).p; jump = Math.Max(jump, (here - old).Length); old = here; }
            var a = new Animator { toys = toy }; a.play(Act.play); for (int i = 0; i < 1500; i++) { a.step(1 / 60f); body = new[] { body, a.pose.head.Length, a.pose.fl.Length, a.pose.hl.Length }.Max(); }
            Check(toy + " moves smoothly", jump < 5 && body < 95, jump + " " + body);
            Go(0.1, f, (t, i) => At(560, 500)); Check("drops the " + toy + " when the mouse moves", f.anim.act != Act.play); Go(0.4, f, (t, i) => At(560, 500)); Check("and it is gone", f.anim.toyShow < 0.02f);
        }
        { var ta = new Animator { toys = Plaything.yarn }; ta.play(Act.play); for (int i = 0; i < 40; i++) ta.step(1 / 60f); ta.heading = 2.35f; Check("a toy goes behind a cat facing away", ta.toyShow > 0.9f && Still.ToyBehind(ta)); ta.heading = -2.35f; Check("and stays in front of one facing you", !Still.ToyBehind(ta)); }
        f = Left(Plaything.none); Check("no toy, no play", !Go(39, f, (t, i) => At(500, 500)).Contains(Act.play)); f = Left(Plaything.any); Go(18, f, (t, i) => At(500, 500)); Check("surprise picks a real toy", Toys.Real.Contains(f.anim.toy) && f.anim.act == Act.play);
        Check("one sound per click", Cues(1, (t, i) => Still500((n, b) => b.m.leftClicks = n == 2 ? 1 : 0, i)).SequenceEqual(new[] { Act.leftPaw })); Check("one sound per scroll", Cues(1, (t, i) => Still500((n, b) => b.m.scroll = 4, i)).SequenceEqual(new[] { Act.roll }));
        Check("one sound per volume change", Cues(1, (t, i) => Still500((n, b) => b.m.volume = n == 1 ? 0.5f : (float?)null, i)).SequenceEqual(new[] { Act.meow }));
        Check("hard shake sounds once", Cues(1.6, (t, i) => At(500 + 150 * Math.Sin(t * 2 * Math.PI * 4), 500)).SequenceEqual(new[] { Act.fall })); Check("moving and resting are silent", Cues(60, (t, i) => At(500 + Math.Min(400, 300 * t), 500)).Count == 0);
        var broken = Sounds.Broken(); Check("every sound is there", broken.Length == 0, string.Join(" ", broken));
        f = Fresh(); Go(0.6, f, (t, i) => At(900, 500)); Go(1.5, f, (t, i) => At(900, 500)); Check("turns back to face you", M.abs(M.wrapAngle(f.anim.heading + 0.8f)) < 0.1f, f.anim.heading);
        var js = new System.Web.Script.Serialization.JavaScriptSerializer(); int lost = 0;
        for (int i = 0; i < 200; i++) { var r = Style.Surprise(); if (Style.FromJson(js.Deserialize<Dictionary<string, object>>(js.Serialize(r.ToJson()))).Key != r.Key) lost++; } Check("styles survive saving", lost == 0, lost);
        var mac = Style.FromJson(js.Deserialize<Dictionary<string, object>>("{\"id\":\"X\",\"name\":\"From a Mac\",\"animal\":\"fox\",\"pattern\":2,\"accessory\":\"bow\",\"fluff\":2.4000000953674316,\"nose\":true,\"emoji\":\"\U0001F438\"}")); Check("opens a style made on a Mac", mac.animal == Animal.fox && mac.pattern == Pattern.tuxedo && mac.accessory == Accessory.bow && mac.nose);
        var a1 = new Model(); a1.set.sounds = false; a1.set.soundVolume = 0.3; a1.Select("marmalade"); a1.Edit(x => x.fur = "3366FF"); a1.Edit(x => x.name = "Blue"); Check("editing a built-in makes one copy", a1.custom.Count == 1 && a1.Current.name == "Blue" && Style.Builtins[1].fur == "F08C2E");
        a1.Save(); var b1 = new Model(); Check("settings and styles survive a restart", b1.custom.Count == 1 && b1.Current.Key == a1.Current.Key && !b1.set.sounds && b1.set.soundVolume == 0.3); b1.Remove(b1.Current); Check("delete falls back to Midnight", b1.custom.Count == 0 && b1.Current.id == "midnight"); b1.Save();
        var en = Lang.English.texts; var ids = Lang.All.Where(l => l.file == null).Select(l => l.id).ToArray(); Check("ships five languages", new[] { "en", "zh-Hans", "fr", "ja", "es" }.All(ids.Contains), string.Join(" ", ids));
        foreach (var l in Lang.All.Where(l => l.file == null && l.id != "en")) { var gone = en.Keys.Where(k => Language.Base(k) == k && !l.texts.ContainsKey(k)).ToArray(); Check(l.code + " is complete", gone.Length == 0, string.Join(" ", gone)); }
        var need = Enum.GetNames(typeof(Act)).Select(x => "move." + x).Concat(Enum.GetNames(typeof(Plaything)).Select(x => "toy." + x)).Concat(Enum.GetNames(typeof(Animal)).Select(x => "animal." + x)).Concat(Enum.GetNames(typeof(Pattern)).Select(x => "pattern." + x)).Concat(Enum.GetNames(typeof(Accessory)).Select(x => "wear." + x)).Concat(Style.Builtins.Select(x => "style." + x.id)).Where(k => !en.ContainsKey(k)).ToArray(); Check("every move and style has a text", need.Length == 0, string.Join(" ", need));
        Lang.Use("en"); Check("English stays as it was", Style.Builtins.All(x => x.Title == x.name && x.Says == x.word) && Lang.L("menu.off") == "Turn off" && Lang.L("cursor.login") == "Open when I sign in");
        string Finds(params string[] w) => Lang.Match(w)?.id;
        Check("follows the computer", Finds("fr-CA") == "fr" && Finds("zh-CN") == "zh-Hans" && Finds("es-MX") == "es" && Finds("ja") == "ja" && Finds("xx", "ja-JP") == "ja" && Finds("en-GB", "fr") == "en" && Finds("") == null); Check("Traditional Chinese readers don't get Simplified", Finds("zh-Hant-TW") == null && Finds("zh-HK") == null);
        Lang.Use("fr"); var own = Style.Builtins[8].Copy(); string was = own.Title; own.id = "X"; own.word = "Hello"; Check("built-in styles are translated, own names and words are not", was == "Ours" && own.Title == "Bear" && own.Says == "Hello" && Style.Builtins[8].Says == "GROAR !");
        Check("a copy of a copy keeps its name", Model.CopyName("Ours") == "Ours à moi" && Model.CopyName("Ours à moi") == "Ours à moi"); Check("fills in words", Lang.L("delete.ask", "name", "{name} $1") == "Supprimer « {name} $1 » ?");
        Language Read(string t) { try { return new Language(t, "t", null, en); } catch (Language.Problem) { return null; } }
        var bits = Read("{\"language\":\"Test\",\"code\":\"xx\",\"texts\":{\"tab.style\":\"Look\",\"delete.ask\":\"Gone?\",\"nonsense\":\"x\",\"tab.cursor\":5,\"edit.nose\":\" \"}}"); Check("keeps only the good lines of a file", bits != null && bits.texts.Count == 1 && bits.texts["tab.style"] == "Look");
        Check("refuses broken files", Read("{") == null && Read("[]") == null && Read("{\"texts\":{\"tab.style\":\"x\"}}") == null && Read("{\"language\":\"A\",\"texts\":{}}") == null); Check("the file to translate opens again", Read(Lang.Template())?.texts.Count == en.Count && Lang.Template().Contains("My language"));
        string mineFile = Path.Combine(Store.Folder, "in.txt"); File.WriteAllText(mineFile, "{\"language\":\"Nederlands\",\"code\":\"nl\",\"author\":\"../../An na\",\"texts\":{\"tab.style\":\"Stijl\"}}"); var nl = Lang.Add(mineFile); int had = Lang.All.Count; Lang.Add(mineFile);
        b1.Speak(nl.id); Check("somebody's own language works", Lang.L("tab.style") == "Stijl" && Lang.L("tab.cursor") == "Cursor" && Finds("nl-BE") == nl.id, nl.id); Check("its file stays in its folder", Path.GetFullPath(Path.GetDirectoryName(nl.file)) == Path.GetFullPath(Lang.Folder)); Check("adding it again replaces it", Lang.All.Count == had);
        b1.Save(); Lang.Use("en"); var again = new Model(); Check("the language is remembered", again.set.language == nl.id && Lang.Now.id == nl.id); Lang.Remove(nl); again.Speak(""); Check("a language can be removed", Lang.All.Count == had - 1 && Lang.Now.file == null); again.Speak("en"); again.Save();
        b1.AtLogin = true; bool on = b1.AtLogin; b1.AtLogin = false; Check("opens at sign-in, and can be turned off", on && !b1.AtLogin);
        // Heroes
        Check("six heroes", Style.Builtins.Count(x => x.power != Power.none) == 6);
        var olds = Style.FromJson(js.Deserialize<Dictionary<string, object>>("{\"pattern\":1,\"name\":\"Old\",\"accent\":\"E5B437\",\"accessory\":\"collar\",\"fluff\":1,\"outline\":\"FAFAF7\",\"ears\":1,\"word\":\"MEOW!\",\"head\":1,\"pupil\":\"15181C\",\"eye\":\"F2D24B\",\"accessoryColor\":\"D8392F\",\"animal\":\"cat\",\"eyeSize\":1,\"outlineWidth\":1,\"fur2\":\"59626F\",\"pupilSize\":0.8,\"inner\":\"C8A3A6\",\"nose\":true,\"chub\":1,\"tail\":1,\"id\":\"OLD\",\"fur\":\"8E97A3\"}"));
        Check("styles saved before heroes still open", olds.power == Power.none);
        var heroCopy = Style.FromJson(js.Deserialize<Dictionary<string, object>>(js.Serialize(Style.Builtins.First(x => x.id == "voltpaw").ToJson())));
        Check("hero styles survive saving", heroCopy.power == Power.lightning && heroCopy.pattern == Pattern.hood && heroCopy.accessory == Accessory.cape);
        foreach (var hs in Style.Builtins)
        {
            var pw = new Powers(); bool hero = hs.power != Power.none; var ff = Fresh(); int most = 0; double slow = 0;
            void Go2(double secs, Func<double, int, MouseSample> g2) { for (int i = 0; i < (int)(secs * 60); i++) { ff.step(1 / 60.0, g2(i / 60.0, i)); var t0 = System.Diagnostics.Stopwatch.GetTimestamp(); pw.Step(1 / 60.0, hs.power, hs, ff.pos, 0.72, ff.anim.act, ff.cue, ff.pos); most = Math.Max(most, pw.Sparks(hs, 0.72).Count); slow = Math.Max(slow, (System.Diagnostics.Stopwatch.GetTimestamp() - t0) / (double)System.Diagnostics.Stopwatch.Frequency); } }
            Go2(3, (t, i) => At(500 + 700 * Math.Sin(t * 4), 500 + 300 * Math.Cos(t * 5))); int trail = most;
            most = 0; Go2(3, (t, i) => At(500, 500)); most = 0;
            Go2(0.4, (t, i) => { var m = At(500, 500); m.leftClicks = i == 2 ? 1 : 0; return m; });
            Check(hs.name + ": trail and tap", hero ? trail > 15 && most > 3 : trail == 0 && most == 0, $"trail {trail}, tap {most}, slowest {slow * 1000:0.00} ms");
            Go2(45, (t, i) => At(500, 500)); Check(hs.name + ": nothing left while asleep", pw.Empty);
        }

        {   // hide while typing
            var tf = new TypingFlee();
            void Tick(int n, Func<int, bool> typed, bool moved = false)
            { for (int i = 0; i < n; i++) tf.Step(1 / 60.0, typed(i), moved, false, true, moved ? 0 : 9); }
            Tick(60, i => false); Check("typing: idle stays shown", !tf.typing && !tf.fleeing && !tf.fled);
            Tick(1, i => true); Check("typing: starts a flee", tf.typing && tf.fleeing && !tf.fled && (tf.dir == -1 || tf.dir == 1), tf.dir);
            Tick(30, i => i % 15 == 0); Check("typing: still fleeing", tf.fleeing && tf.typing);
            tf.FadeDone(0.5); Check("typing: not done before the fade ends", tf.fleeing);
            tf.FadeDone(0.01); Check("typing: fled after the fade", !tf.fleeing && tf.fled && tf.typing);
            Tick(60, i => i % 15 == 0); Check("typing: stays gone, no second flee", tf.typing && tf.fled && !tf.fleeing);
            Tick(120, i => false); Check("typing: comes back after the keys stop", !tf.typing && !tf.fled && !tf.fleeing);
            Tick(1, i => true); Check("typing: flees again", tf.typing && tf.fleeing);
            Tick(10, i => false, moved: true); Check("typing: a pointer move brings it back", !tf.typing && !tf.fleeing && !tf.fled);
            tf.Step(1 / 60.0, true, false, false, true, 9); tf.Step(1 / 60.0, true, false, false, true, 9); Check("typing: a key starts it again", tf.typing);
            tf.Step(1 / 60.0, true, false, false, false, 9); Check("typing: turning the setting off ends it at once", !tf.typing && !tf.fleeing && !tf.fled);
            var tf2 = new TypingFlee(); for (int i = 0; i < 60; i++) tf2.Step(1 / 60.0, i == 3, false, false, false, 9);
            Check("typing: nothing when the setting is off", !tf2.typing);
        }
        {   // slow way home after typing: capped speed and facing the pointer
            f = Fresh(); f.capSpeed = 300; f.jump(new P2(100, 500)); Go(1, f, (t, i) => At(500, 500));
            Check("homing: still on the way after 1 s", f.gap > 60, f.gap);
            Check("homing: runs facing the pointer", Math.Abs(M.wrapAngle(f.anim.heading)) < 0.3f, f.anim.heading);
            Go(3, f, (t, i) => At(500, 500));
            Check("homing: gets there", f.gap < 45, f.gap);
            f = Fresh(); f.jump(new P2(100, 500)); Go(1, f, (t, i) => At(500, 500));
            Check("homing: without the cap it flies back", f.gap < 45, f.gap);
        }

        File.WriteAllText(path, log.ToString()); return ok;
    }
    sealed class Box { public MouseSample m; }

    static void Shot(string path) { var b = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var i = new Bitmap(b.Width, b.Height)) { using (var g = Graphics.FromImage(i)) g.CopyFromScreen(b.X, b.Y, 0, 0, b.Size); i.Save(path, ImageFormat.Png); } }

    /// Puts the real overlay on the real screen, first with a scripted pointer, then with simulated mouse input.
    public static bool Screen(string dir)
    {
        var area = System.Windows.Forms.Screen.PrimaryScreen.Bounds; double cx = area.Width / 2.0, cy = -area.Height / 2.0; var seen = new HashSet<Act>(); int n = 0, frames = 0; double next = 0; var end = new ManualResetEvent(false);
        var model = new Model(); model.set.sounds = false; model.Select("marmalade");
        var o = new Overlay(model) { done = () => end.Set() };
        o.script = t =>
        {
            var m = At(cx, cy);
            if (t < 1.5) m.p = new P2(cx + 300 * Math.Cos(t * 3), cy + 160 * Math.Sin(t * 3));
            else if (t < 3) m.leftClicks = t > 2.2 && !seen.Contains(Act.leftPaw) ? 1 : 0;
            else if (t < 4) m.scroll = 5;
            else if (t < 5.5) m.volume = t > 4.4 && !seen.Contains(Act.meow) ? 0.8f : (float?)null;
            else if (t < 7) m.p = new P2(cx + 160 * Math.Sin(t * 25), cy);
            else if (t > 10) return null;
            return m;
        };
        o.watch = (t, s, f) => { frames++; seen.Add(f.anim.act); if (t > next) { next = t + 0.5; s.bmp.Save(Path.Combine(dir, $"frame{++n:00}.png"), ImageFormat.Png); } };
        var w = System.Diagnostics.Stopwatch.StartNew(); o.Start(); Thread.Sleep(4800); Shot(Path.Combine(dir, "screen.png")); end.WaitOne(20000); double secs = w.Elapsed.TotalSeconds; o.Stop();
        Check("the cat runs on screen", o.failed == null && frames > 50, $"{frames} frames in {secs:0.0} s, software drawing: {Renderer.Shared.Software} {o.failed}");
        foreach (var a in new[] { Act.run, Act.leftPaw, Act.roll, Act.meow, Act.fall }) Check("shows " + a, seen.Contains(a));

        // Real input, sent through Windows itself
        long arrow = SystemPointer.Fingerprint(); seen.Clear(); o = new Overlay(model); o.watch = (t, s, f) => { lock (seen) seen.Add(f.anim.act); };
        o.Start(); Thread.Sleep(1500); long dot = SystemPointer.Fingerprint(); Check("the arrow turns into a dot", dot != arrow);
        void Send(int x, int y, int data, int flags) => Native.SendInput(1, new[] { new Native.MOUSEINPUT { dx = x, dy = y, data = data, flags = flags } }, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MOUSEINPUT)));
        void Move(double x, double y) => Send((int)(x * 65535), (int)(y * 65535), 0, 0x8001);
        bool Saw(Act a) { lock (seen) return seen.Contains(a); }
        for (int i = 0; i < 40; i++) { Move(0.3 + i * 0.01, 0.5); Thread.Sleep(15); } Thread.Sleep(900); Native.GetCursorPos(out var at); Check("simulated mouse moves the pointer", Math.Abs(at.x - 0.69 * area.Width) < 5, at.x); Check("follows the real pointer", Saw(Act.run) || Saw(Act.walk)); double S = Native.Scale(at);
        Check("stands at the real pointer", M.hypot(o.follower.pos.x - at.x / S, o.follower.pos.y + at.y / S) < 45, $"{o.follower.pos.x:0},{o.follower.pos.y:0} pointer {at.x},{at.y}"); Shot(Path.Combine(dir, "live.png"));
        Send(0, 0, 0, 0x8); Send(0, 0, 0, 0x10); Thread.Sleep(600); Check("hears a right click", Saw(Act.rightPaw));
        for (int i = 0; i < 6; i++) { Send(0, 0, -120, 0x800); Thread.Sleep(60); } Thread.Sleep(300); Check("hears scrolling", Saw(Act.roll));
        o.ToggleYarn(); Thread.Sleep(500); Check("throws the yarn", o.HasYarn && o.failed == null); Shot(Path.Combine(dir, "yarn.png")); o.ToggleYarn(); Thread.Sleep(300); Check("puts the yarn away", !o.HasYarn);
        model.set.hidePointer = false; Thread.Sleep(500); Check("shows the arrow when asked", SystemPointer.Fingerprint() == arrow); model.set.hidePointer = true; Thread.Sleep(500);
        // Typing hides everything, but clicks in an administrator program must not be mistaken for typing.
        void Key() { foreach (int up in new[] { 0, 2 }) Native.SendInput(1, new[] { new Native.MOUSEINPUT { type = (IntPtr)1, dx = 0x10, dy = up } }, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MOUSEINPUT))); }
        bool Soon(Func<bool> f) => SpinWait.SpinUntil(() => { Thread.Sleep(30); return f(); }, 3000);
        Check("asks Windows what it may hear", Reach.Now() == Hearing.all, Reach.Now());
        Key(); Check("typing hides the dot", Soon(() => SystemPointer.Fingerprint() != dot && SystemPointer.Fingerprint() != arrow));
        o.hearing = () => Hearing.administrator; Check("the dot is back in an administrator program", Soon(() => SystemPointer.Fingerprint() == dot));
        Key(); Thread.Sleep(700); Check("and stays there", SystemPointer.Fingerprint() == dot);
        o.hearing = () => Hearing.elsewhere; Check("the permission screen gets the normal arrow", Soon(() => SystemPointer.Fingerprint() == arrow));
        o.hearing = () => Hearing.all; Check("and the dot returns after it", Soon(() => SystemPointer.Fingerprint() == dot));
        o.Stop(); Check("gives the arrow back", SystemPointer.Fingerprint() == arrow); Check("no errors", o.failed == null, o.failed);
        using (var probe = new Layer(false))
        {
            probe.HideFromCapture(true); Native.GetWindowDisplayAffinity(probe.Handle, out uint aff); Check("hides from screenshots", aff == 0x11u, aff);
            probe.HideFromCapture(false); Native.GetWindowDisplayAffinity(probe.Handle, out aff); Check("and shows in them again", aff == 0u, aff);
        }
        File.WriteAllText(Path.Combine(dir, "screen.txt"), log.ToString()); return ok;
    }

    /// If a test gets stuck, writes down what every step was doing instead of just timing out.
    static string step = "start";
    static void Watch(string file, int seconds)
    {
        var main = Thread.CurrentThread;
        new Thread(() =>
        {
            Thread.Sleep(seconds * 1000);
#pragma warning disable 618
            string where; try { main.Suspend(); where = new System.Diagnostics.StackTrace(main, false).ToString(); } catch (Exception e) { where = e.Message; } finally { try { main.Resume(); } catch (ThreadStateException) { } }
#pragma warning restore 618
            File.WriteAllText(file, log + "FAIL stuck at " + step + "\n" + where); Environment.Exit(4);
        }) { IsBackground = true }.Start();
    }

    public static bool StudioTest(string dir)
    {
        Directory.CreateDirectory(dir); Watch(Path.Combine(dir, "studio.txt"), 240);
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown }; var model = new Model(); model.set.sounds = false; model.Select("tuxedo");
        var s = new Studio(model); s.Show(); Exception bad = null; app.DispatcherUnhandledException += (o, e) => { bad = e.Exception; e.Handled = true; };
        void Wait(double secs) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(secs) }; t.Tick += (o, e) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
        Wait(1.5); s.Snap(Path.Combine(dir, "studio-style.png")); Shot(Path.Combine(dir, "studio-screen.png")); int steps = 0;
        foreach (var now in s.ClickEverything()) { step = now; Wait(0.06); steps++; if (now == "cursor tab") { Wait(0.4); s.Snap(Path.Combine(dir, "studio-cursor.png")); } if (now == "style Emoji") { Wait(0.4); s.Snap(Path.Combine(dir, "studio-emoji.png")); } if (bad != null) { Check(now, false, bad); break; } }
        Check("every button works", bad == null, steps + " presses");
        foreach (var l in Lang.All)
        {
            step = "language " + l.id; model.Speak(l.id); var on = new[] { "bear", "fox", "marmalade", "santa", "midnight", "smoke" };
            foreach (var look in new[] { "yarn", "parts" })
            {
                s.Dress(look); for (int i = 0; i < 6; i++) { if (l.id != "en" && i != 5 && (look == "yarn") != (i % 2 == 0)) continue; model.Select(on[i]); s.OpenTab(i); Wait(0.2); s.Snap(Path.Combine(dir, l.id + "-" + look + "-" + i + ".png")); }
                Studio.Snap(s.Languages(), Path.Combine(dir, l.id + "-picker-" + look + ".png"));
            }
            s.Dress("yarn"); model.Select("frog"); s.OpenTab(0); Wait(0.2); s.Snap(Path.Combine(dir, l.id + "-emoji.png"));
            foreach (var id in new[] { "midnight", "bunny" }) using (var i = Still.Image(Style.Builtins.First(x => x.id == id), Act.meow, 0.5f)) i.Save(Path.Combine(dir, l.id + "-says-" + id + ".png"), ImageFormat.Png);
        }
        Check("switches languages while open", bad == null && model.custom.Count == 0, bad); step = "language menu"; var menu = s.Languages(); Check("the picker lists every language", Studio.Count(menu, "language") == Lang.All.Count + 1, Studio.Count(menu, "language")); s.OpenLanguages(true); Wait(0.3); Check("the picker opens", s.LanguagesOpen); Shot(Path.Combine(dir, "picker-screen.png")); s.OpenLanguages(false); Wait(0.3); Check("the picker closes", !s.LanguagesOpen && bad == null, bad); model.Speak("en");
        step = "own styles"; model.Select("fox"); model.Edit(x => x.fur = "3366FF"); model.Add(Style.Surprise()); Wait(0.6); s.Snap(Path.Combine(dir, "studio-own.png"));
        foreach (bool red in new[] { true, false }) { Model.Red = red; Still.AppIcon(Style.Builtins[1], 256).Save(Path.Combine(dir, red ? "icon-yarn.png" : "icon-parts.png")); }
        step = "every setting"; int pressed = 0; foreach (var look in new[] { "parts", "yarn" }) { s.Dress(look); for (int i = 0; i < 6; i++) { pressed += s.ClickForm(i); Wait(0.05); } } Check("every setting moves", pressed > 100 && bad == null, pressed + " " + bad); Check("the design is remembered", model.set.look == "yarn"); s.Snap(Path.Combine(dir, "studio-after.png")); Check("own styles appear", model.custom.Count == 2 && bad == null, bad);
        step = "closing"; s.Close(); Wait(0.2); Check("closes", bad == null, bad); File.WriteAllText(Path.Combine(dir, "studio.txt"), log.ToString()); return ok;
    }
    public static bool CursorTest(string dir)
    {
        Directory.CreateDirectory(dir);
        SystemPointer.Replace(true, 1, new Model().Current);
        try
        {
            foreach (var id in SystemPointer.Ids)
                using (var b = new Bitmap(96, 96)) using (var g = Graphics.FromImage(b))
                {
                    g.Clear(Color.FromArgb(0x88, 0x88, 0x88));
                    IntPtr dc = g.GetHdc(); Native.DrawIconEx(dc, 0, 0, Native.LoadCursor(IntPtr.Zero, (IntPtr)id), 96, 96, 0, IntPtr.Zero, 3); g.ReleaseHdc(dc); Native.GdiFlush();
                    b.Save(Path.Combine(dir, id + ".png"), ImageFormat.Png);
                }
        }
        finally { SystemPointer.Restore(); }
        return true;
    }
    public static bool MenuTest(string dir)
    {
        Directory.CreateDirectory(dir); Watch(Path.Combine(dir, "menutest.txt"), 90);
        var app = new System.Windows.Application { ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown };
        var model = new Model(); model.set.sounds = true;
        void Wait(double secs) { var f = new DispatcherFrame(); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(secs) }; t.Tick += (o, e) => { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
        Exception bad = null; app.DispatcherUnhandledException += (o, e) => { bad = e.Exception; e.Handled = true; };
        void Move(int x, int y)
        {
            var vs = System.Windows.Forms.Screen.PrimaryScreen.Bounds;      // no MOUSEEVENTF_VIRTUALDESK: absolute coords are relative to the primary screen
            int dx = (int)Math.Round((x - vs.Left) * 65535.0 / (vs.Width - 1)), dy = (int)Math.Round((y - vs.Top) * 65535.0 / (vs.Height - 1));
            Native.SendInput(1, new[] { new Native.MOUSEINPUT { dx = dx, dy = dy, flags = 0x8001 } }, System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.MOUSEINPUT)));
        }
        var m = new TrayMenu(model, new Overlay(model), () => { }, () => { });
        m.ShowAt(new Point(1200, 950)); Wait(0.6);
        Check("the menu opens by the pointer", m.IsLoaded && m.ActualWidth > 200 && m.ActualHeight > 150 && bad == null, m.ActualWidth + "x" + m.ActualHeight + " at " + m.Left + "," + m.Top + " " + bad);
        Check("it stays inside the screen", m.Left >= 0 && m.Top >= 0, m.Left + "," + m.Top);
        Shot(Path.Combine(dir, "menu.png"));
        var sp = m.StyleRowPoint(); Move((int)sp.X, (int)sp.Y); Wait(0.8);
        Native.GetCursorPos(out var cp);
        Check("the pointer reaches the Style row", Math.Abs(cp.x - sp.X) < 6 && Math.Abs(cp.y - sp.Y) < 6, cp.x + "," + cp.y + " want " + sp.X + "," + sp.Y + " over=" + m.RowHovered);
        Check("hovering the Style row opens the list", m.StylesOpen && m.IsVisible && bad == null, "open=" + m.StylesOpen + " vis=" + m.IsVisible + " " + bad);
        Shot(Path.Combine(dir, "menu-hover.png"));
        var lp = m.StyleListPoint(); Move((int)lp.X, (int)lp.Y); Wait(0.5);
        Check("the list stays open over the list", m.StylesOpen && m.IsVisible, "open=" + m.StylesOpen + " lp=" + lp.X + "," + lp.Y);
        Shot(Path.Combine(dir, "menu-hover-list.png"));
        Move((int)sp.X, (int)(sp.Y + 160)); Wait(0.8);
        Check("the list closes when the pointer leaves", !m.StylesOpen && m.IsVisible && bad == null, "open=" + m.StylesOpen + " " + bad);
        m.Dismiss(); Wait(0.3);
        Check("it closes without errors", bad == null && !m.IsVisible, bad);
        // near the corner of the screen, the way the tray opens it
        var m2 = new TrayMenu(model, new Overlay(model), () => { }, () => { });
        m2.ShowAt(new Point(1900, 1060)); Wait(0.6);
        var sp2 = m2.StyleRowPoint(); Move((int)sp2.X, (int)sp2.Y); Wait(0.8);
        Check("the Style list opens near the screen edge", m2.StylesOpen && m2.StyleConnected && m2.IsVisible && bad == null, "open=" + m2.StylesOpen + " win=" + m2.Left + "," + m2.Top + " sp2=" + sp2.X + "," + sp2.Y + " " + m2.StyleInfo() + " " + bad);
        Shot(Path.Combine(dir, "menu-edge-styles.png"));
        m2.Dismiss(); Wait(0.3);
        // look at what the swapped cursors are
        Directory.CreateDirectory(Path.Combine(dir, "cursors"));
        SystemPointer.Replace(true, 1);
        foreach (var id in SystemPointer.Ids)
            using (var b = new Bitmap(96, 96)) using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(0x88, 0x88, 0x88));
                IntPtr dc = g.GetHdc(); Native.DrawIconEx(dc, 0, 0, Native.LoadCursor(IntPtr.Zero, (IntPtr)id), 96, 96, 0, IntPtr.Zero, 3); g.ReleaseHdc(dc); Native.GdiFlush();
                b.Save(Path.Combine(dir, "cursors", id + ".png"), ImageFormat.Png);
            }
        SystemPointer.Restore();
        File.WriteAllText(Path.Combine(dir, "menutest.txt"), log.ToString()); return ok;
    }

}
