using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using D = System.Drawing;

static class Native
{
    [StructLayout(LayoutKind.Sequential)] public struct BITMAPINFO { public int size, w, h; public short planes, bpp; public int compression, image, xppm, yppm, used, important, color; }
    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int w, h; }
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int l, t, r, b; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLEND { public byte op, flags, alpha, format; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public IntPtr hwnd; public uint message; public IntPtr w, l; public uint time; public POINT p; public uint extra; }
    [StructLayout(LayoutKind.Sequential)] public struct CURSORINFO { public int size, flags; public IntPtr cursor; public POINT p; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWDEVICE { public ushort page, usage; public int flags; public IntPtr target; }
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUT { public int size; public uint time; }
    [StructLayout(LayoutKind.Sequential)] public struct GUITHREAD { public int size, flags; public IntPtr active, focus, capture, menuOwner, moveSize, caret; public RECT rc; }
    [StructLayout(LayoutKind.Sequential)] public struct ICONINFO { public bool icon; public int x, y; public IntPtr mask, color; }
    [StructLayout(LayoutKind.Sequential)] public struct MOUSEINPUT { public IntPtr type; public int dx, dy, data, flags, time; public IntPtr extra; }
    [StructLayout(LayoutKind.Sequential)] public struct MONITORINFO { public int size; public RECT all, work; public int flags; }

    [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFO bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] public static extern bool GdiFlush();
    [DllImport("gdi32.dll")] public static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bpp, byte[] bits);

    [DllImport("user32.dll", SetLastError = true)] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr screen, ref POINT at, ref SIZE size, IntPtr src, ref POINT from, int key, ref BLEND b, int flags);
    [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int ht, int flags);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SetWindowDisplayAffinity(IntPtr h, uint affinity);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool GetWindowDisplayAffinity(IntPtr h, out uint affinity);
    [DllImport("user32.dll")] public static extern bool PeekMessage(out MSG m, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32.dll")] public static extern bool TranslateMessage(ref MSG m);
    [DllImport("user32.dll")] public static extern IntPtr DispatchMessage(ref MSG m);
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT p);
    [DllImport("user32.dll")] public static extern bool GetCursorInfo(ref CURSORINFO c);
    [DllImport("user32.dll")] public static extern IntPtr LoadCursor(IntPtr inst, IntPtr name);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SetSystemCursor(IntPtr cursor, uint id);
    [DllImport("user32.dll")] public static extern IntPtr CreateIconIndirect(ref ICONINFO i);
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr i);
    [DllImport("user32.dll")] public static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr icon, int w, int h, int step, IntPtr brush, int flags);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool SystemParametersInfo(uint a, uint b, IntPtr c, uint d);
    [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int k);
    [DllImport("user32.dll")] public static extern int GetSystemMetrics(int i);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterRawInputDevices(RAWDEVICE[] d, int n, int size);
    [DllImport("user32.dll")] public static extern int GetRawInputData(IntPtr h, int cmd, byte[] data, ref int size, int header);
    [DllImport("user32.dll")] public static extern bool GetLastInputInfo(ref LASTINPUT l);
    [DllImport("user32.dll")] public static extern bool GetGUIThreadInfo(uint thread, ref GUITHREAD g);
    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")] public static extern IntPtr OpenInputDesktop(int flags, bool inherit, uint access);
    [DllImport("user32.dll")] public static extern bool CloseDesktop(IntPtr d);
    [DllImport("kernel32.dll")] public static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
    [DllImport("kernel32.dll")] public static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll")] public static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll")] public static extern bool GetTokenInformation(IntPtr token, int what, out int value, int size, out int used);
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromPoint(POINT p, int flags);
    [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr m, ref MONITORINFO i);
    [DllImport("user32.dll", SetLastError = true)] public static extern bool RegisterHotKey(IntPtr h, int id, int mods, int key);
    [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
    [DllImport("user32.dll", SetLastError = true)] public static extern int SendInput(int n, MOUSEINPUT[] i, int size);
    [DllImport("shcore.dll")] public static extern int GetDpiForMonitor(IntPtr m, int type, out uint x, out uint y);
    [DllImport("dwmapi.dll")] public static extern int DwmFlush();
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
    [DllImport("winmm.dll")] public static extern uint timeBeginPeriod(uint ms);

    public static double Scale(POINT p) => GetDpiForMonitor(MonitorFromPoint(p, 2), 0, out var x, out _) == 0 && x > 0 ? x / 96.0 : 1;
}

/// How much of the mouse Windows lets us hear right now.
enum Hearing { all, administrator, elsewhere }     // elsewhere: the permission, lock or sign-in screen
static class Reach
{
    static readonly bool weAreAdministrator = Administrator(Native.GetCurrentProcess()), uiAccess = UIAccess(Native.GetCurrentProcess()); static uint lastPid; static bool lastAnswer;
    public static Hearing Now()
    {
        var d = Native.OpenInputDesktop(0, false, 1); if (d == IntPtr.Zero) return Hearing.elsewhere; Native.CloseDesktop(d);
        if (weAreAdministrator || uiAccess) return Hearing.all;      // UIAccess reads input for every integrity level, elevated apps included
        Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint pid); if (pid == 0) return Hearing.all;
        if (pid != lastPid)
        {
            var p = Native.OpenProcess(0x1000, false, pid); lastAnswer = p == IntPtr.Zero || Administrator(p); lastPid = pid;
            if (p != IntPtr.Zero) Native.CloseHandle(p);
        }
        return lastAnswer ? Hearing.administrator : Hearing.all;
    }
    /// Being refused an answer also means the program stands above us.
    static bool Administrator(IntPtr process)
    {
        if (!Native.OpenProcessToken(process, 8, out var t)) return true;
        try { return !Native.GetTokenInformation(t, 20, out int on, 4, out _) || on != 0; } finally { Native.CloseHandle(t); }
    }
    /// A signed, installed (Program Files) UIAccess binary gets this from Windows even when it is not elevated.
    static bool UIAccess(IntPtr process)
    {
        if (!Native.OpenProcessToken(process, 8, out var t)) return false;
        try { return Native.GetTokenInformation(t, 26, out int on, 4, out _) && on != 0; } finally { Native.CloseHandle(t); }
    }
}

/// Swaps every Windows cursor for a cat-coloured one. The arrow is the dot the cat runs to; the
/// others keep their shape (text beam, a paw for the hand, resize arrows, hourglass, crosshair...)
/// drawn dark with a white rim, like the dot.
/// so the pointer still says what it is standing on.
static class SystemPointer
{
    // every OCR_* cursor: normal, ibeam, wait, cross, up, size, icon, sizenwse, sizenesw, sizewe, sizens, sizeall, no, hand, appstarting, help, pin, person
    public static readonly uint[] Ids = { 32512, 32513, 32514, 32515, 32516, 32640, 32641, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651, 32671, 32672 };
    public static readonly IntPtr Arrow = Native.LoadCursor(IntPtr.Zero, (IntPtr)32512), Starting = Native.LoadCursor(IntPtr.Zero, (IntPtr)32650), Wait = Native.LoadCursor(IntPtr.Zero, (IntPtr)32514);
    static readonly object gate = new object(); static bool changed;
    static readonly D.Color Dark = D.Color.FromArgb(64, 64, 64);
    // The cat's own coat: fur fills the shape, its outline is the rim (same colours the sprite is drawn with).
    static D.Color ink = Dark, rim = D.Color.White;

    public static void Replace(bool dot, double scale, Style look = null)
    {
        lock (gate)
        {
            ink = look != null ? Style.Rgb(look.fur) : Dark;
            rim = look != null ? Style.Rgb(look.outline) : D.Color.White;
            foreach (var id in Ids) { var c = Make(id, dot, scale); if (c != IntPtr.Zero && !Native.SetSystemCursor(c, id)) Native.DestroyIcon(c); }    // Windows takes over the cursor it is given
            changed = true;
        }
    }
    public static void Restore(bool force = false) { lock (gate) { if (!changed && !force) return; Native.SystemParametersInfo(0x57, 0, IntPtr.Zero, 0); changed = false; } }   // reload the user's own set

    static IntPtr Make(uint id, bool dot, double scale)
    {
        int n = Math.Max(32, Native.GetSystemMetrics(13));
        using (var s = new Surface(n, n))
        {
            s.Clear();
            if (dot) using (var g = D.Graphics.FromImage(s.bmp)) Draw(id, g, n, (float)scale);
            var pixels = new byte[n * n * 4]; Marshal.Copy(s.bits, pixels, 0, pixels.Length);
            int row = (n + 15) / 16 * 2; var mask = new byte[row * n]; for (int i = 0; i < mask.Length; i++) mask[i] = 255;
            var info = new Native.ICONINFO { x = n / 2, y = n / 2, mask = Native.CreateBitmap(n, n, 1, 1, mask), color = Native.CreateBitmap(n, n, 1, 32, pixels) };
            var c = Native.CreateIconIndirect(ref info); Native.DeleteObject(info.mask); Native.DeleteObject(info.color); return c;
        }
    }

    static void Dot(D.Graphics g, int n, float scale)
    {
        float r = 4.5f * scale, m = n / 2f;
        using (var wb = new D.SolidBrush(rim)) g.FillEllipse(wb, m - r, m - r, 2 * r, 2 * r);
        float q = r - 1.25f * scale;
        using (var b = new D.SolidBrush(ink)) g.FillEllipse(b, m - q, m - q, 2 * q, 2 * q);
    }

    static void Draw(uint id, D.Graphics g, int n, float scale)
    {
        g.SmoothingMode = D.Drawing2D.SmoothingMode.AntiAlias;
        float u = n / 32f;
        var parts = new List<D.Drawing2D.GraphicsPath>();     // solid silhouettes; the white rim is put around the union
        D.PointF[] P(params float[] a) { var p = new D.PointF[a.Length / 2]; for (int i = 0; i < p.Length; i++) p[i] = new D.PointF(a[2 * i] * u, a[2 * i + 1] * u); return p; }
        void Poly(params float[] a) { var p = new D.Drawing2D.GraphicsPath(); p.AddPolygon(P(a)); parts.Add(p); }
        void Rect(float x, float y, float w, float h) { var p = new D.Drawing2D.GraphicsPath(); p.AddRectangle(new D.RectangleF(x * u, y * u, w * u, h * u)); parts.Add(p); }
        void Disc(float cx, float cy, float rx, float ry) { var p = new D.Drawing2D.GraphicsPath(); p.AddEllipse((cx - rx) * u, (cy - ry) * u, 2 * rx * u, 2 * ry * u); parts.Add(p); }
        void Arrow(float deg)
        {
            var p = new D.Drawing2D.GraphicsPath();
            p.AddPolygon(P(5.5f, 16, 11, 10.3f, 11, 14.4f, 21, 14.4f, 21, 10.3f, 26.5f, 16, 21, 21.7f, 21, 17.6f, 11, 17.6f, 11, 21.7f));
            if (deg != 0) using (var m = new D.Drawing2D.Matrix()) { m.RotateAt(deg, new D.PointF(16 * u, 16 * u)); p.Transform(m); }
            parts.Add(p);
        }
        void TurnLast(float deg) { int i = parts.Count - 1; using (var m = new D.Drawing2D.Matrix()) { m.RotateAt(deg, new D.PointF(16 * u, 16 * u)); parts[i].Transform(m); } }
        void MoveArm(float deg)
        {
            var p = new D.Drawing2D.GraphicsPath();
            p.AddPolygon(P(16, 3.9f, 18.1f, 9.8f, 16.7f, 9.8f, 16.7f, 11.2f, 15.3f, 11.2f, 15.3f, 9.8f, 13.9f, 9.8f));
            if (deg != 0) using (var m = new D.Drawing2D.Matrix()) { m.RotateAt(deg, new D.PointF(16 * u, 16 * u)); p.Transform(m); }
            parts.Add(p);
        }
        bool dot = false;

        switch (id)
        {
            case 32513:   // text beam
                Rect(12.5f, 6.6f, 7, 1.8f); Rect(12.5f, 23.6f, 7, 1.8f); Rect(15.1f, 7.5f, 1.8f, 17); break;
            case 32514:   // busy: hourglass
                Poly(11.7f, 6.8f, 20.3f, 6.8f, 16, 16); Poly(11.7f, 25.2f, 20.3f, 25.2f, 16, 16); break;
            case 32515:   // crosshair
                Rect(7, 15.2f, 18, 1.6f); Rect(15.2f, 7, 1.6f, 18); break;
            case 32516:   // up arrow
                Poly(16, 4.5f, 21.2f, 13.5f, 17.3f, 13.5f, 17.3f, 27, 14.7f, 27, 14.7f, 13.5f, 10.8f, 13.5f); break;
            case 32642:   // NW-SE resize
                Arrow(45); break;
            case 32643:   // NE-SW resize
                Arrow(-45); break;
            case 32644:   // left-right resize
                Arrow(0); break;
            case 32645:   // up-down resize
                Arrow(90); break;
            case 32646:   // move: four arrows, open in the middle
                MoveArm(0); MoveArm(90); MoveArm(180); MoveArm(270); break;
            case 32648:   // not allowed
                {
                    var ring = new D.Drawing2D.GraphicsPath(D.Drawing2D.FillMode.Alternate);
                    ring.AddEllipse(8f * u, 8f * u, 16f * u, 16f * u); ring.AddEllipse(10.2f * u, 10.2f * u, 11.6f * u, 11.6f * u);
                    parts.Add(ring);
                    Rect(9.8f, 15.25f, 12.4f, 1.5f); TurnLast(45);
                    break;
                }
            case 32649:   // hand -> a paw
                Disc(8.4f, 12.6f, 1.3f, 1.3f); Disc(13.2f, 8.6f, 1.4f, 1.4f); Disc(18.8f, 8.6f, 1.4f, 1.4f); Disc(23.6f, 12.6f, 1.3f, 1.3f);
                Disc(16, 21.5f, 4.4f, 3.5f); break;
            case 32650:   // working in background: dot + small hourglass
                dot = true; Poly(22.4f, 4.6f, 27.6f, 4.6f, 25, 9.2f); Poly(22.4f, 14f, 27.6f, 14f, 25, 9.2f); break;
            case 32651:   // help: dot + question mark
                dot = true;
                using (var gp = new D.Drawing2D.GraphicsPath()) using (var fam = new D.FontFamily("Segoe UI"))
                {
                    gp.AddString("?", fam, (int)D.FontStyle.Regular, 14f * u, new D.PointF(21.8f * u, -0.2f * u), D.StringFormat.GenericTypographic);
                    parts.Add((D.Drawing2D.GraphicsPath)gp.Clone());
                }
                break;
            case 32671:   // location: a pin
                Disc(16, 11.4f, 4.5f, 4.5f); Poly(14, 15.2f, 18, 15.2f, 16, 27); break;
            case 32672:   // person
                {
                    Disc(16, 10.2f, 3.6f, 3.6f);
                    var bp = new D.Drawing2D.GraphicsPath(); bp.AddArc(9.25f * u, 17.8f * u, 13.5f * u, 12.5f * u, 180, 180); bp.CloseFigure(); parts.Add(bp);
                    break;
                }
            default:      // arrow (and anything unknown): the dot
                dot = true; break;
        }

        if (dot) Dot(g, n, scale);
        if (parts.Count > 0)
        {
            // White first over every part (fill + a pen for the rim), dark on top: the rim stays outside only.
            // Both pens use round joins so the corners of the shapes are rounded.
            float round = 1.4f * u;
            using (var wb = new D.SolidBrush(rim)) using (var wp = new D.Pen(rim, 2.5f * u + round) { LineJoin = D.Drawing2D.LineJoin.Round })
                foreach (var p in parts) { g.FillPath(wb, p); g.DrawPath(wp, p); }
            using (var db = new D.SolidBrush(ink)) using (var dp = new D.Pen(ink, round) { LineJoin = D.Drawing2D.LineJoin.Round })
                foreach (var p in parts) { g.FillPath(db, p); g.DrawPath(dp, p); }
            foreach (var p in parts) p.Dispose();
        }
    }

    /// What the arrow looks like right now, as a number. For the tests.
    public static unsafe long Fingerprint()
    {
        using (var s = new Surface(64, 64))
        {
            s.Clear(); Native.DrawIconEx(s.dc, 0, 0, Native.LoadCursor(IntPtr.Zero, (IntPtr)32512), 64, 64, 0, IntPtr.Zero, 3); Native.GdiFlush();
            long h = 17; var p = (uint*)s.bits; for (int i = 0; i < 64 * 64; i++) h = h * 31 + p[i]; return h;
        }
    }
}

static class SystemVolume
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IEnumerator { [PreserveSig] int EnumAudioEndpoints(int flow, int mask, out IntPtr list); [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IDevice d); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevice { [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr n); [PreserveSig] int UnregisterControlChangeNotify(IntPtr n); [PreserveSig] int GetChannelCount(out int n);
        [PreserveSig] int SetMasterVolumeLevel(float db, IntPtr ctx); [PreserveSig] int SetMasterVolumeLevelScalar(float v, IntPtr ctx); [PreserveSig] int GetMasterVolumeLevel(out float db); [PreserveSig] int GetMasterVolumeLevelScalar(out float v);
        [PreserveSig] int SetChannelVolumeLevel(int c, float db, IntPtr ctx); [PreserveSig] int SetChannelVolumeLevelScalar(int c, float v, IntPtr ctx); [PreserveSig] int GetChannelVolumeLevel(int c, out float db); [PreserveSig] int GetChannelVolumeLevelScalar(int c, out float v);
        [PreserveSig] int SetMute(bool m, IntPtr ctx); [PreserveSig] int GetMute(out bool m);
    }
    static IEnumerator all;
    public static float? Read()
    {
        try
        {
            all = all ?? (IEnumerator)new Enumerator();
            if (all.GetDefaultAudioEndpoint(0, 1, out var d) != 0) return null;      // no speakers
            var iid = typeof(IVolume).GUID; int hr = d.Activate(ref iid, 23, IntPtr.Zero, out var o); Marshal.ReleaseComObject(d);
            if (hr != 0) return null;
            var v = (IVolume)o; v.GetMute(out var mute); v.GetMasterVolumeLevelScalar(out var x); Marshal.ReleaseComObject(o); return mute ? 0 : x;
        }
        catch (COMException) { all = null; return null; }
    }
}
