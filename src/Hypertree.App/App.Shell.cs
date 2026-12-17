using Avalonia.Threading;
using Hypertree.App.Views;
using Hypertree.Desktops;
using Hypertree.Platform;

namespace Hypertree.App;

/// <summary>
/// Surviving explorer.exe going away. Virtual desktops belong to the shell that explorer hosts, so while it
/// is down Hypertree can't do anything with them. This keeps the app alive through that, tells the user
/// what's going on, and picks up again the moment a new explorer is up.
/// </summary>
public sealed partial class App
{
    private IShellWatcher? _shellWatcher;
    private ShellToast? _shellToast;

    // Watch for explorer exiting and restarting (both OS events). Best-effort: without a watcher, the
    // controller still reconnects on its own the first time a call finds the shell back, and the toast is
    // still raised by the first hotkey that fails (see OnUnhandledException).
    private void StartWatchingShell()
    {
        try
        {
            IShellWatcher watcher = PlatformServices.CreateShellWatcher();
            watcher.ShellExited += () => Dispatcher.UIThread.Post(OnShellExited);
            watcher.ShellStarted += () => Dispatcher.UIThread.Post(OnShellStarted);
            watcher.Start();
            _shellWatcher = watcher;
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "App.StartWatchingShell");
        }
    }

    private void OnShellExited()
    {
        if (_shuttingDown) return;
        _desktops?.ShellLost();
        ShowShellWaiting();
    }

    // A new explorer's taskbar is up. Connecting now usually succeeds; if its virtual-desktop service isn't
    // ready yet, the controller connects on the next call that needs it (the desktop poll makes one within a
    // quarter second), and OnShellReconnected clears the toast then.
    private void OnShellStarted()
    {
        if (_shuttingDown) return;
        _desktops?.Reconnect();
    }

    // While explorer.exe is restarting, the shell that owns virtual desktops is gone, and anything that
    // touches desktops (a hotkey, the taskbar pill's poll, a CLI request) throws ShellUnavailableException.
    // That means "not right now", not a broken app: the controller reconnects as soon as explorer is back.
    // Catching it here, once, covers every entry point, instead of a crash on the first keystroke after an
    // explorer restart. It also raises the toast, in case the watcher didn't see explorer go. Any other
    // unhandled exception still ends the process as before.
    private void OnUnhandledException(object? sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (e.Exception is not ShellUnavailableException) return;
        e.Handled = true; // already logged by the controller when the connection dropped
        if (!_shuttingDown) ShowShellWaiting();
    }

    // Raised by the controller from inside whatever call reconnected it, so posted. A restarted explorer has
    // forgotten every window pin, so the always-on surfaces would vanish on the next desktop switch: pin them
    // again. Then the cursor may be stale (explorer can come back on a different desktop), so re-anchor.
    private void OnShellReconnected() => Dispatcher.UIThread.Post(() =>
    {
        _taskbarLabel?.Repin();
        _switcher?.Repin();
        _portals?.Repin();
        _stage?.Repin();
        try { _model?.AnchorToCurrent(); }
        catch (ShellUnavailableException) { /* gone again already; the next reconnect re-runs this */ }
        _shellToast?.ShowReady();
    });

    private void ShowShellWaiting()
    {
        _shellToast ??= new ShellToast();
        _shellToast.ShowWaiting();
    }
}
