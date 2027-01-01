using System;
using System.Collections.Concurrent;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;

/// A see-through window that always stays on top.
class Layer : NativeWindow, IDisposable
{
    Surface s;
    public Layer(bool clickable) => CreateHandle(new CreateParams { Caption = "Cat Cursor layer", Style = unchecked((int)0x80000000), ExStyle = 0x80000 | 0x8 | 0x80 | 0x08000000 | (clickable ? 0 : 0x20) });
    public Surface Canvas(int w, int h) { if (s == null || s.w != w || s.h != h) { s?.Dispose(); s = new Surface(w, h); } return s; }
    public void Present(int x, int y, double alpha)
    {
        var at = new Native.POINT { x = x, y = y }; var zero = new Native.POINT(); var size = new Native.SIZE { w = s.w, h = s.h };
        var b = new Native.BLEND { alpha = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, alpha))), format = 1 };
        Native.UpdateLayeredWindow(Handle, IntPtr.Zero, ref at, ref size, s.dc, ref zero, 0, ref b, 2);
    }
    public void Show(bool on) => Native.ShowWindow(Handle, on ? 8 : 0);
    public void HideFromCapture(bool on) => Native.SetWindowDisplayAffinity(Handle, on ? 0x11u : 0u);     // 0x11: WDA_EXCLUDEFROMCAPTURE (Windows 10 2004 and later)
    public void Raise() => Native.SetWindowPos(Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x413);        // other always-on-top windows may have covered us
    public void Dispose() { DestroyHandle(); s?.Dispose(); s = null; }
}

/// Hears clicks and scrolling anywhere on the screen. It never registers for the keyboard.
sealed class Ears : NativeWindow, IDisposable
{
    public int left, right, other, events; public double scroll;
    readonly byte[] buf = new byte[128];
    public Ears()
    {
        CreateHandle(new CreateParams { Parent = (IntPtr)(-3) });
        Native.RegisterRawInputDevices(new[] { new Native.RAWDEVICE { page = 1, usage = 2, flags = 0x100, target = Handle } }, 1, 8 + IntPtr.Size);
    }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0xFF)
        {
            int n = buf.Length, head = 8 + 2 * IntPtr.Size;
            if (Native.GetRawInputData(m.LParam, 0x10000003, buf, ref n, head) > 0 && BitConverter.ToInt32(buf, 0) == 0)
            {
                events++; int f = BitConverter.ToUInt16(buf, head + 4); short d = BitConverter.ToInt16(buf, head + 6);
                if ((f & 1) != 0) left++; if ((f & 4) != 0) right++; if ((f & 0x10) != 0) other++;
                if ((f & 0xC00) != 0) scroll += d / 120.0 * 6;
            }
        }
        base.WndProc(ref m);
    }
    public void Dispose() => DestroyHandle();
}

/// The cat on the screen. Runs on its own thread, so a busy settings window never makes it stutter.
sealed class Overlay
{
    readonly Model model; Thread thread; volatile bool stop;
    readonly ConcurrentQueue<Action> todo = new ConcurrentQueue<Action>();
    public Follower follower; public Yarn yarn;
    public Powers powers = new Powers();
    public volatile bool HasYarn;
    /// Self-test only: replaces the real mouse, and sees every finished frame.
    public Func<double, MouseSample?> script; public Func<Hearing> hearing = Reach.Now; public Action<double, Surface, Follower> watch; public Action done;
    public Exception failed;

    public Overlay(Model m) { model = m; }
    public void Start()
    {
        if (thread != null) return;
        stop = false; thread = new Thread(() => { try { Loop(); } catch (Exception e) { failed = e; SystemPointer.Restore(true); Program.Oops(e); } }) { IsBackground = true, Name = "cat" };
        thread.SetApartmentState(ApartmentState.STA); thread.Start();
    }
    public void Stop() { if (thread == null) return; stop = true; if (Thread.CurrentThread != thread) thread.Join(3000); thread = null; HasYarn = false; powers.Clear(); SystemPointer.Restore(); }
    public void ToggleYarn() => todo.Enqueue(() => { if (yarn.Present) yarn.Remove(); else { yarn.Toss(); yarn.HideFromCapture(model.set.hideShot); } });

    static bool Down(int key) => (Native.GetAsyncKeyState(key) & 0x8000) != 0;

    void Loop()
    {
        Native.timeBeginPeriod(1);
        using (var win = new Layer(false)) using (var ears = new Ears()) using (var sparkWin = new Layer(false))
        {
            yarn = new Yarn(); follower = new Follower();
            Native.GetCursorPos(out var at); double S = Native.Scale(at), before = 0, slow = 1, raise = 0, fade = 1, scripted = 0;
            var tf = new TypingFlee(); bool homing = false; double realIdle = 0; P2? lastRealP = null;
            follower.jump(new P2(at.x / S + 60, -at.y / S + 30)); win.Canvas(8, 8).Clear(); win.Present(at.x, at.y, 0); win.Show(true);
            float? volume = SystemVolume.Read(), said = null; bool busy = false, menu = false, away = false, swapped = false, deaf = false; uint lastInput = 0; string pointer = "", worn = ""; bool sparkShowing = false, hidden = false;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!stop)
            {
                while (Native.PeekMessage(out var msg, IntPtr.Zero, 0, 0, 1)) { Native.TranslateMessage(ref msg); Native.DispatchMessage(ref msg); }
                while (todo.TryDequeue(out var job)) job();
                double now = clock.Elapsed.TotalSeconds, dt = Math.Max(0.001, Math.Min(0.05, now - before)); before = now; slow += dt; raise += dt;
                if (Native.GetCursorPos(out var spot)) at = spot;       // refused on the permission screen: stay where we were
                var ci = new Native.CURSORINFO { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.CURSORINFO)) }; bool known = Native.GetCursorInfo(ref ci);

                if (slow > 0.2)     // things that only need checking a few times a second
                {
                    slow = 0; swapped = Native.GetSystemMetrics(23) != 0;
                    double s2 = Native.Scale(at); if (s2 != S) { follower.jump(new P2(follower.pos.x * S / s2, follower.pos.y * S / s2)); S = s2; }     // moved to a screen with another zoom level
                    var v = SystemVolume.Read(); if (v is float a && volume is float b && Math.Abs(a - b) > 0.004f) said = a; volume = v;
                    busy = known && (ci.cursor == SystemPointer.Starting || ci.cursor == SystemPointer.Wait);
                    var gt = new Native.GUITHREAD { size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Native.GUITHREAD)) };
                    menu = Native.GetGUIThreadInfo(0, ref gt) && (gt.flags & 0x14) != 0;
                    away = script == null && Native.SHQueryUserNotificationState(out int q) == 0 && (q == 2 || q == 3);       // a full-screen app (2) or a 3D game (3)
                    var hears = script == null ? hearing() : Hearing.all; deaf = hears != Hearing.all; away |= hears == Hearing.elsewhere;
                    if (hidden != model.set.hideShot) { hidden = model.set.hideShot; win.HideFromCapture(hidden); sparkWin.HideFromCapture(hidden); yarn.HideFromCapture(hidden); }
                    if (!away) { win.Raise(); if (sparkShowing) sparkWin.Raise(); }     // the taskbar comes forward whenever it is used
                }
                // Something was typed if Windows saw input and the mouse did nothing. No key is ever read.
                // Windows hides clicks in administrator programs from us, so there the guess would be wrong.
                var li = new Native.LASTINPUT { size = 8 }; Native.GetLastInputInfo(ref li); bool typed = li.time != lastInput && ears.events == 0; lastInput = li.time;
                MouseSample m;
                if (script != null) { scripted += dt; if (!(script(scripted) is MouseSample x)) { done?.Invoke(); return; } m = x; }
                else
                {
                    m = new MouseSample { p = new P2(at.x / S, -at.y / S), left = Down(swapped ? 2 : 1), right = Down(swapped ? 1 : 2), other = Down(4), leftClicks = swapped ? ears.right : ears.left, rightClicks = swapped ? ears.left : ears.right, otherClicks = ears.other, scroll = ears.scroll, volume = said, busy = busy, small = menu, typed = typed };
                    said = null;
                }
                // Real pointer idle: while typing the follower is fed a lure, so make our own tally.
                bool touched = m.leftClicks + m.rightClicks + m.otherClicks > 0 || m.scroll != 0 || (lastRealP is P2 lp0 && M.hypot(m.p.x - lp0.x, m.p.y - lp0.y) > 0.5);
                if (touched) realIdle = 0; else realIdle += dt;
                lastRealP = m.p;
                bool wasTyping = tf.typing;
                tf.Step(dt, typed, realIdle < 0.05, deaf, model.set.hideTyping, realIdle);
                if (wasTyping && !tf.typing) homing = true;                 // typing stopped: walk back instead of dashing
                if (tf.typing || M.hypot(m.p.x - follower.pos.x, m.p.y - follower.pos.y) < 45) homing = false;   // only once it has actually caught up (moving the mouse must not cancel the walk home)
                follower.capSpeed = homing ? 300 : 0;
                ears.left = ears.right = ears.other = ears.events = 0; ears.scroll = 0;

                double k = model.set.size / 100; follower.size = k; follower.allowSleep = model.set.naps; follower.toy = Toys.Read(model.set.toy);
                var was = follower.pos;
                // Typing: run off to a random side first and fade out on the way, instead of fading in place.
                var feed = m;
                if (tf.typing)
                {
                    if (tf.fleeing) feed.p = new P2(follower.pos.x + tf.dir * 60, follower.pos.y);
                    else { var g0 = Rig.ProjectGround((float)Math.Cos(follower.anim.heading) * 33, (float)Math.Sin(follower.anim.heading) * 33); feed.p = new P2(follower.pos.x + g0.x * k, follower.pos.y + g0.y * k - 1); }   // gone: stand still where it fled
                }
                follower.step(dt, feed);
                if (script == null && follower.cue is Act cue) model.Sound(cue);

                // The arrow becomes the dot. Asked again now and then, because Windows reloads its pointers when the theme changes.
                string want = script != null || !model.set.hidePointer || away ? "own" : (model.set.showDot && !tf.typing ? "dot" : "none") + S;
                var coat = model.Current; string wear = coat.fur + "|" + coat.outline;
                if (want != pointer || wear != worn || raise > 2) { if (want == "own") SystemPointer.Restore(); else SystemPointer.Replace(want.StartsWith("dot"), S, coat); pointer = want; worn = wear; }
                if (raise > 2) raise = 0;

                if (tf.fleeing) { if (tf.fleeT > 0.15) fade += (0 - fade) * (1 - Math.Exp(-4.5 * dt)); }
                else fade += ((tf.typing || away ? 0 : 1) - fade) * (1 - Math.Exp(-10 * dt));
                tf.FadeDone(fade);
                double z = S * k * follower.shrink, x0 = follower.pos.x * S - Rig.OriginX * z, y0 = -follower.pos.y * S + Rig.OriginY * z;
                int left = (int)Math.Floor(x0), bottom = (int)Math.Ceiling(y0), w = (int)Math.Ceiling(Rig.CanvasW * z) + 1, h = (int)Math.Ceiling(Rig.CanvasH * z) + 1;
                if (fade > 0.01 || script != null)
                {
                    var c = win.Canvas(w, h); Still.Live(c, follower.anim, model.Current, (float)z, (float)((left - x0) / z), (float)((y0 - bottom) / z));
                    win.Present(left, bottom - h, fade * model.set.opacity); watch?.Invoke(scripted, c, follower);
                }
                else win.Present(left, bottom - h, 0);
                // The hero's power trail, drawn on its own see-through layer around the sparks.
                {
                    var heroStyle = model.Current; var hero = heroStyle.animal == Animal.picture ? Power.none : heroStyle.power;
                    if (hero != Power.none || !powers.Empty)
                    {
                        double hd = follower.anim.heading, palpha = fade * model.set.opacity;
                        var paw = new P2(follower.pos.x + Math.Cos(hd) * 33 * k, follower.pos.y + Math.Sin(hd) * 33 * 0.42 * k);
                        powers.Step(dt, hero, heroStyle, follower.pos, k, follower.anim.act, follower.cue, paw, 0, 0, palpha < 0.5);
                        var sparks = powers.Empty ? null : powers.Sparks(heroStyle, k);
                        if (sparks != null && sparks.Count > 0)
                        {
                            double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
                            foreach (var sp in sparks)
                            {
                                double rr = Math.Max(sp.shape.x, sp.shape.y), pad = sp.shape.z == 0 ? rr * 4 + 3 : rr * 1.5 + 2;
                                minX = Math.Min(minX, Math.Min(sp.ab.x, sp.ab.z) - pad); maxX = Math.Max(maxX, Math.Max(sp.ab.x, sp.ab.z) + pad);
                                minY = Math.Min(minY, Math.Min(sp.ab.y, sp.ab.w) - pad); maxY = Math.Max(maxY, Math.Max(sp.ab.y, sp.ab.w) + pad);
                            }
                            int sl = (int)Math.Floor(minX * S), st0 = (int)Math.Floor(-maxY * S), sr = (int)Math.Ceiling(maxX * S), sb = (int)Math.Ceiling(-minY * S);
                            int sw = Math.Max(128, ((Math.Max(1, sr - sl)) + 127) / 128 * 128), sh = Math.Max(128, ((Math.Max(1, sb - st0)) + 127) / 128 * 128);
                            var sc = sparkWin.Canvas(sw, sh);
                            Renderer.Shared.DrawSparks(sc, sparks, (float)(sl / S), (float)(-(st0 + sh) / S), (float)(sw / S), (float)(sh / S));
                            if (!sparkShowing) { sparkWin.Show(true); sparkShowing = true; }
                            sparkWin.Present(sl, st0, palpha);
                        }
                        else if (sparkShowing) { sparkWin.Show(false); sparkShowing = false; }
                    }
                    else if (sparkShowing) { sparkWin.Show(false); sparkShowing = false; }
                }
                yarn.Step(dt, at, m.left, fade * model.set.opacity); HasYarn = yarn.Present;

                // Napping costs next to nothing: drop the frame rate when little is happening.
                bool quiet = follower.idle > 1.5 && M.hypot(follower.pos.x - was.x, follower.pos.y - was.y) < 0.05 && !yarn.Moving && follower.anim.act != Act.play;
                if (script != null) Thread.Sleep(8);
                else if (follower.anim.act == Act.sleep && follower.idle > 45 || fade < 0.01) Thread.Sleep(55);
                else if (quiet) Thread.Sleep(26);
                else if (Native.DwmFlush() != 0) Thread.Sleep(15);
            }
            yarn.Remove();
        }
    }
}

/// A ball of yarn that lives on the screen. Drag it, throw it, or let the cat bump into it. Screen pixels, y down.
sealed class Yarn
{
    sealed class Ball : Layer
    {
        public Action grab, away; public Ball() : base(true) { }
        protected override void WndProc(ref Message m) { if (m.Msg == 0x201) grab(); else if (m.Msg == 0x204) { away(); return; } base.WndProc(ref m); }
    }
    Ball win; double x, y, vx, vy, spin, lx, ly, S = 1; bool grabbed, gone, red, showing; double alpha = 1;
    const double R = 17;
    public bool Present => win != null;
    public bool Moving => win != null && (grabbed || M.hypot(vx, vy) > 3);

    public void Toss()
    {
        Native.GetCursorPos(out var p); S = Native.Scale(p); gone = false;
        if (win == null) win = new Ball { grab = () => { grabbed = true; vx = vy = 0; }, away = () => gone = true };
        x = lx = p.x; y = ly = p.y; vx = M.random(380, 620) * (M.random(0, 1) < 0.5 ? 1 : -1) * S; vy = M.random(-300, 300) * S;
        Paint(); win.Show(true); showing = true; win.Raise();
    }
    public void Remove() { win?.Dispose(); win = null; grabbed = false; showing = false; }
    public void HideFromCapture(bool on) => win?.HideFromCapture(on);

    public void Step(double dt, Native.POINT p, bool held, double alpha)
    {
        if (win == null) return;
        if (gone) { Remove(); return; }
        if (alpha != this.alpha) { this.alpha = alpha; Paint(); }
        bool on = alpha > 0.01;
        if (on != showing) { win.Show(on); showing = on; }     // faded out with the cat: also gone from the screen and from the mouse
        double px = (p.x - lx) / dt, py = (p.y - ly) / dt, r = R * S; lx = p.x; ly = p.y; bool was = Moving;
        if (grabbed)
        {
            if (held) { vx += (px - vx) * 0.35; vy += (py - vy) * 0.35; spin += (p.x - x) / r; x = p.x; y = p.y; }
            else { grabbed = false; double s = M.hypot(vx, vy), top = 1600 * S; if (s > top) { vx *= top / s; vy *= top / s; } }
        }
        else
        {
            double ox = x - p.x, oy = y - p.y, d = M.hypot(ox, oy), sp = M.hypot(px, py);
            if (!held && d < r + 4 && sp > 420 * S) { double n = Math.Max(d, 1), push = Math.Min(700 * S, sp * 0.45); vx = ox / n * push * 0.4 + px / sp * push; vy = oy / n * push * 0.4 + py / sp * push; }
            x += vx * dt; y += vy * dt; spin += vx * dt / r; double f = Math.Exp(-1.5 * dt); vx *= f; vy *= f;
            if (M.hypot(vx, vy) < 3) vx = vy = 0;
            var i = new Native.MONITORINFO { size = 40 }; Native.GetMonitorInfo(Native.MonitorFromPoint(new Native.POINT { x = (int)x, y = (int)y }, 2), ref i); var b = i.work;
            if (x < b.l + r) { x = b.l + r; vx = Math.Abs(vx) * 0.7; } if (x > b.r - r) { x = b.r - r; vx = -Math.Abs(vx) * 0.7; }
            if (y < b.t + r) { y = b.t + r; vy = Math.Abs(vy) * 0.7; } if (y > b.b - r) { y = b.b - r; vy = -Math.Abs(vy) * 0.7; }
        }
        if (Moving || was || red != Model.Red) Paint();
    }
    void Paint()
    {
        red = Model.Red; int n = (int)(64 * S); var c = win.Canvas(n, n); c.Clear();
        using (var g = Graphics.FromImage(c.bmp)) using (var gold = new SolidBrush(Style.Rgb(red ? "C23A54" : "E5B437"))) using (var ground = new SolidBrush(Color.FromArgb(36, 0, 0, 0)))
        using (var white = new Pen(Color.White, 4.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var thread = new Pen(gold, 2) { StartCap = LineCap.Round, EndCap = LineCap.Round }) using (var dark = new Pen(Style.Rgb(red ? "8E2239" : "B98A1E"), 1.1f)) using (var clip = new GraphicsPath())
        {
            Effects.Setup(g, n, (float)S); const float r = 16;
            g.FillEllipse(ground, 20, 11, 34, 11);
            g.DrawBezier(white, 38, 18, 48, 8, 52, 22, 61, 15); g.FillEllipse(Brushes.White, 32 - r - 1.8f, 32 - r - 1.8f, 2 * r + 3.6f, 2 * r + 3.6f); g.DrawBezier(thread, 38, 18, 48, 8, 52, 22, 61, 15);
            g.FillEllipse(gold, 32 - r, 32 - r, 2 * r, 2 * r);
            clip.AddEllipse(32 - r + 0.4f, 32 - r + 0.4f, 2 * r - 0.8f, 2 * r - 0.8f); g.SetClip(clip);
            foreach (var (turn, lines) in new[] { (0.5, 5), (-1.0, 4), (2.2, 4) })
            {
                var st = g.Save(); g.TranslateTransform(32, 32); g.RotateTransform((float)((turn - spin) * 57.29578));
                for (int i = 0; i < lines; i++) { float q = 3 + i * 3.2f; g.DrawBezier(dark, -r, q - 5, -r / 3, q + 3, r * 0.23f, q + 3.7f, r * 0.7f, q - 3); }
                g.Restore(st);
            }
        }
        win.Present((int)(x - n / 2.0), (int)(y - n / 2.0), alpha);
    }
}
