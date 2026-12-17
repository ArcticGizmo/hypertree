using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Hypertree.App.Ipc;
using Hypertree.App.Status;
using Hypertree.App.Updates;
using Hypertree.App.Views;
using Hypertree.Changelog;
using Hypertree.Desktops;
using Hypertree.Ipc;
using Hypertree.Layout;
using Hypertree.Platform;
using Hypertree.Scopes;
using Hypertree.Settings;
using Hypertree.Spatial;
using Hypertree.Store;
using Hypertree.WindowLayout;

namespace Hypertree.App;

public sealed partial class App
{
    // Navigate. While the map overlay is open it stays open (its windows are pinned across the
    // desktop switch) and re-homes its selection onto the desktop we land on; otherwise the flash shows.
    // <paramref name="mods"/> is the chord's modifier layer — the flash holds while these are down.
    // With "show before moving" on (the default), the press that raises the flash doesn't also move —
    // see <see cref="RevealOnly"/>.
    private void Navigate(NavAction action, HotkeyModifiers mods)
    {
        if (_model is null || _desktops is null) return;
        // The move flow owns the arrows while it's up (its own plain-arrow handlers drive it), so an
        // out-of-habit nav chord mustn't also navigate underneath.
        if (_stage?.Current is MoveContent) return;
        // Something outside Hypertree may have moved us since our last navigation (another launcher
        // jumping to a window, Task View, Win+Ctrl+Arrow). Start this move from where we actually are,
        // not from where our own cursor was left. Mid-gesture it's a no-op — we're already standing on
        // the desktop the previous keystroke switched to.
        _model.AnchorToCurrent();
        // Start of a gesture: remember where we came from (and which modifiers to watch), so releasing
        // them can record it as "last visited". A poll watches for the release (flashing or in the map).
        // On that first keystroke we also snapshot every group's resume point, so groups this gesture only
        // steps through can be rewound on release (a passed-through desktop isn't a resting one).
        bool gestureStart = _gestureFrom is null;
        _gestureFrom ??= _desktops.Current;
        _gestureMods = mods;
        if (gestureStart) _model.BeginGesture();

        bool softMotion = WindowFx.SystemAnimationsEnabled();
        bool animate = _settings.AnimateNavigation && softMotion;
        bool inMap = AnyMapOpen();

        // The direction resolves to the nearest room; "crossing a group" is the analog of a dive/surface —
        // it's what the show-before-moving reveal keys off.
        (int dx, int dy) = DirectionOf(action);
        SpatialScene pre = SpatialScene.From(_model.BuildSpatialSource(), _spatial);
        DesktopId? target = SpatialNavigation.NextInDirection(pre, _desktops.Current, dx, dy);
        bool crossing = target is { } t &&
                        SpatialNavigation.GroupOf(pre, t) != SpatialNavigation.GroupOf(pre, _desktops.Current);

        // A cold press with "show before moving" on only raises the board — it doesn't move (a plain fade,
        // no wipe). It applies to a move out of the current group; a move that stays in it goes straight away,
        // and the map never needs the reveal.
        bool revealOnly = _settings.DisplayBeforeMoving && crossing && !inMap && _hud is { IsVisible: false };

        // Cover the screen BEFORE switching, so the switch happens behind the dim rather than flashing the lit
        // destination desktop for a beat. The map is its own always-up surface, and a reveal doesn't switch.
        if (!inMap && !revealOnly) _hud?.Cover();

        // Apply the move. It reports whether the desktop actually changed (false at an edge / already there),
        // so a move that goes nowhere doesn't play a directional wipe.
        bool moved = !revealOnly && target is { } tid && JumpToId(tid);

        // In the map, the nav chord switches for real and the selection follows; otherwise the flash shows,
        // with the green marker on the gesture origin so direction/distance reads at a glance.
        if (inMap) SyncOpenMapToCurrent();
        else FlashBoard(_gestureFrom, mods, moved ? action : null, animate && moved, softMotion);
        StartGesturePoll();
    }

    private static (int X, int Y) DirectionOf(NavAction action) => action switch
    {
        NavAction.MoveLeft => (-1, 0),
        NavAction.MoveRight => (1, 0),
        NavAction.Surface => (0, -1),
        NavAction.Dive => (0, 1),
        _ => (0, 0),
    };

    // Raise the transient flash on the current spatial arrangement. <paramref name="cameFrom"/> marks the
    // gesture origin with the green "here" outline (null for a plain result/peek flash).
    private void FlashBoard(DesktopId? cameFrom, HotkeyModifiers mods, NavAction? move, bool animate, bool fade)
    {
        if (_hud is null || _model is null) return;
        SpatialScene scene = SpatialScene.From(_model.BuildSpatialSource(cameFrom), _spatial);
        _hud.Flash(scene, _settings.MapStyle, mods, move, animate, _settings.SweepFromLeadingEdge, fade);
    }

    // A double-click / Enter jump from the map: switch to the chosen desktop, record where we came from,
    // then close the map — picking a room is decisive, like creating one (CreateAndGoToDesktop). Picking the
    // room you're already on closes it too (nothing to switch, but the choice is made). A jump that didn't
    // land (the room vanished) keeps the map up, re-homed, so the pick can be made again.
    // (The Ctrl+Alt+arrow chord moves for real inside the map but keeps it open; that's Navigate.)
    private void JumpFromMap(DesktopId target)
    {
        if (_desktops is null || _model is null) return;
        DesktopId from = _desktops.Current;
        JumpToId(target);
        RecordVisit(from);
        if (_desktops.Current == target) _stage?.Dismiss();
        else SyncOpenMapToCurrent();
    }

    private void StartGesturePoll()
    {
        if (_gesturePoll is null)
        {
            _gesturePoll = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
            _gesturePoll.Tick += (_, _) => { if (!ModifierKeys.ModifiersHeld(_gestureMods)) CompleteGesture(); };
        }
        if (!_gesturePoll.IsEnabled) _gesturePoll.Start();
    }

    // The gesture is over once Ctrl+Alt is released: if we actually moved, the desktop we started on
    // becomes "last visited" and the whole gesture lands on the trail as one crumb — the transaction's
    // end point, not every desktop it stepped through.
    private void CompleteGesture()
    {
        _gesturePoll?.Stop();
        // Fold each passed-through group's resume point back to where it rested before the gesture — only
        // the group we came to rest in keeps the cursor this gesture left on it (its new "last visited").
        _model?.EndGesture();
        if (_gestureFrom is { } from) RecordVisit(from);
        _gestureFrom = null;
    }

    // ── Last visited ──

    // One navigation transaction ended: we set out from `from` and settled wherever the OS now says.
    // A no-op when we ended up back where we started. `from` becomes "last visited", which the jump
    // palette surfaces first.
    private void RecordVisit(DesktopId from)
    {
        if (_desktops is null || _desktops.Current == from) return;
        _lastVisited = from;
    }

    // A discrete jump from the spotlight palette: switch, record where we came from, then close the overlay
    // outright — a jump physically moves you, so it's terminal (you don't return to the map behind it).
    private void Jump(Func<bool> doJump)
    {
        if (_desktops is null) return;
        DesktopId from = _desktops.Current;
        doJump();
        RecordVisit(from);
        _stage?.Dismiss();
    }
}
