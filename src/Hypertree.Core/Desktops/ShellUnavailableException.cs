namespace Hypertree.Desktops;

/// <summary>
/// The OS shell that owns virtual desktops is not reachable right now — on Windows, explorer.exe has
/// crashed or is restarting, so the ImmersiveShell it hosts has gone and its replacement is not up yet.
/// </summary>
/// <remarks>
/// Thrown by an <see cref="IDesktopController"/> in place of the raw platform error (an RPC
/// "server unavailable" COMException) once it has tried, and failed, to reconnect. It is transient by
/// nature: the shell comes back on its own within seconds, and the controller reconnects on the next
/// call after that. The app treats it as "this action could not happen", never as a reason to exit — a
/// tray app that dies whenever explorer restarts is the bug this type exists to fix.
/// </remarks>
public sealed class ShellUnavailableException : Exception
{
    public ShellUnavailableException(string message, Exception? inner = null) : base(message, inner) { }
}
