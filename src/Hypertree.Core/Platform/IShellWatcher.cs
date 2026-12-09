namespace Hypertree.Platform;

/// <summary>
/// Notices the OS shell going away and coming back: on Windows, explorer.exe exiting (a crash, or a
/// restart from Task Manager) and its replacement finishing start-up. Both are OS events, not polls.
/// </summary>
/// <remarks>
/// The virtual-desktop controller talks to the shell over COM, so while the shell is down Hypertree can't
/// switch, list or create desktops. This is how the app knows that is happening: to tell the user, so a
/// hotkey that does nothing doesn't read as a hang; to stop the controller trying to reach a shell that
/// isn't there; and to reconnect the moment a new one is up rather than on some later call.
/// </remarks>
public interface IShellWatcher : IDisposable
{
    /// <summary>The shell process exited. Raised on a background thread.</summary>
    event Action? ShellExited;

    /// <summary>
    /// A shell has (re)started and its taskbar is up. Raised on a background thread. Can also arrive with
    /// no exit before it (Windows rebuilds the taskbar on some display changes), so handlers must be safe to
    /// run when nothing was lost.
    /// </summary>
    event Action? ShellStarted;

    /// <summary>Start watching the shell that is running now. Call once.</summary>
    void Start();
}
