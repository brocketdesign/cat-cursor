using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

/// Windows reports exclusive Direct3D games, but not every borderless fullscreen game.
static class Fullscreen
{
    const int RunningD3DFullScreen = 3, WindowStyle = -16, Caption = 0x00C00000, ExtendedFrameBounds = 9;
    static readonly uint OwnPid = (uint)Process.GetCurrentProcess().Id;

    public static bool Active()
    {
        var h = Native.GetForegroundWindow();
        if (h == IntPtr.Zero || h == Native.GetDesktopWindow() || h == Native.GetShellWindow() ||
            Native.IsIconic(h) || !Native.IsWindowVisible(h)) return false;
        if (Native.GetWindowThreadProcessId(h, out uint pid) == 0 || pid == OwnPid) return false;
        var name = new StringBuilder(256); Native.GetClassName(h, name, name.Capacity);
        if (IsShell(name.ToString())) return false;

        // Preserve the existing exclusive fullscreen detection.
        if (Native.SHQueryUserNotificationState(out int q) == 0 && q == RunningD3DFullScreen) return true;

        // DWM gives visible bounds, without the invisible resize borders of GetWindowRect.
        // Our process is per-monitor DPI aware, so both rectangles use physical pixels.
        if (Native.DwmGetWindowAttribute(h, ExtendedFrameBounds, out var rect, Marshal.SizeOf(typeof(Native.RECT))) != 0 &&
            !Native.GetWindowRect(h, out rect)) return false;
        var monitor = Native.MonitorFromWindow(h, 0);
        var info = new Native.MONITORINFO { size = Marshal.SizeOf(typeof(Native.MONITORINFO)) };
        if (monitor == IntPtr.Zero || !Native.GetMonitorInfo(monitor, ref info)) return false;
        return CoversMonitor(rect, info.all, Native.IsZoomed(h), (Native.GetWindowLong(h, WindowStyle) & Caption) == Caption);
    }

    public static bool IsShell(string name) => name == "Progman" || name == "WorkerW" ||
        name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd";

    public static bool CoversMonitor(Native.RECT window, Native.RECT monitor, bool maximized, bool captioned)
    {
        // A normal maximized window (especially with an auto-hidden taskbar) is not fullscreen.
        if (maximized && captioned) return false;
        return monitor.r > monitor.l && monitor.b > monitor.t &&
            window.l <= monitor.l && window.t <= monitor.t &&
            window.r >= monitor.r && window.b >= monitor.b;
    }
}
