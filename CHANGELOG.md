# Changelog

All notable changes to Hypertree are documented here.
Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

---

## [Unreleased]

---

## [v0.5.13] - 2026-12-17

### Portals

- `Ctrl+Alt+K` opens a portal of the active window: a live view of it on every desktop. Press again to close.
- `Ctrl+Enter` in the window finder opens a portal instead of going to the window.
- "Open a portal…" in the command palette portals any window.
- Click a portal to use its window here; it goes home when you click away or switch desktop.
- Jump to source switches to the window and spotlights it, dimming everything else.
- Drag over the view to crop; the reset button, or `R` while cropping, undoes it.
- Drag to move and edges to resize; moves snap to screen edges, corners and the taskbar. `Shift` moves freely.
- Double-click the title strip for full screen; `Esc` goes back.
- Right-click for crop to content, fit, actual or half size, move to corner and always on top.
- Portals hide while the map is open and reopen after Hypertree restarts.
- Chrome, Edge and apps built on them freeze in a portal unless started with `--disable-backgrounding-occluded-windows`; a one-time tip says so.

---

## [v0.5.12] - 2026-12-17

### Windows on ARM

- Native ARM64 build: an ARM64 PC no longer runs Hypertree under x64 emulation.
- The install one-liner picks the ARM64 build on an ARM64 PC, even from an x64 terminal.
- `HYPERTREE_ARCH=x64` forces the x64 build.
- Each build updates on its own channel, so an ARM64 install stays ARM64.

### Settings

- A sidebar with General, Appearance, Navigation, Shortcuts, and About & updates pages.
- Options sit in cards, each with its explanation beside its control.
- Shortcuts show as keys, grouped into moving around and opening things.
- Click a shortcut, press the new combination, then Save; Cancel keeps the old one.
- A combination another shortcut already uses can't be saved.
- × leaves a shortcut unset, freeing that combination for other apps.
- Dive and surface are now listed as Down and Up.
- About shows version, architecture, update channel and install type, with a button to copy them.
- An x64 copy on an ARM64 PC says it runs under emulation and how to move to the native build.
- A dot on About while an update is waiting.

### Removed

- The back, forward and back & forth shortcuts (`Ctrl+Alt+A`, `Ctrl+Alt+S`, `Ctrl+Alt+Q`).
- The peek shortcut (`Ctrl+Alt+Space`); `Ctrl+Alt+M` opens the map instead.
- Saved rebindings for these are ignored, so the combinations are free.

---

## [v0.5.11] - 2026-12-09

### Fixed

- No crash when explorer.exe crashes or restarts.
- A message in the middle of the screen says Hypertree is waiting while Explorer is down.
- Reconnects the moment Explorer is back, and pins the taskbar pill and switcher to every desktop again.

---

## [v0.5.10] - 2026-11-27

### Fixed

- Tray icon stays sharp at 125 % and 175 % display scale.

---

## [v0.5.9] - 2026-11-10

### Window finder

- `f` / `Ctrl+F` on the map finds a window: pick one to switch to its desktop and focus it, restored if minimised.
- Windows show as live thumbnails captioned with their app, branch and desktop; type to filter by any of them.
- "Find window…" in the command palette; "Jump to desktop…" stays there for desktops.

---

## [v0.5.8] - 2026-11-02

### Map views

- `h` on the map cycles its view: flat, hyperbolic, vortex, fisheye, Riemann sphere and ripple.
- Hyperbolic lays rooms on the {4,5} tiling in a Poincaré disk, shrinking toward the rim.
- Vortex turns rows into rings spiralling into the centre and columns into spokes.
- Fisheye magnifies your room and squeezes the rest of the map into a lens.
- Riemann sphere wraps the map onto a globe where every row and column meets at ∞; `w`/`s` swing ∞ toward or away.
- Ripple shows the flat map under water, rippling from wherever you move.
- `q`/`e` quarter-turn a curved view (`⇧` for a nudge); the arrows follow the turn and labels stay upright.
- Cards opened from the map and the move-windows flow draw over the current view.

---

## [v0.5.7] - 2026-10-13

### Added

- `htree map` opens the map framed on the current desktop, so other tools can summon it.

### Changed

- `Enter` or double-click on a room jumps there and closes the map; picking the room you're on closes it too.

---

## [v0.5.6] - 2026-08-24

### Added

- Restore my window layout automatically — an opt-in setting (Settings → Monitors) that puts windows back in place on redock instead of raising the "Restore your window layout?" notification.

### Fixed

- Switching desktops no longer flashes unrelated windows' taskbar buttons — activation is granted outright rather than demoted to a "needs attention" flash.

---

## [v0.5.5] - 2026-08-13

### Fixed

- Clicking a group name lands on the desktop you last settled on there — `Ctrl+Alt+Arrow` passing through a group on the way elsewhere no longer moves its resume point.

---

## [v0.5.4] - 2026-08-11

### Changed

- `b` — a new branch made from the map lands in the free space beside the current room as a horizontal strip, with the selection on its first desktop.
- `Del` / `Shift+Del` — the map dims every other room while a delete confirm is open, so what's being removed is unmistakable.

---

## [v0.5.3] - 2026-08-11

### Changed

- Empty desktops (no windows) dim further on the spatial map, so populated rooms carry the eye.

---

## [v0.5.2] - 2026-08-10

### Changed

- `m` — the move-windows destination picker now shows the spatial map; arrow a cursor to any room and `Enter` drops the windows there.
- Picking a destination no longer switches desktops as you navigate — you stay on the origin until the windows land.

---

## [v0.5.1] - 2026-08-10

### Changed

- `Ctrl+Alt+Arrow` on the spatial map picks a room lined up on the pressed axis before any diagonal — a diagonal is only chosen when nothing sits straight that way.

---

## [v0.5.0] - 2026-08-10

### Changed

- Rooms on the spatial map dim by focus — the selected room stays brightest, its groupmates a notch down, other groups dimmer still.

### Fixed

- Clicking a room on the spatial map no longer drops the click or flickers the cursor between hand and arrow.
- The metro map's selection ring sits centered on its station dot.
- Changing a setting no longer resets the map zoom, picker zoom, or legend.
- `htree` reports an unknown option instead of silently ignoring it — `htree status --jsonn` exits with an error.
- `HYPERTREE_STATE_DIR` redirects all of Hypertree's state, not just the status file, and state writes are atomic.

---

## [v0.4.2] - 2026-08-09

### Added

- `Ctrl`+`+` / `Ctrl`+`−` scale the window thumbnails in the move and pull pickers, so near-identical windows are easier to tell apart; `Ctrl+0` resets to 100%. Persisted across sessions.
- A top-left legend in the pickers shows the zoom keys and the current scale.

---

## [v0.4.1] - 2026-08-09

### Changed

- The desktop label is a placement dropdown in Settings — dock the pill to any corner or edge (top/bottom, left/center/right), or Off. Off is now the default; an existing on label moves to bottom center.

---

## [v0.4.0] - 2026-08-08

### Added

- **The map is now a 2-D spatial map.** Desktops are **rooms** you place anywhere on a grid and they stay put; branches are stable-coloured **groups**, drawn as merged "tetris" hulls.
- `Ctrl`+arrows (or drag) move a room; `Ctrl+Shift`+arrows (or `⇧`-drag) move its contiguous block; a selected group moves as one.
- `g` sets a room's group — pick an existing one or create it; `Shift+G` opens the groups-and-colours panel, where a palette pick sticks to the group.
- `t` tidies drifted groups back into rigid blocks and packs them apart; `Ctrl+Z` undoes it.
- `Del` removes a room and leaves its cell empty; `Shift+Del` removes a group.
- `Ctrl+Alt+Arrow` navigates the map — the nearest room in that direction — and the flash shows the same board.
- `+` / `−` zoom the map and `0` resets, persisted across sessions and applied wherever the map is drawn.
- Off-screen rooms get a border arrow in their group colour pointing the way.
- `l` toggles the key legend, remembered across sessions.

### Changed

- The row/list map model is gone — the spatial map is the only map.
- Rooms render in the current **Map style** (Board / Metro / ASCII), cycled with `v`.
- A move that would leave the current group raises the board first (dive/surface); moves within a group go straight away.
- Two rooms on one cell show an overlap marker instead of shoving your layout around.
- Saved layouts remember room positions and group colours; the Layouts palette previews the spatial board. Older layouts restore to the derived rows as before.
- The legend lists each `Shift` shortcut on its own line.
- Larger map text.

---

## [v0.3.15] - 2026-08-07

### Fixed

- The map keeps a row of breathing room above and below the selected desktop, so the top and bottom branches no longer sit flush against the screen edge.

---

## [v0.3.14] - 2026-08-07

### Fixed

- The map dimming stays dark to the edges, so overflowing branches no longer sit on a washed-out gap at the bottom.

---

## [v0.3.13] - 2026-08-06

### Fixed

- **`Shift+Delete`** removing a branch now clears its desktops at once; they no longer linger on main before disappearing the next time the map opens.

---

## [v0.3.12] - 2026-08-06

### Added

- **Monitor layout restore** — undock and your window arrangement across monitors is remembered; redock and a notification offers to put the windows back on the right screens, only when they're actually out of place, and names how many will move.
- Restoring puts maximised windows back across monitors, keeps your focus where it is, and covers the shuffle with a brief "Restoring positions" screen.

---

## [v0.3.11] - 2026-08-05

### Fixed

- The main timeline holds its place at the top of the stack instead of drifting to follow the active branch; a branch you moved above main still loads where you left it.

---

## [v0.3.10] - 2026-08-05

### Added

- **Branch switcher** — a floating, draggable panel listing every branch in map order, each showing the desktop a click jumps to; the desktop chip picks another when a branch has several. Collapse it to a logo bubble from its header or **`Ctrl+Alt+W`**, and right-click for **Exit**. Off by default (**Settings → Switcher**). Borrowed from Perch's "click to switch".

### Fixed

- Changing any setting no longer wipes your saved **custom launcher commands**.

---

## [v0.3.9] - 2026-08-05

### Added

- **`Shift+M`** on the map pulls windows from other desktops onto the current one — the mirror of `m` (move away). A grid shows everything running elsewhere, each card naming its desktop; `Space` ticks, `Enter` pulls.

### Changed

- The move and pull grids gained a **search box** — filter windows by title, process, or desktop as you type.
- Bigger window thumbnails in both grids, so a wall of near-identical terminals is tellable apart.

### Fixed

- Start-at-login only ever registers the installed copy now, so an update can't leave login relaunching an old version that then reports itself a "dev build".
- A start-at-login entry left pointing at a previous install location self-heals the next time Hypertree runs.

---

## [v0.3.8] - 2026-08-04

### Changed

- On the map, **`Shift+R`** renames the selected **branch** (a no-op on main); `r` still renames the desktop.
- On the map, **`Shift+↑/↓`** now re-slots the **main timeline** too, not just branches — sink main below a branch or lift it above one.

---

## [v0.3.7] - 2026-08-01

### Added

- **Application launcher** — `Ctrl+Alt+O` opens a spotlight over your installed apps, each with its real icon; type to filter, Enter to launch. Covers both classic desktop apps and packaged / Store apps (Windows Terminal, Calculator, …), the same set Windows Search shows.
- `o` opens the launcher from the map — Esc pops back to it.
- **Custom commands** — save your own launcher entries (an app, file, folder, or URL, with optional arguments and working directory) in the launcher's "Custom commands…" screen; they sit above the discovered apps.
- `Command…` in the launcher runs a one-off shell command, like Win+R. Only this explicit entry runs typed text, so filtering the list never launches anything by accident.
- The launcher chord is rebindable in Settings.

---

## [v0.3.6] - 2026-07-30

### Added

- **Navigation history** — `Ctrl+Alt+A` / `Ctrl+Alt+S` step back and forward through the desktops your navigation landed on. One crumb per completed gesture or jump, not every step in between.
- `Ctrl+Alt+Q` bounces between your two most recent desktops — press to hop over, press again to hop back.
- All three chords are rebindable in Settings.
- The map shows the trail top-right as a small history queue: the entry you're standing on highlighted, entries you've stepped back past dimmed.

### Removed

- The settings cog on the map — settings stay reachable from the tray menu and the command palette.

---

## [v0.3.5] - 2026-07-30

### Added

- **One-line install** — a PowerShell one-liner from the README installs Hypertree without admin rights, and puts `htree` on your PATH.
- Installing that way skips the **"Windows protected your PC"** SmartScreen dialog, since nothing tags the download with the mark-of-the-web.
- The installer is verified against the release's `SHA256SUMS.txt` and deleted rather than run on any mismatch.
- Every release now publishes a `SHA256SUMS.txt` manifest covering its assets, so a download can be checked by hand.

---

## [v0.3.4] - 2026-07-30

### Changed

- **`n` on the map creates the desktop in the selected row** — the branch you're looking at, not always the main timeline.
- The new tile lands at the end of that branch, and the selection homes onto it ready to rename.
- A branch desktop takes the branch's `branch · name` prefix in Windows; its tile keeps the bare name.

---

## [v0.3.3] - 2026-07-28

### Changed

- **Navigating no longer flashes the desktop you're landing on** — the backdrop goes up before the switch instead of after it, so the destination is never presented uncovered.
- **The navigation flash fades in and out** instead of snapping on and vanishing in one frame. Independent of "Animate navigation moves", which governs the directional wipe.
- **Dismissing the board no longer punches the screen back to full brightness** — it eases away, which is what flashed even when you weren't changing desktops.
- **A held run of moves no longer pulses the backdrop** — the dim stays put once the board is up.

---

## [v0.3.2] - 2026-07-28

### Changed

- **Checking for updates no longer takes over the screen** — it reports through Windows notifications instead of a card that dimmed the desktop and swallowed clicks.
- **One notification per check**: it says it's checking, then updates in place with the result.
- **Click an "Update available" notification** to download it and restart.
- **The tray menu offers "Update now — vX"** once a check has found a release, matching the command palette.
- **Settings → Updates raises the same notifications**, and still shows the detail inline.

---

## [v0.3.1] - 2026-07-28

### Added

- **`p` on the map opens the command palette** and **`f`** the finder — bare letters alongside `r`/`n`/`b`/`m`/`v`. Both open over the map, so `Esc` pops back to it.

### Changed

- **`Ctrl+Alt+P` while the map is open now works like `p`**: the palette opens over the map instead of replacing it, so backing out returns you to the map. A second press closes it the way `Esc` does.

---

## [v0.3.0] - 2026-07-28

### Added

- **ASCII map style**: a terminal look for the whole board — each desktop a monospace box-drawing
  card, timelines joined by an ASCII spine, and a blinking block cursor on the desktop you're on.
  Pick it under **Settings → Appearance → Map style**, or cycle **board → metro → ASCII** with
  **`v`** on the map. Like the other styles it applies everywhere a board is drawn, and it's now
  the default for new installs (your saved choice is kept).
- **Metro-map style**: draw the whole desktop tree as a transit diagram — each timeline a coloured line, each desktop a station, a green "you are here" train marking where you stand. Turn it on in **Settings → Appearance** or flip it with **`v`** on the map; it's a whole-app choice that applies everywhere a board is drawn (the flash, the map, previews, the move flow), and the map stays fully interactive in it (click, switch, drag-rearrange). (See `docs/design/metro-map.md`.)

### Changed

- **The map no longer slides under you as you move.** Both map themes (board and metro) now
  render through one shared layout + camera, so they behave identically: navigating or
  moving the selection walks the cursor across a **stationary** map, and the map only pans —
  by the minimum needed, leaving a marker and a half of context — when the selection reaches a screen
  edge. Move back and it holds still. The board and metro views now align the same way (each
  timeline starts at its first desktop, joined by a spine on the left), and the transient
  flash shares the same camera, so opening the map lands exactly where navigation left it.
  (Design: `docs/design/scene-camera.md`.)
- **`Ctrl+Alt+M` now opens the map** instead of starting the move-windows flow. The map is the surface you reach for far more often, so it gets the dedicated hotkey; move-windows stays a keystroke away as **`m`** on the map. (A rebind you'd set for move-windows in an earlier version is preserved.)
- **Settings apply immediately.** The Save/Cancel buttons are gone — every toggle and rebind takes effect and persists the moment you make it. Close the window (or press Esc) when you're done.
- The settings window scrolls instead of overflowing when it's taller than the screen.
- The overlay's dimmed backdrop now carries a soft **vignette** — darker under the centred board, fading to the usual dim at the edges — so the board (and especially the metro map's thin coloured lines) keeps its contrast over a bright or busy desktop behind it. The transient navigation flash now shares this same backdrop, so it reads at the same weight as the full map.
- **"Show the board before moving" now applies only to diving and surfacing** (the up/down moves between branches), where landing among a fresh set of desktops is disorienting. Moving left/right within a row — which stays in view — now moves immediately instead of costing a reveal press.

### Fixed

- **A desktop switch now hands focus to the destination.** Jumping used to leave the desktop you came from as an invisible, cloaked foreground window that swallowed keystrokes and blocked other tools — single-instance apps, tray launchers, IDE reveal — from focusing their windows until you clicked something. Hypertree now activates a window on the desktop you land on, the way the OS's own switcher does.
- **Settings persist across restarts again.** The settings file is written with string-named enums, but was read back without the matching converter — so once any enum value was present in it (now always, since the map style is stored there) the whole file failed to parse and *every* setting silently reverted to its default on the next launch. Reads now use the same options as writes. (This latently affected saved hotkey rebindings too.)

---

## [v0.2.2] - 2026-07-27

### Added

- **Animated navigation moves**, on by default: a soft gradient wipe passes in the direction you moved — left/right along a row, up/down to dive or surface.
- **Peek at the board** with `Ctrl+Alt+Space` (rebindable): raises the flash where you are and holds it while the modifiers stay down, without moving.
- Pick which edge the wipe starts from in **Settings → Navigation** ("Sweep from the leading edge").
- Turn the wipe off in **Settings → Navigation**; it also follows the Windows *Show animations* setting.

---

## [v0.2.1] - 2026-07-27

### Added

- **Show the board before moving**, on by default: the first `Ctrl+Alt+Arrow` raises the board instead of moving — keep the modifiers held and press again to jump.
- Turn it off in **Settings → Navigation** to move on every press, as before.

---

## [v0.2.0] - 2026-07-27

### The command line

- `htree` drives Hypertree from any terminal, installed alongside the tray and on your PATH.
- `htree status` prints where you are, as `branch/desktop` — cheap enough to sit in a shell prompt.
- `htree list` shows the stack top to bottom, main in its slot, each row at its resume desktop; `--all` expands every desktop.
- `htree goto my-branch` jumps to a branch, `htree goto my-branch/docs` to a desktop on it. Names match by unique prefix; an ambiguous one is refused, not guessed.
- `htree watch` streams your position as it changes, one line per move.
- `--json` on any command, and exit codes on all of them: 0 done, 1 no tray, 2 unknown target, 3 bad usage, 4 tray refused.

### Changed

- Branches carry a stable id, so a jump can't be misdirected by the stack being reordered underneath it. Existing branches are given one on first launch.
- Hypertree publishes its layout and position to `%APPDATA%\hypertree\status.json` for other tools to read.
- Uninstalling removes the PATH entry it added.
- `HYPERTREE_STATE_DIR` relocates the state directory, for a portable install.

### Fixed

- The taskbar pill follows desktop switches made outside Hypertree — `Win+Ctrl+←→`, Task View — instead of showing where Hypertree last left you.
- Starting up inside a branch shows that branch, not the first desktop on main.

---

## [v0.1.5] - 2026-07-27

### Fixed

- In the map, `↑`/`↓` land on each row's own desktop — the one you last selected there, or the branch's resume point.
- A row the selection steps off keeps its place instead of sliding back to the desktop you're on.

---

## [v0.1.4] - 2026-07-27

### Fixed

- `Ctrl+Alt+Arrow` steps from the desktop you're actually on, even when another app switched you there.
- The flash board centres on that desktop too, instead of on where Hypertree last left you.

---

## [v0.1.3] - 2026-07-26

### Added

- `Shift+↑↓` on the map moves the selected branch up or down the stack.
- `Ctrl+←→↑↓` on the map moves the selected desktop along its row, or into the row above or below.
- Or drag: a desktop by its tile, a branch by its box, with a separator line marking where it lands.
- A branch moved across the main timeline re-slots main with it.
- A desktop dropped on the main timeline keeps that position; the OS desktop order is updated to match.
- Taking a branch's last desktop dissolves the branch, the same as deleting it.

---

## [v0.1.2] - 2026-07-26

### Changed

- Branches you're not in drop the "· resting" tag on the map; their boxes no longer stretch to fit it.
- Desktops are optional on the branch card — a blank list gives one desktop called "default".
- The delete-desktop confirm names the branch a desktop sits in, and says when removing it takes the branch too.

---

## [v0.1.1] - 2026-07-26

### Changed

- One Hypertree per session — a second launch opens the running copy's command palette instead of starting a rival.

---

## [v0.1.0] - 2026-07-26

The first cut of Hypertree — virtual desktops you can dive into and surface out of.

### Navigation

- `Ctrl+Alt+↓` dives into a branch, `Ctrl+Alt+↑` surfaces back out — landing exactly where you left off.
- `Ctrl+Alt+←/→` moves along the current row.
- The board flashes on every jump and holds while you keep the chord down, so you can see where you landed before it fades.
- Hypertree remembers the desktop you came from and floats it to the top of the jump list, so hopping back is one keystroke.

### Branches

- A branch is a named set of desktops that hangs *below* an anchor desktop — your day-to-day desktops stay on the usual horizontal axis.
- Build one from the branch card, typing its name and the desktops it holds.
- Only desktops Hypertree created are ever torn down; your own desktops are never touched.

### Map & overlays

- `Ctrl+Alt+P` opens the command palette — jump to a desktop, open the map, manage templates and layouts, reach settings, or quit.
- The map shows the whole arrangement at a glance, with blue marking where you are; every card previews what its action would do before you commit.
- On the map: `r` renames a desktop, `n` adds one, `Del` removes a desktop and `Shift+Del` removes a whole branch — each behind a confirm.
- `Ctrl+F` opens the finder to jump to any desktop, or create one named whatever you typed.

### Move windows

- `Ctrl+Alt+M` picks up the windows on the current desktop; navigate to the destination and drop them there in one move.

### Layouts & templates

- Save the whole desktop-and-branch arrangement as a named layout and restore it later; "Reset to a single desktop" wipes back to a clean slate.
- Reusable branch templates pre-fill the desktop set when you create a branch, so you stop retyping the same recipe.

### Settings & tray

- Lives in the tray: left-click for the command palette, right-click for the menu, with the running version in the header.
- Settings covers start-on-login, the desktop-name pill over the taskbar, and rebinding every global hotkey — click a shortcut and press the new combination.
- A persistent pill names the desktop you're on (in the branch's colour inside a branch) and auto-hides near the cursor so the taskbar stays clickable.

### Plumbing

- Branches, layouts and settings persist under `%APPDATA%\hypertree`; a missing or corrupt file falls back to defaults rather than blocking startup.
- Tray-only lifecycle — Hypertree outlives its windows and only ever closes on an explicit exit.
