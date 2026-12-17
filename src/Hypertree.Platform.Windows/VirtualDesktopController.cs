using System.Runtime.InteropServices;
using Hypertree.Desktops;
using Hypertree.Platform;

namespace Hypertree.Platform.Windows;

/// <summary>
/// Windows <see cref="IDesktopController"/> — drives virtual desktops through the ImmersiveShell's
/// undocumented <see cref="IVirtualDesktopManagerInternal"/> (and <see cref="IApplicationViewCollection"/>
/// for moving foreign windows). All the build-fragile interop is in <see cref="ComInterop"/>-defined
/// interfaces; this class is just the mapping to Core's clean API. Proven on build 26200 (M0).
///
/// COM RCWs are apartment-bound: construct and use this on the app's single UI (STA) thread. Hotkey
/// callbacks marshal to that thread before calling in.
///
/// <para><b>Explorer restarts.</b> The ImmersiveShell lives in explorer.exe, so every interface below is a
/// proxy into that process. When explorer crashes or restarts, those proxies die for good and every call
/// fails with "RPC server unavailable", even after the new explorer is up. Holding them for the life of
/// the app made Hypertree crash on the first hotkey after any explorer restart. So every member goes
/// through <see cref="Use{T}"/>: a call that fails because the shell has gone drops the dead connection,
/// connects to the current shell and retries once. While explorer is still down the retry cannot connect
/// and the call throws <see cref="ShellUnavailableException"/>, which the app treats as "not right now".
/// </para>
/// <para>The app's shell watcher normally gets there first: <see cref="ShellLost"/> when explorer's process
/// exits, <see cref="Reconnect"/> when the new explorer broadcasts <c>TaskbarCreated</c>. In between, calls
/// fail at once without trying to reach the shell. The reconnect-on-failure path above is the fallback for
/// when the watcher can't see those events (an elevated Hypertree doesn't receive the broadcast from a
/// non-elevated explorer, for one).</para>
/// </summary>
public sealed class VirtualDesktopController : IDesktopController
{
    // How long after a failed connect we refuse to try again, on the fallback path (the watcher missed the
    // exit). The desktop poll asks four times a second, so this keeps a down shell from costing a
    // CoCreateInstance per tick. Short enough that the first call after explorer is back is never late.
    private const long RetryConnectMs = 1000;

    private readonly IForegroundActivator _foreground; // hands foreground to a destination window on switch
    private Shell? _shell;          // null while disconnected (explorer gone, not reconnected yet)
    private long _nextConnectAt;    // Environment.TickCount64 before which a reconnect is not attempted
    private bool _shellDown;        // the watcher saw explorer exit and hasn't seen a new one start yet

    public event Action? ShellReconnected;

    public VirtualDesktopController(IForegroundActivator foreground)
    {
        _foreground = foreground;
        // Connect eagerly so a machine where the shell interfaces don't exist at all (an unsupported build)
        // fails startup loudly, as it always has, instead of every later call throwing "unavailable".
        _shell = Shell.Connect();
    }

    // The four shell interfaces, acquired together and dropped together: they all come from one explorer
    // instance and all die with it.
    private sealed class Shell
    {
        public required IVirtualDesktopManagerInternal Vdm { get; init; }
        public required IApplicationViewCollection Views { get; init; }
        public required IVirtualDesktopPinnedApps Pinned { get; init; }
        public required IVirtualDesktopManager PublicVdm { get; init; } // documented API — window→desktop lookup only

        public static Shell Connect()
        {
            Type shellType = Type.GetTypeFromCLSID(Guids.CLSID_ImmersiveShell)
                             ?? throw new PlatformNotSupportedException("ImmersiveShell CLSID unavailable.");
            var shell = (IServiceProvider10)Activator.CreateInstance(shellType)!;
            try
            {
                Guid svc = Guids.CLSID_VirtualDesktopManagerInternal;
                Guid iid = typeof(IVirtualDesktopManagerInternal).GUID;
                var vdm = (IVirtualDesktopManagerInternal)shell.QueryService(ref svc, ref iid);

                Guid avc = typeof(IApplicationViewCollection).GUID;
                var views = (IApplicationViewCollection)shell.QueryService(ref avc, ref avc);

                Guid pin = Guids.CLSID_VirtualDesktopPinnedApps;
                Guid pinIid = typeof(IVirtualDesktopPinnedApps).GUID;
                var pinned = (IVirtualDesktopPinnedApps)shell.QueryService(ref pin, ref pinIid);

                Type vdmType = Type.GetTypeFromCLSID(Guids.CLSID_VirtualDesktopManager)
                               ?? throw new PlatformNotSupportedException("VirtualDesktopManager CLSID unavailable.");
                var publicVdm = (IVirtualDesktopManager)Activator.CreateInstance(vdmType)!;

                return new Shell { Vdm = vdm, Views = views, Pinned = pinned, PublicVdm = publicVdm };
            }
            finally { Release(shell); } // only needed to reach the services
        }

        public void Dispose()
        {
            Release(Vdm);
            Release(Views);
            Release(Pinned);
            Release(PublicVdm);
        }

        // Release now, on this (STA) thread, rather than leaving dead proxies to the finalizer. Releasing a
        // proxy whose server has gone can itself fail; there is nothing to do about that.
        private static void Release(object o)
        {
            try { Marshal.FinalReleaseComObject(o); } catch { }
        }
    }

    // ── Connection management ───────────────────────────────────────────────────────────────────

    // Run op against the live shell. If it fails because the shell has gone, reconnect and run it once
    // more; every op is safe to repeat, because a call into a dead server never reached it.
    private T Use<T>(Func<Shell, T> op)
    {
        Shell shell = Connection();
        try { return op(shell); }
        catch (Exception ex) when (IsShellGone(ex))
        {
            Disconnect(shell, ex);
        }

        shell = Connection();
        try { return op(shell); }
        catch (Exception ex) when (IsShellGone(ex))
        {
            // Explorer went away again between the reconnect and the retry. Rare; report it as the
            // transient it is rather than as a raw COM failure.
            Disconnect(shell, ex);
            throw new ShellUnavailableException("The Windows shell went away during the call.", ex);
        }
    }

    private void Use(Action<Shell> op) => Use(s => { op(s); return 0; });

    public void ShellLost()
    {
        _shellDown = true;
        if (_shell is not { } shell) return;
        _shell = null;
        Diagnostics.Note("VirtualDesktopController: the Windows shell exited; waiting for it to restart");
        shell.Dispose();
    }

    public bool Reconnect()
    {
        _shellDown = false;
        _nextConnectAt = 0; // a new shell was announced: try now, whatever the last failure was
        try { Connection(); return true; }
        // Explorer's taskbar can be up before its virtual-desktop service is. With _shellDown cleared, the next
        // call that needs the shell connects instead (the desktop poll makes one within a quarter second).
        catch (ShellUnavailableException) { return false; }
    }

    private Shell Connection()
    {
        if (_shell is { } live) return live;
        if (_shellDown)
            throw new ShellUnavailableException("The Windows shell (explorer.exe) has exited and not restarted yet.");

        long now = Environment.TickCount64;
        if (now < _nextConnectAt)
            throw new ShellUnavailableException("The Windows shell (explorer.exe) is not available.");

        Shell shell;
        try { shell = Shell.Connect(); }
        catch (Exception ex)
        {
            _nextConnectAt = now + RetryConnectMs;
            throw new ShellUnavailableException("The Windows shell (explorer.exe) is not available.", ex);
        }

        _shell = shell;
        Diagnostics.Note("VirtualDesktopController: reconnected to the Windows shell");
        ShellReconnected?.Invoke();
        return shell;
    }

    private void Disconnect(Shell shell, Exception cause)
    {
        if (!ReferenceEquals(_shell, shell)) return; // already dropped
        _shell = null;
        _nextConnectAt = 0; // the first reconnect is immediate; explorer may already be back
        Diagnostics.Swallowed(cause, "VirtualDesktopController: lost the Windows shell (explorer.exe restarted?)");
        shell.Dispose();
    }

    // The HRESULTs a proxy returns once its server process has gone or the object behind it was torn down.
    private static readonly HashSet<int> ShellGoneCodes = new()
    {
        unchecked((int)0x800706BA), // RPC_S_SERVER_UNAVAILABLE — the process has exited
        unchecked((int)0x800706BE), // RPC_S_CALL_FAILED
        unchecked((int)0x800706BF), // RPC_S_CALL_FAILED_DNE
        unchecked((int)0x80010108), // RPC_E_DISCONNECTED
        unchecked((int)0x80010007), // RPC_E_SERVER_DIED
        unchecked((int)0x80010012), // RPC_E_SERVER_DIED_DNE
        unchecked((int)0x800401FD), // CO_E_OBJNOTCONNECTED
    };

    private static bool IsShellGone(Exception ex) => ex is COMException && ShellGoneCodes.Contains(ex.HResult);

    // For the [PreserveSig] calls, which return the failure instead of throwing it: turn a shell-gone code
    // into the exception Use() recovers from, so it isn't mistaken for "this window has no desktop".
    private static void ThrowIfShellGone(int hr)
    {
        if (ShellGoneCodes.Contains(hr)) throw new COMException("The Windows shell went away.", hr);
    }

    // ── IDesktopController ──────────────────────────────────────────────────────────────────────

    public int Count => Use(s => s.Vdm.GetCount());

    public DesktopId Current => Use(s => new DesktopId(s.Vdm.GetCurrentDesktop().GetId()));

    public IReadOnlyList<DesktopInfo> List() => Use(ListOn);

    private static List<DesktopInfo> ListOn(Shell s)
    {
        s.Vdm.GetDesktops(out IObjectArray arr);
        arr.GetCount(out int n);
        Guid iid = typeof(IVirtualDesktop).GUID;
        var result = new List<DesktopInfo>(n);
        for (int i = 0; i < n; i++)
        {
            arr.GetAt(i, ref iid, out object o);
            var vd = (IVirtualDesktop)o;
            result.Add(new DesktopInfo(new DesktopId(vd.GetId()), HString.Read(vd.GetName()), i));
        }
        return result;
    }

    // Count "real" application windows per desktop by walking every top-level window and asking the
    // documented API which desktop it belongs to. Best-effort: any window we can't classify is skipped
    // rather than allowed to throw — the counts are advisory decoration on the map.
    public IReadOnlyDictionary<DesktopId, int> WindowCounts() => Use(s =>
    {
        var counts = new Dictionary<DesktopId, int>();
        foreach ((_, Guid g) in EnumAppWindows(s))
        {
            var id = new DesktopId(g);
            counts[id] = counts.TryGetValue(id, out int n) ? n + 1 : 1;
        }
        return counts;
    });

    // The same countable-window walk, but returning each window's handle + title + owning process for
    // the desktop asked about — the "move windows" picker. Text is best-effort (empty on failure).
    public IReadOnlyList<WindowInfo> WindowsOn(DesktopId id) => Use(s =>
    {
        var result = new List<WindowInfo>();
        foreach ((nint hwnd, Guid g) in EnumAppWindows(s))
            if (g == id.Value)
                result.Add(new WindowInfo(hwnd, NativeWindows.TitleOf(hwnd), NativeWindows.ProcessOf(hwnd)));
        return result;
    });

    // The same walk, but for every desktop EXCEPT the current one — the "pull windows" picker, which
    // brings windows from elsewhere onto the desktop you're on. Each window carries its source desktop's
    // name for the card caption (looked up once from the desktop list). Text is best-effort.
    public IReadOnlyList<WindowInfo> WindowsElsewhere() => Use(s =>
    {
        Guid current = s.Vdm.GetCurrentDesktop().GetId();
        var names = ListOn(s).ToDictionary(d => d.Id.Value, d => d.Name);
        var result = new List<WindowInfo>();
        foreach ((nint hwnd, Guid g) in EnumAppWindows(s))
            if (g != current)
                result.Add(new WindowInfo(hwnd, NativeWindows.TitleOf(hwnd), NativeWindows.ProcessOf(hwnd),
                    names.TryGetValue(g, out string? name) ? name : ""));
        return result;
    });

    public IReadOnlyList<WindowInfo> AllWindows() => Use(s =>
    {
        var names = ListOn(s).ToDictionary(d => d.Id.Value, d => d.Name);
        var result = new List<WindowInfo>();
        foreach ((nint hwnd, Guid g) in EnumAppWindows(s))
            result.Add(new WindowInfo(hwnd, NativeWindows.TitleOf(hwnd), NativeWindows.ProcessOf(hwnd),
                names.TryGetValue(g, out string? name) ? name : "", new DesktopId(g)));
        return result;
    });

    public DesktopId? DesktopOf(nint hwnd) => hwnd == 0 || !IsWindow(hwnd) ? null : Use(s =>
    {
        int hr = s.PublicVdm.GetWindowDesktopId(hwnd, out Guid g);
        ThrowIfShellGone(hr); // a dead shell is retried by Use, not mistaken for "no desktop"
        return hr == 0 && g != Guid.Empty ? new DesktopId(g) : (DesktopId?)null;
    });

    // ForceForeground's SW_SHOW leaves a minimised window minimised, and activating an iconic window just
    // focuses its taskbar button — so restore it first or the user lands on nothing.
    public void ActivateWindow(nint hwnd)
    {
        if (hwnd == 0 || !IsWindow(hwnd)) return;
        if (IsIconic(hwnd)) ShowWindow(hwnd, SW_RESTORE);
        _foreground.ForceForeground(hwnd);
    }

    // Walk every top-level window once, keeping only the "real" app windows (IsCountableWindow) that
    // the documented API attributes to a concrete desktop. Shared by WindowCounts / WindowsOn / WindowsElsewhere / AllWindows.
    private static List<(nint hwnd, Guid desktop)> EnumAppWindows(Shell s)
    {
        var list = new List<(nint, Guid)>();
        uint own = GetCurrentProcessId();
        int gone = 0;
        EnumWindows((hwnd, _) =>
        {
            if (!NativeWindows.IsCountableWindow(hwnd, own)) return true;
            int hr = s.PublicVdm.GetWindowDesktopId(hwnd, out Guid g);
            if (ShellGoneCodes.Contains(hr)) { gone = hr; return false; } // dead shell, not an odd window: stop
            if (hr != 0) return true;
            if (g == Guid.Empty) return true; // pinned / all-desktops / unassigned — don't attribute to one
            list.Add((hwnd, g));
            return true;
        }, 0);
        ThrowIfShellGone(gone);
        return list;
    }

    // The countable-window filter, plus TitleOf / ProcessOf, live in NativeWindows — shared with
    // WindowsWindowLayoutController so the two can't drift (see NativeWindows). This class keeps only the
    // imports it uses directly: the enumeration itself, the foreground hand-off, and its own pid.
    private delegate bool EnumWindowsProc(nint hwnd, nint lparam);
    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc cb, nint lparam);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint hwnd, int nCmdShow);
    private const int SW_RESTORE = 9;
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();

    // Switch/rename/remove tolerate a desktop that no longer exists (e.g. the user deleted it from
    // Task View): the id is stale, so there's nothing to do — no-op rather than crash the tray. The
    // navigation model reconciles the stale record separately.
    public void SwitchTo(DesktopId id) => Use(s =>
    {
        if (TryResolve(s, id) is not { } vd) return;
        s.Vdm.SwitchDesktop(vd);
        HandoffForeground(s);
    });

    // A bare SwitchDesktop moves the desktop but not the foreground window. If the window that was
    // foreground lived on the desktop we left, it stays foreground — now DWM-cloaked on another desktop —
    // and once cloaked, no process can move the foreground off it (proven externally; see
    // docs/design/foreground-handover-on-switch.md). Every later "focus my window" call is then dead until
    // the user clicks something, and keystrokes go to an invisible window. The shell's own switcher
    // (Win+Ctrl+Arrow) avoids this by activating a window on the destination; do the same, inline, so the
    // stranded state never outlives the switch.
    private void HandoffForeground(Shell s)
    {
        nint fg = GetForegroundWindow();
        if (fg != 0)
        {
            int hr = s.PublicVdm.IsWindowOnCurrentVirtualDesktop(fg, out int onCurrent);
            ThrowIfShellGone(hr);
            if (hr == 0 && onCurrent != 0)
                return; // the foreground already belongs to the desktop we switched to — nothing is stranded
        }

        // Prefer the top-most ordinary window on the destination; fall back to the shell (desktop) window,
        // which clears the anomaly on an empty desktop rather than leaving focus on the cloaked window.
        nint target = TopWindowOnCurrentDesktop(s);
        if (target == 0) target = GetShellWindow();
        if (target != 0) _foreground.ForceForeground(target);
    }

    // The top-most (Z-order-first) ordinary, non-minimised window on the desktop now shown — EnumWindows
    // yields front-to-back, so the first match wins. Same filter as the window counts, narrowed to the
    // current desktop; 0 when the destination has no such window (e.g. an empty desktop, or one holding
    // only minimised windows — activating those would un-minimise them, which the shell switcher doesn't).
    private static nint TopWindowOnCurrentDesktop(Shell s)
    {
        Guid current = s.Vdm.GetCurrentDesktop().GetId();
        uint own = GetCurrentProcessId();
        nint found = 0;
        int gone = 0;
        EnumWindows((hwnd, _) =>
        {
            if (!NativeWindows.IsCountableWindow(hwnd, own) || IsIconic(hwnd)) return true;
            int hr = s.PublicVdm.GetWindowDesktopId(hwnd, out Guid g);
            if (ShellGoneCodes.Contains(hr)) { gone = hr; return false; }
            if (hr != 0 || g != current) return true;
            found = hwnd;
            return false; // stop at the first (top-most) match
        }, 0);
        ThrowIfShellGone(gone);
        return found;
    }

    public DesktopId Create(string name) => Use(s =>
    {
        IVirtualDesktop vd = s.Vdm.CreateDesktop();
        SetName(s, vd, name);
        return new DesktopId(vd.GetId());
    });

    public void Rename(DesktopId id, string name) => Use(s =>
    {
        if (TryResolve(s, id) is { } vd) SetName(s, vd, name);
    });

    // MoveDesktop is the one call whose index convention we can't read off a spec, so we don't trust it
    // blindly: after the move we re-read the desktop's ordinal and, if the shell landed it somewhere other
    // than asked, correct once by the same offset. A second miss is left alone — the desktop is still on
    // the timeline, just not in the requested slot.
    public void Reorder(DesktopId id, int index) => Use(s =>
    {
        IVirtualDesktop? vd = TryResolve(s, id);
        if (vd is null) return;                 // already gone
        int n = s.Vdm.GetCount();
        if (n <= 1) return;
        index = Math.Clamp(index, 0, n - 1);
        try
        {
            s.Vdm.MoveDesktop(vd, index);
            int landed = OrdinalOf(s, id);
            if (landed >= 0 && landed != index)
                s.Vdm.MoveDesktop(vd, Math.Clamp(index + (index - landed), 0, n - 1));
        }
        // shell refused the reorder — the desktop keeps its place (a dead shell is not a refusal: let Use reconnect)
        catch (COMException ex) when (!IsShellGone(ex)) { Diagnostics.Swallowed(ex, "VirtualDesktopController.Reorder"); }
    });

    private static int OrdinalOf(Shell s, DesktopId id)
    {
        List<DesktopInfo> all = ListOn(s);
        for (int i = 0; i < all.Count; i++) if (all[i].Id == id) return i;
        return -1;
    }

    public void Remove(DesktopId id, DesktopId fallback) => Use(s =>
    {
        IVirtualDesktop? vd = TryResolve(s, id);
        if (vd is null) return;                 // already gone
        IVirtualDesktop? fb = TryResolve(s, fallback) ?? s.Vdm.GetCurrentDesktop();
        if (fb is not null) s.Vdm.RemoveDesktop(vd, fb);
    });

    public string GetName(DesktopId id) => Use(s => TryResolve(s, id) is { } vd ? HString.Read(vd.GetName()) : "");

    public void MoveWindowToDesktop(nint hwnd, DesktopId id) => Use(s =>
    {
        if (TryResolve(s, id) is { } vd) s.Vdm.MoveViewToDesktop(ViewFor(s, hwnd), vd);
    });

    public void PinWindow(nint hwnd) => Use(s => s.Pinned.PinView(ViewFor(s, hwnd)));

    public void UnpinWindow(nint hwnd) => Use(s => s.Pinned.UnpinView(ViewFor(s, hwnd)));

    private static IApplicationView ViewFor(Shell s, nint hwnd)
    {
        int hr = s.Views.GetViewForHwnd(hwnd, out IApplicationView view);
        if (hr != 0 || view is null)
            throw new COMException($"GetViewForHwnd failed for hwnd 0x{hwnd:X}", hr); // a shell-gone hr is retried by Use
        return view;
    }

    /// <summary>Resolve a Core <see cref="DesktopId"/> to the live COM desktop object, or null if the
    /// OS no longer has that desktop (deleted out from under us).</summary>
    private static IVirtualDesktop? TryResolve(Shell s, DesktopId id)
    {
        Guid g = id.Value;
        return s.Vdm.FindDesktop(ref g);
    }

    private static void SetName(Shell s, IVirtualDesktop vd, string name)
    {
        nint h = HString.Create(name);
        try { s.Vdm.SetDesktopName(vd, h); }
        finally { HString.Delete(h); }
    }
}
