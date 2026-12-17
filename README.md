<h1 align="center">Hypertree</h1>
<p align="center">
 <img src="./landing-icon.png" width="150" />
</p>

<p align="center">
<strong>4D chess of virtual desktops.</strong>
</p>

<br>

Hypertree is a **Windows** tray app that gives a task — a git worktree, a feature, a
side quest — its own **branch**: a named set of virtual desktops that hangs _below_ an
anchor desktop. Your day-to-day desktops stay on the usual horizontal axis. `Ctrl+Alt+↓`
_dives_ into a branch, you work as normal, `Ctrl+Alt+↑` _surfaces_ back out — landing
exactly where you left off.

So switching context stops meaning "hunt through a wall of lookalike windows."

### At a glance

- **Dive and surface** — drop into a branch's desktops and climb back out with a keystroke; a flash of the map shows where you landed.
- **A map of everything** — one overlay of every desktop and branch, with **blue** marking where you are and a live preview of what each action would do.
- **Find any window** — type part of a window's title or app and jump straight to it, on whichever desktop it lives.
- **Move windows across desktops** — pick up the windows on the current desktop, navigate to the destination, and drop them there.
- **Reusable branches** — save a branch recipe as a template, or snapshot the whole arrangement as a layout you can restore later.
- **Your desktops stay yours** — Hypertree only ever tears down desktops it created; the ones you made by hand are never touched.
- **Stays out of the way** — lives in the tray, remembers your branches across restarts, and can start when you log in.

## Installing

```powershell
irm https://raw.githubusercontent.com/ArcticGizmo/hypertree/main/install.ps1 | iex
```

That's the whole install. No admin rights (it lands in `%LocalAppData%\Hypertree\`), a Start Menu shortcut
and a normal uninstaller in Settings → Apps, and Hypertree starts in the tray when it's done. The install
folder goes on your **per-user PATH**, so `htree` resolves in any *new* terminal — already-open ones need
restarting. Every update after this is in-app: right-click the tray icon → **Check for updates**.

What the script does, in order: resolves the latest release, fetches `SHA256SUMS.txt` and the installer
for your machine (`Hypertree-win-arm64-Setup.exe` on ARM64 Windows, `Hypertree-win-Setup.exe` everywhere
else), **checks the installer against the manifest and deletes it rather than run it on
any mismatch**, then hands off to the installer. It's [`install.ps1`](install.ps1) in this repo — read it
before piping it into your shell, the same as you should with any installer.

Because PowerShell rather than a browser does the downloading, nothing is tagged with the mark-of-the-web —
so this route never hits the **"Windows protected your PC"** SmartScreen wall.

Pin a version instead of taking the latest:

```powershell
$env:HYPERTREE_VERSION = '0.3.4'; irm https://raw.githubusercontent.com/ArcticGizmo/hypertree/main/install.ps1 | iex
```

### Windows on ARM

Hypertree ships a native ARM64 build alongside the x64 one, and the one-liner picks it on an ARM64 PC by
reading the machine's architecture (not the shell's, so it gets it right even from an emulated x64
terminal). Each build updates itself on its own release channel, so an ARM64 install stays ARM64. To put
the x64 build on an ARM64 PC anyway (it runs under emulation):

```powershell
$env:HYPERTREE_ARCH = 'x64'; irm https://raw.githubusercontent.com/ArcticGizmo/hypertree/main/install.ps1 | iex
```

An x64 copy installed on an ARM64 PC before the ARM64 build existed keeps updating to x64. To move it to the
native build, exit Hypertree (tray → Exit), re-run the one-liner, and answer **Yes** when the installer
offers to overwrite the existing installation. That replaces `%LocalAppData%\Hypertree` wholesale, which
holds only the app itself. Your branches, layouts and settings live in `%APPDATA%\hypertree` and are kept.

### Installer by hand

Prefer to click things: download `Hypertree-win-Setup.exe` (or `Hypertree-win-arm64-Setup.exe` for an
ARM64 PC) from the
[latest release](https://github.com/ArcticGizmo/hypertree/releases/latest) and run it. Identical install,
identical self-updates.

A browser download *is* tagged with the mark-of-the-web, so SmartScreen shows the blue **"Windows protected
your PC"** dialog — click **More info → Run anyway**, or use the one-liner above and skip it. To check the
download against the release's `SHA256SUMS.txt` yourself:

```powershell
$want = (Select-String -Path SHA256SUMS.txt -Pattern 'Hypertree-win-Setup.exe').Line.Split()[0]
(Get-FileHash Hypertree-win-Setup.exe -Algorithm SHA256).Hash -eq $want   # True
```

## How it works

Windows already has virtual desktops in a single horizontal row. Hypertree adds a
**second axis**: a _branch_ is a stack of desktops that lives below an anchor on that
row. You keep working in real Windows desktops the whole time — Hypertree just gives
them structure and a fast way to move between them.

- **`Ctrl+Alt+↓` / `Ctrl+Alt+↑`** dive into and surface out of the branch below where you are.
- **`Ctrl+Alt+←` / `Ctrl+Alt+→`** move along the current row.
- Each jump **flashes the map** and holds it while you keep the chord down, so you see the move before it fades. Hypertree remembers where you came from and floats it to the top of the jump list, so hopping back is one keystroke.
- By default the **first dive or surface just brings the board up** — you look before you leap into another branch. Keep the modifiers held and press again to move. (Left/right within a row moves straight away — you can already see the row.) Turn it off in **Settings → Navigation**.

(Every shortcut is rebindable — the defaults avoid `Win+Ctrl+Arrow`, which Windows
reserves for its own desktop switch.)

## Features

### Navigation

- Dive / surface / move-left / move-right on `Ctrl+Alt+Arrow`, driving the whole desktop tree from the keyboard.
- The board flashes on every jump and stays up while the chord is held — a hold-to-keep preview, not a blink.
- **Show before moving** (on by default): the dive/surface press that raises the board doesn't also move you, so you get your bearings first before changing branches; every press after it, while the board is still up, navigates as usual. Left/right moves within a row are never delayed.
- The desktop you came from is remembered and offered first, so returning is instant.

### The map

- **`Ctrl+Alt+M`** opens the map — the whole arrangement, with blue marking where you are (also **Open map** in the command palette).
- On the map: **`r`** renames a desktop, **`n`** adds one, **`Del`** removes a desktop and **`Shift+Del`** removes a whole branch — each behind a confirm.
- The map is also where you **rearrange**: **`Ctrl+Arrow`** moves the selected desktop along its row or into the branch above/below, and **`Shift+↑↓`** re-slots the selected branch in the stack. Both work by mouse too — drag a desktop between branches, or drag a branch box to move it.
- Every card previews its result before you commit — a jump highlights where you'd land; a template shows the branch it would build.
- A **metro-map style** draws the whole tree as a transit diagram — each timeline a coloured line, each desktop a station, and a green "you are here" train marking where you stand. It's a whole-app appearance choice (**Settings → Appearance**, or press **`v`** on the map): once on, it shows *everywhere* a board appears — the flash, the map, card previews and the move flow — and the map stays fully interactive (click, double-click to switch, drag to rearrange). (Design notes: [docs/design/metro-map.md](docs/design/metro-map.md).)
- A **spatial map** is a second *model* of the same desktops, swapped to with **`Tab`** (or **Settings → Appearance → Map model**). Instead of a vertical stack of rows, desktops become **rooms** you place anywhere on a 2-D grid, and branches become logical, stable-coloured **groups**. Move a room (**`Ctrl+Arrow`** or drag), its contiguous **block** (**`Ctrl+Shift+Arrow`** or **`⇧`-drag**), or a whole group (select it with **`g`**); recolour groups from the **`Shift+G`** panel; **`t`** tidies drifted groups back together (reuniting scattered pieces without disturbing their shape), **`Ctrl+Z`** undoes it. Deleting a room leaves its spot empty rather than reshuffling. It's the same arrangement seen a different way — swapping changes nothing about your desktops. (Design notes: [docs/design/spatial-map-plan.md](docs/design/spatial-map-plan.md).)
- **`h`** on the map cycles its **view** — flat, hyperbolic, vortex, fisheye, Riemann sphere, ripple. Whichever you pick is also what cards (rename, new branch, delete…) and the move-windows flow draw behind them. In the curved views labels always stay upright, however the picture is turned.
- The **hyperbolic view**: your rooms laid on the {4,5} tiling of the hyperbolic plane (squares, five round every corner) in the Poincaré disk, each room warped onto its curved tile so they tessellate edge to edge and shrink toward the rim. A flat grid can't sit on hyperbolic tiles exactly — right, down, left, up doesn't bring you home — so the layout is walked out from the room you're centred on: along its row, then down each column. Your four grid neighbours always share an edge with you; the empty tiles between are the hyperbolic plane's extra room. Moving along a row slides the whole disk; moving between rows re-hangs the other rooms, which swing into place. **`q`/`e`** quarter-turn the disk (**`⇧`** for a nudge) and each tile's windows turn with it; the arrows follow the turn so **`↑`** always heads up the screen. Rooms can't be dragged in a curved view — cycle back to the flat map for that.
- The **vortex view** pushes the grid through the complex exponential: rows become rings, each one bigger than the one inside it, spiralling down into the centre forever; columns become spokes. Your room sits at the bottom of the middle ring. Stepping along a row spins the vortex and stepping between rows zooms one ring — a Droste effect, and since exp turns every grid shift into a single rotate-and-zoom, nothing ever re-hangs. **`q`/`e`** turn it.
- The **fisheye view** magnifies your room and squeezes the rest of the (infinite) grid toward the rim of a lens; **`+`/`−`** set the magnification.
- The **Riemann sphere view** wraps the grid onto a globe by inverse stereographic projection: every row and column becomes a circle through one point, ∞, which you can see. **`w`/`s`** swing ∞ toward or away from you; **`q`/`e`** turn it.
- The **ripple view** is the flat map underwater: every move or turn drops a ripple where you land, which spreads, wobbles the rooms it passes, and fades until the water is still.

### Finder & command palette

- **`f`** or **`Ctrl+F`** (from the map) opens the window finder: a grid of live thumbnails of every window on every desktop, each captioned with its app and the desktop/branch it's on. Type to filter by title, app or desktop, arrow to a window, and **`Enter`** (or a click) switches to that desktop and focuses the window, restoring it if minimised. **`Ctrl+`/`Ctrl−`** size the thumbnails, shared with move/pull windows.
- The command palette (`Ctrl+Alt+P`) gathers everything — find a window, jump to (or create) a desktop, open the map, manage templates and layouts, reach settings, or quit — each with the live map behind it.
- **`p`** opens it from the map, and `Ctrl+Alt+P` does the same while the map is up: the palette opens *over* the map, so `Esc` (or another `Ctrl+Alt+P`) pops back to the map rather than closing it.

### Move windows

- **`m`** on the map picks up every window on the current desktop; navigate to the destination and drop them in one move.

### Branches, templates & layouts

- A **branch** is a named set of desktops hanging below an anchor — build one from the branch card, naming it and the desktops it holds.
- **Templates** are reusable branch recipes that pre-fill the desktop set, so you stop retyping the same one.
- **Layouts** snapshot the whole desktop-and-branch arrangement under a name; restore it later, or reset back to a single clean desktop.

### The desktop-name pill

- A persistent pill over the taskbar names the desktop you're on — prefixed with the branch name, in the branch's colour, when you're inside one.
- It auto-hides while the cursor is near it, so the taskbar underneath stays clickable.

### The command line — `htree`

A small console companion that ships beside the tray, for driving Hypertree from a shell or wiring it
into other tools.

```
htree status            # where you are now      ->  perch/docs
htree list              # the stack, top to bottom, main in its slot
htree list --all        # …expanded to every desktop
htree goto perch        # jump to a branch, at its resume desktop
htree goto perch/docs   # …or to a named desktop on it
htree watch             # stream your position as it changes
htree map               # open the map, framed on where you are
```

- `status` is cheap enough to sit in a **shell prompt** — it reads one small file and exits, with no
  round trip to the tray. `htree help` has ready-made PowerShell and bash snippets.
- `--json` on any command, and **exit codes** on all of them (`0` done, `1` no tray, `2` unknown target,
  `3` bad usage, `4` the tray refused), so scripts can branch on what happened.
- Branch names match exactly, then case-insensitively, then by unique prefix — so `htree goto pe` works.
  An **ambiguous** name is refused rather than guessed at, and lists the ids to pick from.
- Reads come from `%APPDATA%\hypertree\status.json`, which the tray keeps current — **including switches
  made outside Hypertree**. Only `goto` and `map` talk to the tray, over a per-session named pipe.
- Installing adds the install directory to your **per-user PATH**, so `htree` and `hypertree` both resolve
  anywhere; uninstalling removes it again. No elevation needed, and terminals already open need
  restarting to see it.

### Changelog

- After the version changes, a **"what's new"** window lists just the releases since the one you were last on.
- View the full changelog any time from **Settings → Changelog**, and turn the post-update pop-up off there (or from the window itself).

### Settings & tray

- Lives in the system tray: **left-click** for the command palette, **right-click** for the menu, with the running version in the header.
- Settings covers **start-on-login**, the **desktop-name pill**, the **map style** (board vs. metro), **show-before-moving**, **rebinding every hotkey** (click a shortcut, press the new combination), and the changelog options.
- **One copy at a time** — launching Hypertree again while it's already in the tray opens the running one's command palette instead of starting a rival that would fight it for the hotkeys.
- Branches, layouts, and settings persist under `%APPDATA%\hypertree`; a missing or corrupt file falls back to defaults rather than blocking startup.

## Running it

Hypertree is **Windows-only**. Install it with the [one-liner above](#installing), or run it from source
with the **.NET 10 SDK**:

```
run.bat
# or: dotnet run --project src/Hypertree.App/Hypertree.App.csproj
```

Either way it starts in the tray. Turn on **Settings → Startup → "Start Hypertree when I log in"**
to have it come back with Windows.

> **Note:** virtual-desktop control on Windows has no supported public API and shifts
> between builds — it's the one genuinely load-bearing primitive here. If a Windows
> update ever breaks switching or moving desktops, that's the first place to look.

## Development

The solution splits into four projects so the navigation logic stays OS-free and testable:

| Project | What it is |
|---|---|
| `Hypertree.Core` | The UI-free, OS-free navigation model (Model P — dive / surface) and the platform-service _interfaces_. Plain `net10.0`, so it's fully unit-testable against a fake desktop controller. Also owns the two outward-facing contracts: the status file and the control protocol. |
| `Hypertree.Platform.Windows` | The Win32 implementations — virtual-desktop control, global hotkeys, window moving, start-on-login. |
| `Hypertree.App` | The Avalonia tray app: the HUD flash, the map overlay, palettes, prompts, and settings. Composition root is `PlatformServices`. |
| `Hypertree.Cli` | `htree.exe` — a separate console binary, because the tray is a `WinExe` with no console attached. Published ahead-of-time compiled so it starts fast enough to live in a shell prompt. |

Build and test:

```
dotnet build hypertree.slnx
dotnet test  hypertree.slnx
```

To build a real Velopack package locally — the only way to exercise what only exists inside an
installer, namely the PATH entry going on at install and coming back off at uninstall:

```
publish.bat              # pack to releases\
publish.bat --install    # pack, then run the installer
publish.bat 0.2.0        # pack a specific version
publish.bat arm64        # the native ARM64 package (combines with the above)
```

`arm64` packs on Velopack's `win-arm64` channel, as the release's ARM64 leg does
(`Hypertree-win-arm64-Setup.exe`, `releases.win-arm64.json`, ...); x64 stays on the default `win`
channel. Either can be built on either kind of machine, but only the matching one can be installed and run
natively. Each run clears `releases\`, so it holds one architecture's package at a time.

> **`publish.bat --install` installs over any existing Hypertree** — same `packId`, same
> `%LocalAppData%\Hypertree`. Uninstalling afterwards removes it; reinstall from the GitHub releases
> page when you're done. PATH changes don't reach terminals that are already open.

`publish.bat` also writes the `SHA256SUMS.txt` that CI publishes beside each release — the manifest
[`install.ps1`](install.ps1) verifies the installer against before running it. That script is the primary
install path and isn't reachable from the xUnit suite, so it has its own harness; run it after any change
to `install.ps1`, `publish.bat` or the release workflow:

```
powershell -NoProfile -File tools\test-install.ps1
```

It drives `install.ps1`'s own functions, serves a real packed artifact out of `releases\` over a loopback
`HttpListener` (so run `publish.bat` first to cover the download path), and holds the whole release
pipeline to **pure ASCII with no BOM** — a UTF-8 em dash in a `.ps1` decodes under Windows-1252 as a curly
quote, which silently terminates the surrounding string and mis-parses everything after it.

> **Publishing `htree`** needs the **Desktop development with C++** workload (native AOT uses the MSVC
> linker, plus the **C++ ARM64 build tools** for an ARM64 `htree`). A plain `dotnet build` doesn't — only
> `dotnet publish -r win-x64` / `-r win-arm64`. CI's `windows-latest` and `windows-11-arm` runners carry
> them, so the release workflow is unaffected. `publish.bat` falls back to an ordinary
> self-contained build when the linker is missing, so local packaging still works — that `htree` starts
> in ~127 ms rather than single digits, which only matters if you've put it in a shell prompt.

`HYPERTREE_STATE_DIR` relocates `%APPDATA%\hypertree` for both binaries — used by the end-to-end CLI
tests to run against a scratch directory rather than a live tray's state.

The UI is [Avalonia](https://avaloniaui.net/). To render a design surface to PNG without
launching the tray:

```
dotnet run --project src/Hypertree.App -- --shot captures
```

### Icons

The logo lives in a single source-of-truth vector file, [`hypertree.svg`](./hypertree.svg).
Every raster asset — the tray icon, the `.exe` icon, the in-app logo, and this README's
header — is generated from it, so there's only one file to edit.

After changing `hypertree.svg`, regenerate and commit the results:

```
powershell tools/gen-icons.ps1   # PowerShell
tools\gen-icons.cmd              # cmd
# or directly: dotnet run --project tools/IconGen
```

This writes `src/Hypertree.App/Assets/icon.png`, `src/Hypertree.App/Assets/icon.ico`
(multi-resolution), `src/Hypertree.App/Assets/tray.png` (32 px, for the tray), and `landing-icon.png`.

### Docs

- **[docs/PLAN.md](docs/PLAN.md)** — the design source of truth: decisions, open questions, milestones.
- **[docs/IMPLEMENTATION.md](docs/IMPLEMENTATION.md)** — the build plan: how the milestones map onto engineering phases.
- **[docs/design/p-vs-q.html](docs/design/p-vs-q.html)** — an interactive walkthrough of the two navigation models we compared (open in a browser). Model P won.
- **[CHANGELOG.md](CHANGELOG.md)** — what's landed, release by release.
