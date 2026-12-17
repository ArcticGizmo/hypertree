using Hypertree.App.Portals;
using Hypertree.Portals;

namespace Hypertree.App;

/// <summary>
/// Portals: live, pinned, resizable views of other windows that follow you across desktops (see
/// <see cref="PortalController"/> and docs/design/portals.md). Opened by the Portal hotkey (active window),
/// Ctrl+Enter in the window finder, or "Open a portal…" in the command palette.
/// </summary>
public sealed partial class App
{
    private PortalController? _portals;

    private void StartPortals()
    {
        if (_desktops is null) return;
        // Portals re-assert "on top" every second; not while the navigation flash is up, or they'd climb over it.
        _portals = new PortalController(_desktops, new FilePortalStore(), FocusWindow, OnChromiumPortal,
                                        mayLift: () => _hud?.IsVisible != true);
        _portals.Restore();
    }

    // From the finder / palette: close the overlay first so the new portal lands on a clear desktop.
    private void OpenPortal(nint hwnd)
    {
        _stage?.Dismiss();
        _portals?.Open(hwnd);
    }

    // Chromium-based apps stop drawing a window they think is hidden — which a window on another desktop
    // is — so its portal freezes. The launch flag below keeps them drawing. Tell the user once.
    private void OnChromiumPortal()
    {
        if (_settings.PortalBrowserHintShown) return;
        _settings.PortalBrowserHintShown = true;
        _settingsStore?.Save(_settings);
        Notify("This portal may freeze",
            "Chrome, Edge and apps built on them pause windows on other desktops. Start them with " +
            "--disable-backgrounding-occluded-windows to keep their portals live.");
    }
}
