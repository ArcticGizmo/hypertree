# Portals

A portal is a small, always-available live view of another window — usually one parked on a different
virtual desktop — pinned to every desktop, resizable and croppable, with "jump to source" and a way to use
the window without leaving where you are. Think PowerToys Crop and Lock / OnTopReplica, built into
Hypertree's desktop model.

Code: `src/Hypertree.App/Portals/` (controller, Win32 reads), `src/Hypertree.App/Views/PortalWindow.cs`,
`PortalCropOverlay.cs`, and the pure maths + persistence in `src/Hypertree.Core/Portals/`.

## How it works

- **Live view:** a DWM thumbnail (`DwmThumbnail`) of the source, registered into the portal window. DWM keeps
  it current at no cost to us; `rcSource` crops and `rcDestination` scales. The portal letterboxes the crop
  into its body (`PortalGeometry.Fit`).
- **Everywhere:** the portal window is pinned to all desktops (`IDesktopController.PinWindow`, re-pinned on
  an explorer restart) and kept topmost by a relift timer, like the switcher.
- **Jump:** `IDesktopController.DesktopOf` → the window finder's `FocusWindow` path, so the model, map and
  pill follow the switch. ~220 ms later `WindowHighlight` spotlights the source: one click-through window per
  screen (so mixed DPI lines up) dims everything except a rounded cut-out over the source's visible frame,
  which gets a three-layer accent glow; it fades out after ~1.6 s.
- **Icons** are vector paths (`PortalIcons`), not symbol characters: those depend on font fallback and
  rendered as boxes for some users.
- **Relift pauses** while the portal's own crop overlay is open — otherwise the portal climbs back over the
  overlay within a second and the crop looks cancelled.
- **Interact ("borrow"):** a click on the live view moves the real window onto the current desktop and
  focuses it; the portal hides. When focus leaves the source's process, or the desktop changes, it's moved
  back home and the portal returns.
- **Moving:** the title strip is a hand-rolled drag (not the OS move loop) so it can snap
  (`PortalGeometry.Snap`): the window is kept on the screen under the cursor, then pulled to the nearest
  work-area or screen edge within 20 DIP (so both the top and the bottom of the taskbar). Keeping it on
  screen is what makes the right and bottom edges work — the window sticks out past the cursor there, so a
  plain "within N px" test is overshot at once. Shift moves freely. Double-click or □ toggles full screen (the
  whole monitor); dragging a full-screen portal restores it under the cursor. Resizing still uses the OS
  loop and doesn't snap.
- **Staying out of Hypertree's way:** portals hide while the overlay stage (map, palettes, cards) is up, as
  the switcher does, and their once-a-second topmost relift pauses while the navigation flash is visible —
  otherwise the relift climbs back over both.
- **Persistence:** `portals.json` (handle, process name, geometry, crop, on-top). Restored only if the handle
  is still a window of the same process.

DWM paints a thumbnail *over* everything the host window draws in that rectangle. So the portal's chrome
sits around the body, never on it, and the crop selection is drawn by a separate topmost window laid over
the live view (`PortalCropOverlay`). Input still reaches the portal everywhere.

## Findings that shaped it (spike, Windows build 28000, 2026-12-17)

Measured with Windows.Graphics.Capture frame counts on test windows (never screen captures):

| Question | Result |
|---|---|
| Does a thumbnail of a window on another (cloaked) desktop stay live? | Yes, for apps that keep drawing. A ticking WinForms window: 49 frames in 3 s at the source, 48 in its portal. |
| Pin the portal to all desktops? | Works (`PinView`). |
| Crop / scale via `rcSource` / `rcDestination`? | Works. |
| Minimised source? | The thumbnail freezes on its last frame; the portal hides it and offers to restore (without activating). |
| Forward clicks/keys into a cloaked window with `PostMessage`? | Messages arrive. Native Win32 controls act on them, a WinForms button ignores the click (capture check). Expect Chromium, WPF and UWP to be worse. Hence borrowing rather than forwarding. |
| Chrome / Edge on another desktop, default launch? | Page goes `hidden`, drawing stops: ~7 frames in 3 s (title-bar repaints only). The portal looks frozen. |
| With `--disable-backgrounding-occluded-windows` or `--disable-features=CalculateNativeWinOcclusion`? | Fully live: 147–169 frames in 3 s, and the portal keeps pace. Hence the one-time tip. Electron apps (VS Code, Teams, Slack) use the same window class and very likely behave the same — untested. |

## Not done (yet)

- **Title-bar right-click "Portal" entry.** Adding an item to another app's system menu is easy, but catching
  the click needs a hook DLL loaded into other processes, built per architecture (x64, ARM64, x86), and AV
  tools dislike that. It also wouldn't appear in apps that draw their own title bar (Chrome, VS Code,
  Terminal, UWP). The hotkey and the window finder cover the same need.
- **Click forwarding** as an opt-in for simple Win32 apps.
- **Borrow placement.** A borrowed window keeps its own position; it isn't moved to where the portal was.
- **Auto-hiding chrome** (title strip only on hover).
