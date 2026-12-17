using Hypertree.Desktops;
using Hypertree.Scopes;

namespace Hypertree.App.Views;

/// <summary>
/// The window finder (<c>f</c> / <c>Ctrl+F</c> on the map): the same live-thumbnail grid as move and pull, so
/// you pick a window by what it looks like rather than by a title that ten terminals share. It spans every
/// desktop, so each caption names where the window lives (<see cref="ShowSource"/>). Single-choice — Enter or
/// a click raises <see cref="WindowChosen"/>, and <c>App</c> switches to the window's desktop and focuses it.
/// </summary>
internal sealed class FindWindowContent : WindowPickerContent
{
    /// <summary>Enter / click — App switches to this window's desktop, focuses it and dismisses the stage.</summary>
    public event Action<WindowInfo>? WindowChosen;

    /// <summary>Ctrl+Enter — App opens a portal of this window instead of going to it.</summary>
    public event Action<WindowInfo>? PortalRequested;

    private readonly bool _portalMode;

    /// <param name="portalMode">Picking a window for a portal: Enter means "open a portal of it", so
    /// <see cref="WindowChosen"/> is raised for that and the Ctrl+Enter shortcut isn't offered.</param>
    public FindWindowContent(WindowMoveSession session, double initialZoom = 1.0, bool portalMode = false)
        : base(session, initialZoom)
    {
        _portalMode = portalMode;
    }

    protected override string PickerHint => _portalMode
        ? "←→↑↓ move · Enter open a portal of it · Esc back"
        : "←→↑↓ move · Enter go to window · Ctrl+Enter open a portal · Esc back";
    protected override string EmptyHint => "No windows open · Esc to close";
    protected override bool ShowSource => true;
    protected override bool MultiSelect => false;

    protected override void ConfirmSelection()
    {
        if (Session.Focused is { } w) WindowChosen?.Invoke(w);
    }

    protected override bool ConfirmAlternate()
    {
        if (_portalMode || Session.Focused is not { } w) return false;
        PortalRequested?.Invoke(w);
        return true;
    }
}
