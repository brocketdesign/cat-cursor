using System;
using System.Runtime.InteropServices;
using System.Text;

/// Only the foreground window matters. No process names, module scans or game hooks.
static class GamePause
{
    const int EdgeTolerance = 2;
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr window, int flags);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr window, out Native.RECT rect);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr window, ref Native.POINT point);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr window, StringBuilder name, int capacity);

    /// Compare the drawable area with the entire monitor, including the taskbar.
    /// A maximized window's outer frame can extend beyond the monitor.
    internal static bool Covers(Native.RECT client, Native.RECT screen) =>
        client.l <= screen.l + EdgeTolerance && client.t <= screen.t + EdgeTolerance &&
        client.r >= screen.r - EdgeTolerance && client.b >= screen.b - EdgeTolerance;

    /// Exclude desktop surfaces and browser window families even in F11 mode.
    /// Full-monitor games need no recognizable engine, mouse lock or exclusive swap chain.
    internal static bool KeepVisible(string kind) =>
        kind.StartsWith("Chrome_WidgetWin_", StringComparison.Ordinal) ||
        kind == "MozillaWindowClass" || kind == "IEFrame" ||
        kind == "Progman" || kind == "WorkerW" || kind == "Shell_TrayWnd" ||
        kind == "Shell_SecondaryTrayWnd";

    /// The caller checks focus changes immediately and also rechecks in-place resizes.
    public static bool Matches(IntPtr window)
    {
        if (window == IntPtr.Zero || !GetClientRect(window, out var client)) return false;
        var origin = new Native.POINT();
        var monitor = new Native.MONITORINFO { size = Marshal.SizeOf(typeof(Native.MONITORINFO)) };
        if (!ClientToScreen(window, ref origin) ||
            !Native.GetMonitorInfo(MonitorFromWindow(window, 0), ref monitor)) return false;

        client.l = origin.x;
        client.t = origin.y;
        client.r += origin.x;
        client.b += origin.y;
        if (!Covers(client, monitor.all))
        {
            // Some borderless windows respect the taskbar. A framed maximized
            // window filling the work area should still show the cat.
            const int Style = -16, Caption = 0x00C00000, ThickFrame = 0x00040000;
            int style = GetWindowLong(window, Style);
            if (style == 0 || (style & (Caption | ThickFrame)) != 0 ||
                !Covers(client, monitor.work)) return false;
        }

        var name = new StringBuilder(256);
        return GetClassName(window, name, name.Capacity) > 0 && !KeepVisible(name.ToString());
    }
}
