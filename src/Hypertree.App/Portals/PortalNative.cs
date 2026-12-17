using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Hypertree.Portals;

namespace Hypertree.App.Portals;

/// <summary>
/// The Win32 reads a portal needs about its <i>source</i> window: whether it's still there, minimised, who
/// owns it, what it's called, and where its content sits inside its frame. All best-effort — a window can
/// vanish between any two calls, so each read degrades to a harmless default rather than throwing.
/// Physical pixels throughout (the app is per-monitor-v2 DPI aware).
/// </summary>
internal static class PortalNative
{
    // The window class every Chromium-based app (Chrome, Edge, Electron apps such as VS Code and Teams) uses
    // for its top-level windows. These pause drawing while hidden on another desktop — see the browser tip.
    private const string ChromiumWindowClass = "Chrome_WidgetWin_1";

    // Desktop furniture that must never become a portal source.
    private static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
    };

    /// <summary>The top-level window that owns the foreground, or 0.</summary>
    public static nint ForegroundTopLevel()
    {
        nint fg = GetForegroundWindow();
        return fg == 0 ? 0 : GetAncestor(fg, GA_ROOT);
    }

    /// <summary>The raw foreground window (may be a menu or dialog of an app), or 0.</summary>
    public static nint Foreground() => GetForegroundWindow();

    public static bool IsAlive(nint hwnd) => hwnd != 0 && IsWindow(hwnd);

    public static bool IsMinimised(nint hwnd) => hwnd != 0 && IsIconic(hwnd);

    /// <summary>Un-minimise without activating (and without pulling it off its desktop).</summary>
    public static void RestoreWithoutFocus(nint hwnd)
    {
        if (hwnd != 0) ShowWindow(hwnd, SW_SHOWNOACTIVATE);
    }

    /// <summary>Whether <paramref name="hwnd"/> is a visible, top-level window of another process that a
    /// portal can show — not the desktop or taskbar, and never one of Hypertree's own windows.</summary>
    public static bool CanPortal(nint hwnd)
        => IsAlive(hwnd) && IsWindowVisible(hwnd) && GetAncestor(hwnd, GA_ROOT) == hwnd
           && ProcessIdOf(hwnd) != (uint)Environment.ProcessId && !ShellClasses.Contains(ClassOf(hwnd));

    public static bool IsChromium(nint hwnd) => ClassOf(hwnd) == ChromiumWindowClass;

    public static string TitleOf(nint hwnd)
    {
        var sb = new StringBuilder(256);
        return GetWindowText(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    public static string ClassOf(nint hwnd)
    {
        var sb = new StringBuilder(256);
        return GetClassName(hwnd, sb, sb.Capacity) > 0 ? sb.ToString() : "";
    }

    public static uint ProcessIdOf(nint hwnd)
    {
        GetWindowThreadProcessId(hwnd, out uint pid);
        return pid;
    }

    public static string ProcessNameOf(nint hwnd)
    {
        try
        {
            using var p = Process.GetProcessById((int)ProcessIdOf(hwnd));
            return p.ProcessName;
        }
        catch { return ""; }
    }

    /// <summary>The window's visible frame on screen (no invisible resize borders), or null.</summary>
    public static PxRect? FrameBounds(nint hwnd)
    {
        if (!IsAlive(hwnd) || DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT f, Marshal.SizeOf<RECT>()) != 0)
            return null;
        var r = new PxRect(f.Left, f.Top, f.Right - f.Left, f.Bottom - f.Top);
        return r.IsEmpty ? null : r;
    }

    /// <summary>The window's visible frame size (what a DWM thumbnail of it measures), or (0, 0).</summary>
    public static (int Width, int Height) FrameSize(nint hwnd)
    {
        if (!IsAlive(hwnd) || DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT f, Marshal.SizeOf<RECT>()) != 0)
            return (0, 0);
        return (f.Right - f.Left, f.Bottom - f.Top);
    }

    /// <summary>
    /// Where the window's client area (its content, without title bar and borders) sits within its visible
    /// frame — the same space a portal crop uses, since the DWM thumbnail measures from the visible frame.
    /// Null if it can't be read. For apps that draw their own title bar the client area is the whole window.
    /// </summary>
    public static PxRect? ContentArea(nint hwnd)
    {
        if (!IsAlive(hwnd) || !GetClientRect(hwnd, out RECT client)) return null;
        var origin = new POINT();
        if (!ClientToScreen(hwnd, ref origin)) return null;
        if (DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT frame, Marshal.SizeOf<RECT>()) != 0) return null;
        var area = new PxRect(origin.X - frame.Left, origin.Y - frame.Top, client.Right - client.Left, client.Bottom - client.Top);
        return area.IsEmpty ? null : area;
    }

    private const uint GA_ROOT = 2;
    private const int SW_SHOWNOACTIVATE = 4;
    private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X, Y; }

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int cmd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(nint hwnd, StringBuilder text, int max);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint hwnd, StringBuilder text, int max);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern bool GetClientRect(nint hwnd, out RECT rect);
    [DllImport("user32.dll")] private static extern bool ClientToScreen(nint hwnd, ref POINT point);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int attr, out RECT value, int size);
}
