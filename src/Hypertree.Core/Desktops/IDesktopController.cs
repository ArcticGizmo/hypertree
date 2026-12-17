namespace Hypertree.Desktops;

/// <summary>
/// The single seam over Windows' virtual desktops. Every build-fragile, undocumented COM call
/// (create / switch / move-window / enumerate / name) lives behind this interface, implemented
/// in Hypertree.Platform.Windows. Isolating it here means (a) the navigation model is testable
/// against a fake, and (b) an OS-update GUID/vtable break — or a swap to komorebi — is a
/// single-file change, never a change to Hypertree's logic. (See docs/design/m0-findings.md for
/// the proven native implementation and its per-build GUIDs.)
/// <para>
/// The shell behind it can disappear and come back (explorer.exe crashing or restarting). The app tells
/// the controller when it sees that happen (<see cref="ShellLost"/>, <see cref="Reconnect"/>), and an
/// implementation also reconnects by itself if it finds the connection dead first. While the shell is
/// down, any member may throw <see cref="ShellUnavailableException"/>; callers treat that as "not possible
/// right now".
/// </para>
/// </summary>
public interface IDesktopController
{
    /// <summary>
    /// Raised after the controller has reconnected to a shell that restarted. State the old shell held is
    /// gone, most visibly window pins (<see cref="PinWindow"/>), so anything that pinned a window should
    /// pin it again. May be raised from inside any member call, on the thread that made it. The default
    /// does nothing, for controllers whose backend cannot restart (test fakes).
    /// </summary>
    event Action? ShellReconnected { add { } remove { } }

    /// <summary>
    /// The shell has gone (a watcher saw it exit). Drop the connection; until <see cref="Reconnect"/> is
    /// called, every member throws <see cref="ShellUnavailableException"/> at once, without trying to
    /// reach a shell that isn't there.
    /// </summary>
    void ShellLost() { }

    /// <summary>
    /// A shell has started (a watcher saw it come up): connect to it now instead of on the next call.
    /// Returns true when connected; false if the shell isn't ready to serve desktops yet, in which case the
    /// controller connects by itself on a later call. Raises <see cref="ShellReconnected"/> when it
    /// replaced a lost connection.
    /// </summary>
    bool Reconnect() => true;

    /// <summary>Number of virtual desktops the OS currently has.</summary>
    int Count { get; }

    /// <summary>The desktop currently shown across the monitor array.</summary>
    DesktopId Current { get; }

    /// <summary>All desktops in OS order (ordinal 0..Count-1).</summary>
    IReadOnlyList<DesktopInfo> List();

    /// <summary>
    /// How many application windows currently sit on each desktop, keyed by id. Desktops with no windows
    /// may be absent (treat a missing id as zero). Best-effort and advisory only — it drives the
    /// at-a-glance counts on the map, never navigation — so an inexact count is acceptable.
    /// </summary>
    IReadOnlyDictionary<DesktopId, int> WindowCounts();

    /// <summary>
    /// The application windows currently on <paramref name="id"/> — the same "countable" windows
    /// <see cref="WindowCounts"/> tallies, but with each window's handle, title and process name so
    /// they can be listed and moved (the "move windows" picker). Best-effort; order is enumeration
    /// order (roughly Z-order).
    /// </summary>
    IReadOnlyList<WindowInfo> WindowsOn(DesktopId id);

    /// <summary>
    /// The application windows on every desktop <em>except</em> <see cref="Current"/> — the "pull windows"
    /// picker, which brings a window from elsewhere onto the desktop you're on. Same "countable" windows
    /// as <see cref="WindowsOn"/>, but each carries its source desktop's name (<see cref="WindowInfo.DesktopName"/>)
    /// so the picker can label where it came from. Best-effort; order is enumeration order (roughly Z-order).
    /// </summary>
    IReadOnlyList<WindowInfo> WindowsElsewhere();

    /// <summary>
    /// The application windows on every desktop, each carrying its desktop's id (<see cref="WindowInfo.Desktop"/>)
    /// and name — the window finder, which switches to a window's desktop and focuses it. Same "countable"
    /// windows as <see cref="WindowsOn"/>, in one walk. Best-effort; order is enumeration order (roughly
    /// Z-order, so recently used windows come first).
    /// </summary>
    IReadOnlyList<WindowInfo> AllWindows();

    /// <summary>
    /// Bring <paramref name="hwnd"/> to the foreground with keyboard focus, restoring it first if it's
    /// minimised. Doesn't switch desktops — switch to the window's desktop first. Best-effort: a window that
    /// has since closed is ignored.
    /// </summary>
    void ActivateWindow(nint hwnd);

    /// <summary>
    /// The desktop <paramref name="hwnd"/> sits on, or null when it has none of its own — pinned to every
    /// desktop, not yet assigned, or no longer a window. Portals use it to jump to (and borrow from) their
    /// source's desktop.
    /// </summary>
    DesktopId? DesktopOf(nint hwnd);

    /// <summary>Switch the whole monitor array to <paramref name="id"/>. No-op if already there. Also
    /// hands the foreground to a window on the destination, the way the OS's own switcher does — a bare
    /// desktop switch leaves the previous desktop's focused window as an unreachable, cloaked foreground
    /// window (see docs/design/foreground-handover-on-switch.md), which this prevents.</summary>
    void SwitchTo(DesktopId id);

    /// <summary>Create a new desktop, name it, and return its id.</summary>
    DesktopId Create(string name);

    /// <summary>Rename an existing desktop.</summary>
    void Rename(DesktopId id, string name);

    /// <summary>
    /// Move <paramref name="id"/> to ordinal <paramref name="index"/> in the OS order — the same reorder
    /// Task View's own drag performs. The main timeline <em>is</em> the OS order (every desktop we haven't
    /// branched, in the order the OS lists them), so dropping a desktop at a position on main only sticks
    /// if the OS agrees. Best-effort: a stale id, or a shell that refuses, is a no-op rather than a throw.
    /// </summary>
    void Reorder(DesktopId id, int index);

    /// <summary>
    /// Remove <paramref name="id"/>; any windows on it fall back to <paramref name="fallback"/>.
    /// </summary>
    void Remove(DesktopId id, DesktopId fallback);

    /// <summary>Read a desktop's current name (empty string if unnamed).</summary>
    string GetName(DesktopId id);

    /// <summary>
    /// Move a top-level window (by handle) onto <paramref name="id"/>. Works for foreign windows
    /// (terminals, editors) — the whole point of provisioning a scope's window set.
    /// </summary>
    void MoveWindowToDesktop(nint hwnd, DesktopId id);

    /// <summary>
    /// Pin a window to all virtual desktops so it stays visible when the desktop switches. Used to
    /// keep the map overlay on screen while you navigate underneath it.
    /// </summary>
    void PinWindow(nint hwnd);

    /// <summary>Undo <see cref="PinWindow"/>.</summary>
    void UnpinWindow(nint hwnd);
}
