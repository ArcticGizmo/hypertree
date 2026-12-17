using Avalonia.Threading;
using Hypertree.App.Views;
using Hypertree.Desktops;
using Hypertree.Portals;

namespace Hypertree.App.Portals;

/// <summary>
/// Owns every open <see cref="PortalWindow"/>: opening one (from the hotkey, the window finder or the
/// command palette), closing it, jumping to its source, "borrowing" the source onto the current desktop to
/// use it, and saving the set so it comes back after Hypertree restarts.
///
/// <para><b>Borrowing</b> is how a portal is interactive. Forwarding clicks into a window on another desktop
/// only works for some apps (toolkits that check where the mouse really is ignore synthetic input — see
/// docs/design/portals.md), so a click on the live view instead moves the real window onto this desktop and
/// focuses it, with the portal stepping aside. As soon as focus goes to another app, or you switch desktop,
/// the window is sent back to its own desktop and the portal reappears. One window is borrowed at a time.</para>
/// </summary>
internal sealed class PortalController : IDisposable
{
    private const int SaveDebounceMs = 500;
    private const int BorrowPollMs = 150;
    // After a borrow, ignore focus for a moment: the activation hand-off can briefly leave the foreground
    // elsewhere (our portal, then nothing) before the borrowed window gets it.
    private const int BorrowGraceMs = 700;
    // How long after a jump to outline the source: long enough for the desktop switch to land.
    private const int HighlightDelayMs = 220;

    private readonly IDesktopController _desktops;
    private readonly IPortalStore _store;
    private readonly Action<DesktopId, nint> _focusWindow;
    private readonly Action _onChromiumPortal;
    private readonly List<PortalWindow> _portals = new();
    private readonly DispatcherTimer _saveDebounce;
    private readonly DispatcherTimer _borrowPoll;
    private readonly Func<bool> _mayLift;
    private Borrow? _borrow;
    private bool _disposed, _suppressed;

    private sealed record Borrow(PortalWindow Portal, DesktopId Home, DesktopId Here, uint ProcessId, long GraceUntil);

    /// <param name="focusWindow">Switch to a desktop (through the navigation model, so the map and the taskbar
    /// pill follow) and focus a window there — the same path the window finder uses.</param>
    /// <param name="onChromiumPortal">Raised when a Chromium-based window is portalled, so the app can show
    /// its one-time tip about those apps pausing on other desktops.</param>
    /// <param name="mayLift">Whether portals may re-assert themselves on top right now — false while
    /// Hypertree's navigation flash is up, so they don't climb over it.</param>
    public PortalController(IDesktopController desktops, IPortalStore store,
                            Action<DesktopId, nint> focusWindow, Action onChromiumPortal, Func<bool> mayLift)
    {
        _mayLift = mayLift;
        _desktops = desktops;
        _store = store;
        _focusWindow = focusWindow;
        _onChromiumPortal = onChromiumPortal;
        _saveDebounce = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(SaveDebounceMs) };
        _saveDebounce.Tick += (_, _) => { _saveDebounce.Stop(); SaveNow(); };
        _borrowPoll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(BorrowPollMs) };
        _borrowPoll.Tick += (_, _) => BorrowTick();
    }

    /// <summary>Reopen the portals saved last time whose source windows still exist.</summary>
    public void Restore()
    {
        foreach (PortalState saved in _store.Load())
        {
            var hwnd = (nint)saved.Hwnd;
            if (!PortalNative.CanPortal(hwnd) || Find(hwnd) is not null) continue;
            if (PortalNative.ProcessNameOf(hwnd) != saved.ProcessName) continue; // a recycled handle, not our source
            Add(hwnd, saved);
        }
        SaveNow(); // drop the ones that didn't come back
    }

    /// <summary>The hotkey: portal the active window, or close its portal if it already has one. Pressed
    /// with a portal itself focused, it closes that portal.</summary>
    public void ToggleForeground()
    {
        nint hwnd = PortalNative.ForegroundTopLevel();
        if (hwnd == 0) return;
        if (_portals.FirstOrDefault(p => p.HostHandle == hwnd) is { } own) { Close(own); return; }
        if (Find(hwnd) is { } existing) { Close(existing); return; }
        Open(hwnd);
    }

    /// <summary>Open a portal of <paramref name="hwnd"/> (or bring its existing one to the front).</summary>
    public void Open(nint hwnd)
    {
        if (!PortalNative.CanPortal(hwnd)) return;
        if (Find(hwnd) is { } existing)
        {
            if (_borrow?.Portal != existing) WindowFx.LiftTopmost(existing.HostHandle);
            return;
        }
        Add(hwnd, null);
        if (PortalNative.IsChromium(hwnd)) _onChromiumPortal();
        ScheduleSave();
    }

    /// <summary>Hide every portal while Hypertree's map / overlay is up (they'd sit on top of it), and bring
    /// them back when it closes.</summary>
    public void SetSuppressed(bool suppressed)
    {
        _suppressed = suppressed;
        foreach (PortalWindow p in _portals) p.SetSuppressed(suppressed);
    }

    /// <summary>Re-pin every portal after explorer.exe restarted.</summary>
    public void Repin()
    {
        foreach (PortalWindow p in _portals) p.Repin();
    }

    private PortalWindow? Find(nint source) => _portals.FirstOrDefault(p => p.Source == source);

    private void Add(nint hwnd, PortalState? saved)
    {
        var portal = new PortalWindow(hwnd, _desktops, saved, cascade: _portals.Count, _mayLift);
        portal.JumpRequested += Jump;
        portal.BorrowRequested += BeginBorrow;
        portal.CloseRequested += Close;
        portal.SourceGone += Close;
        portal.StateChanged += _ => ScheduleSave();
        portal.Closed += (_, _) => Forget(portal); // also covers Alt+F4 on a focused portal
        _portals.Add(portal);
        portal.SetSuppressed(_suppressed); // shows it, unless the overlay is up — then it appears when that closes
    }

    private void Close(PortalWindow portal)
    {
        if (_borrow?.Portal == portal) EndBorrow(sendHome: true, reshow: false);
        portal.Shutdown(); // → Closed → Forget
    }

    private void Forget(PortalWindow portal)
    {
        if (_disposed || !_portals.Remove(portal)) return; // on exit the set is kept for next time
        if (_borrow?.Portal == portal) EndBorrow(sendHome: true, reshow: false);
        ScheduleSave();
    }

    // ── Jump ─────────────────────────────────────────────────────────────────────

    private void Jump(PortalWindow portal)
    {
        if (!PortalNative.IsAlive(portal.Source)) { Close(portal); return; }
        DesktopId? desktop = SafeDesktopOf(portal.Source);
        if (desktop is { } id) _focusWindow(id, portal.Source);
        else _desktops.ActivateWindow(portal.Source); // pinned or unassigned — it's already here

        // Spotlight it (dim everything else, glow round it) so it's obvious which screen and window you landed on. Wait for the desktop
        // switch and any un-minimise to settle, so the outline traces where the window ends up.
        nint source = portal.Source;
        DispatcherTimer.RunOnce(() =>
        {
            if (PortalNative.FrameBounds(source) is { } frame && !PortalNative.IsMinimised(source))
                WindowHighlight.Flash(frame, portal.Screens.All);
        }, TimeSpan.FromMilliseconds(HighlightDelayMs));
    }

    // ── Borrow ───────────────────────────────────────────────────────────────────

    private void BeginBorrow(PortalWindow portal)
    {
        if (_borrow is not null) EndBorrow(sendHome: true);
        nint source = portal.Source;
        if (!PortalNative.IsAlive(source)) { Close(portal); return; }

        DesktopId here, home;
        try
        {
            here = _desktops.Current;
            if (SafeDesktopOf(source) is not { } h || h == here)
            {
                _desktops.ActivateWindow(source); // already on this desktop (or on all of them): just focus it
                return;
            }
            home = h;
            _desktops.MoveWindowToDesktop(source, here);
        }
        catch (Exception ex)
        {
            // The shell refused the move (an elevated window, for one, can't be moved by a normal process).
            // Going to it still gets you there.
            Diagnostics.Swallowed(ex, "PortalController.BeginBorrow");
            Jump(portal);
            return;
        }

        _borrow = new Borrow(portal, home, here, PortalNative.ProcessIdOf(source),
                             Environment.TickCount64 + BorrowGraceMs);
        // Focus the window before the portal hides: while the clicked portal is still the foreground window,
        // Windows grants the activation outright instead of demoting it to a taskbar flash.
        _desktops.ActivateWindow(source);
        portal.SetBorrowed(true);
        _borrowPoll.Start();
    }

    // Send the window home once you're done with it: focus moved to another app, or you left this desktop.
    // Focus staying within the source's process (its menus, dialogs, other windows) still counts as using it.
    private void BorrowTick()
    {
        if (_borrow is not { } b) { _borrowPoll.Stop(); return; }
        if (!PortalNative.IsAlive(b.Portal.Source)) { EndBorrow(sendHome: false, reshow: false); Close(b.Portal); return; }

        DesktopId current;
        try { current = _desktops.Current; }
        catch (Exception ex) { Diagnostics.Swallowed(ex, "PortalController.BorrowTick"); return; }
        if (current != b.Here) { EndBorrow(sendHome: true); return; }

        if (Environment.TickCount64 < b.GraceUntil) return;
        nint fg = PortalNative.Foreground();
        if (fg == 0 || PortalNative.ProcessIdOf(fg) == b.ProcessId) return;
        EndBorrow(sendHome: true);
    }

    private void EndBorrow(bool sendHome, bool reshow = true)
    {
        if (_borrow is not { } b) return;
        _borrow = null;
        _borrowPoll.Stop();
        if (sendHome && PortalNative.IsAlive(b.Portal.Source))
        {
            // Best-effort: if its home desktop has since been deleted, the window simply stays here.
            try { _desktops.MoveWindowToDesktop(b.Portal.Source, b.Home); }
            catch (Exception ex) { Diagnostics.Swallowed(ex, "PortalController.EndBorrow"); }
        }
        if (reshow) b.Portal.SetBorrowed(false);
    }

    private DesktopId? SafeDesktopOf(nint hwnd)
    {
        try { return _desktops.DesktopOf(hwnd); }
        catch (Exception ex) { Diagnostics.Swallowed(ex, "PortalController.DesktopOf"); return null; }
    }

    // ── Persistence ──────────────────────────────────────────────────────────────

    private void ScheduleSave()
    {
        if (_disposed) return;
        _saveDebounce.Stop();
        _saveDebounce.Start();
    }

    private void SaveNow() => _store.Save(_portals.Select(p => p.Snapshot()).ToList());

    /// <summary>On exit: send any borrowed window home, save the set so it reopens next launch, close all.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        EndBorrow(sendHome: true, reshow: false);
        _saveDebounce.Stop();
        SaveNow();
        _disposed = true;
        foreach (PortalWindow p in _portals.ToList()) p.Shutdown();
        _portals.Clear();
    }
}
