using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Hypertree.Platform.Windows;

/// <summary>
/// Windows <see cref="IShellWatcher"/>. Two OS signals, no polling:
/// <list type="bullet">
/// <item><b>Exit</b>: a wait on the process that owns the shell's desktop window (<c>GetShellWindow</c>),
/// so <see cref="ShellExited"/> fires the moment explorer.exe ends, whether it crashed or was restarted.</item>
/// <item><b>Start</b>: the registered <c>TaskbarCreated</c> message, which a new explorer broadcasts to every
/// top-level window once its taskbar exists (tray icons re-add themselves on it; Perch re-reserves its
/// docked column on it). On arrival the exit wait is re-armed on the new process.</item>
/// </list>
/// </summary>
/// <remarks>
/// <para>The broadcast only reaches top-level windows, not message-only ones, so this creates a hidden
/// top-level window on its own thread with its own message loop (the same shape as
/// <see cref="GlobalHotkey"/>), independent of the UI toolkit's windows.</para>
/// <para>If Hypertree runs elevated, UIPI would drop the broadcast from a non-elevated explorer, so the
/// window explicitly admits that one message. The controller's reconnect-on-failure covers any case where
/// the broadcast still doesn't arrive.</para>
/// </remarks>
public sealed class ExplorerWatcher : IShellWatcher
{
    private const string WindowClass = "HypertreeShellWatcher";
    private const uint WM_CLOSE = 0x0010;
    private const uint WM_DESTROY = 0x0002;
    private const uint MSGFLT_ALLOW = 1;

    private readonly uint _taskbarCreated = RegisterWindowMessage("TaskbarCreated");
    private readonly WndProc _wndProc; // held so the delegate outlives the native window that calls it
    private readonly object _gate = new();
    private Thread? _thread;
    private nint _hwnd;
    private Process? _shell;       // the explorer whose exit we're waiting on
    private volatile bool _disposed;

    public event Action? ShellExited;
    public event Action? ShellStarted;

    public ExplorerWatcher() => _wndProc = OnMessage;

    public void Start()
    {
        if (_thread is not null) throw new InvalidOperationException("Already started.");

        WatchShellProcess(); // the explorer running now

        using var ready = new ManualResetEventSlim();
        _thread = new Thread(() =>
        {
            _hwnd = CreateWatcherWindow();
            ready.Set();
            if (_hwnd == 0) return;

            while (GetMessage(out MSG msg, 0, 0, 0) > 0)
            {
                TranslateMessage(ref msg);
                DispatchMessage(ref msg);
            }
        })
        {
            IsBackground = true,
            Name = "HypertreeShellWatcher",
        };
        _thread.Start();
        ready.Wait();
    }

    private nint CreateWatcherWindow()
    {
        nint instance = GetModuleHandle(null);
        var wc = new WNDCLASSEX
        {
            cbSize = (uint)Marshal.SizeOf<WNDCLASSEX>(),
            lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
            hInstance = instance,
            lpszClassName = WindowClass,
        };
        RegisterClassEx(ref wc); // fails harmlessly if a previous watcher in this process registered it

        // A plain hidden popup: top-level (so the broadcast reaches it), never shown, no taskbar entry.
        nint hwnd = CreateWindowEx(0, WindowClass, "", WS_POPUP, 0, 0, 0, 0, 0, 0, instance, 0);
        if (hwnd != 0) ChangeWindowMessageFilterEx(hwnd, _taskbarCreated, MSGFLT_ALLOW, 0);
        return hwnd;
    }

    private nint OnMessage(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == _taskbarCreated && _taskbarCreated != 0)
        {
            WatchShellProcess();
            ShellStarted?.Invoke();
            return 0;
        }
        if (msg == WM_DESTROY)
        {
            PostQuitMessage(0);
            return 0;
        }
        return DefWindowProc(hwnd, msg, wParam, lParam);
    }

    // Wait on the process that owns the shell's desktop window. Called at start and on every TaskbarCreated;
    // a broadcast from the same explorer (a taskbar rebuild, not a restart) leaves the existing wait alone.
    private void WatchShellProcess()
    {
        nint shellWindow = GetShellWindow();
        if (shellWindow == 0) shellWindow = FindWindow("Shell_TrayWnd", null);
        if (shellWindow == 0) return; // no shell running; the next TaskbarCreated arms the wait
        GetWindowThreadProcessId(shellWindow, out uint pid);
        if (pid == 0) return;

        lock (_gate)
        {
            if (_disposed) return;
            if (_shell is { } current && current.Id == pid && !current.HasExited) return;

            Process? next = null;
            try
            {
                next = Process.GetProcessById((int)pid);
                next.EnableRaisingEvents = true;
                next.Exited += OnShellExited;
            }
            catch (Exception ex)
            {
                // Gone already, or not ours to wait on. The controller's own reconnect still covers a restart.
                Hypertree.Diagnostics.Swallowed(ex, "ExplorerWatcher.WatchShellProcess");
                next?.Dispose();
                return;
            }

            if (_shell is { } old) { old.Exited -= OnShellExited; old.Dispose(); }
            _shell = next;
        }
    }

    private void OnShellExited(object? sender, EventArgs e)
    {
        lock (_gate)
        {
            if (!ReferenceEquals(sender, _shell) || _disposed) return; // a process we've stopped watching
        }
        ShellExited?.Invoke();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            if (_shell is { } p) { p.Exited -= OnShellExited; p.Dispose(); _shell = null; }
        }
        if (_hwnd != 0) PostMessage(_hwnd, WM_CLOSE, 0, 0); // DefWindowProc destroys it → WM_DESTROY quits the loop
        _thread?.Join(500);
    }

    // ── Interop ────────────────────────────────────────────────────────────────────────────────────
    private const uint WS_POPUP = 0x80000000;

    private delegate nint WndProc(nint hwnd, uint msg, nint wParam, nint lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEX
    {
        public uint cbSize; public uint style; public nint lpfnWndProc; public int cbClsExtra; public int cbWndExtra;
        public nint hInstance; public nint hIcon; public nint hCursor; public nint hbrBackground;
        public string? lpszMenuName; public string lpszClassName; public nint hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public nint hwnd; public uint message; public nint wParam; public nint lParam;
        public uint time; public int ptX; public int ptY;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterWindowMessage(string name);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern ushort RegisterClassEx(ref WNDCLASSEX wc);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(uint exStyle, string cls, string name, uint style, int x, int y, int w, int h,
        nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint DefWindowProc(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG msg, nint hwnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG msg);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint DispatchMessage(ref MSG msg);
    [DllImport("user32.dll")] private static extern void PostQuitMessage(int code);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern bool ChangeWindowMessageFilterEx(nint hwnd, uint msg, uint action, nint changeInfo);
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindow(string cls, string? name);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern nint GetModuleHandle(string? name);
}
