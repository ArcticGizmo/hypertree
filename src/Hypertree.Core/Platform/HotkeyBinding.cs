namespace Hypertree.Platform;

/// <summary>
/// The rebindable global commands. Each maps to one chord (see <see cref="HotkeyChord"/>); the four
/// navigation commands share the Ctrl+Alt+Arrow default layer, and the palette / move commands sit on
/// the same modifier by default. Kept in Core so both the settings UI and the composition root agree on
/// the set and its order.
/// </summary>
public enum HotkeyCommand
{
    Dive,
    Surface,
    MoveLeft,
    MoveRight,
    // Retired (see Hotkeys.Retired): raised the flash without moving. The member stays so a settings.json
    // that rebound it still deserializes; its binding is ignored.
    Peek,
    CommandPalette,
    OpenMap,
    // Kept for backward compatibility: move-windows no longer has a default chord (it's reached via "m" on
    // the map), but a user who deliberately rebound it still has that override in settings.json, so the
    // member must stay for those bindings to deserialize and register. See Hotkeys.Defaults / ActionFor.
    MoveWindows,
    // Retired (see Hotkeys.Retired): walked the navigation breadcrumb trail back / forward, and flipped
    // between its two newest entries. The trail itself is still recorded and shown on the map. The members
    // stay so a settings.json that rebound them still deserializes; their bindings are ignored.
    UndoNav,
    RedoNav,
    ToggleNav,
    // Open the application launcher: a spotlight over installed apps plus the user's custom commands.
    // Defaults to Ctrl+Alt+O. Appended last so existing settings.json bindings keep deserializing.
    AppLauncher,
    // Collapse the branch switcher to its logo bubble, or expand it back to the full list. Defaults to
    // Ctrl+Alt+W. Only does anything while "Show switcher" is on. Appended last so existing settings.json
    // bindings keep deserializing.
    ToggleSwitcher,
    // Open a portal of the active window (a live, pinned, resizable view of it that follows you across
    // desktops), or close the portal it already has. Defaults to Ctrl+Alt+K. Appended last so existing
    // settings.json bindings keep deserializing.
    Portal,
}

/// <summary>A modifier combination plus a trigger key — the shape a global hotkey registers.</summary>
public sealed record HotkeyChord(HotkeyModifiers Modifiers, HotkeyKey Key)
{
    /// <summary>A human-readable rendering, e.g. <c>Ctrl+Alt+Down</c>.</summary>
    public string Display()
    {
        var parts = new List<string>(4);
        if (Modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        parts.Add(Hotkeys.KeyDisplay(Key));
        return string.Join("+", parts);
    }
}

/// <summary>
/// A persisted override of one command's chord (stored in settings; see <c>AppSettings.HotkeyBindings</c>).
/// Only commands the user has changed are stored — everything else falls back to <see cref="Hotkeys.Defaults"/>.
/// A binding with no modifiers means "unset": the user cleared the shortcut, so nothing is registered for it.
/// That can't collide with a real chord, because a global hotkey always needs a modifier (bare keys are
/// refused when recording).
/// </summary>
public sealed record HotkeyBinding(HotkeyCommand Command, HotkeyModifiers Modifiers, HotkeyKey Key)
{
    /// <summary>True when this override clears the command's shortcut rather than rebinding it.</summary>
    public bool IsUnbound => Modifiers == HotkeyModifiers.None;

    /// <summary>The override that leaves <paramref name="command"/> with no shortcut.</summary>
    public static HotkeyBinding Unbound(HotkeyCommand command) => new(command, HotkeyModifiers.None, default);
}

/// <summary>Static knowledge about the hotkey commands: their order, display names, defaults and key rendering.</summary>
public static class Hotkeys
{
    /// <summary>The commands in the order the settings window lists them (navigation first, then actions).</summary>
    public static readonly IReadOnlyList<HotkeyCommand> Order = new[]
    {
        HotkeyCommand.Dive, HotkeyCommand.Surface, HotkeyCommand.MoveLeft, HotkeyCommand.MoveRight,
        HotkeyCommand.OpenMap, HotkeyCommand.CommandPalette,
        HotkeyCommand.AppLauncher, HotkeyCommand.ToggleSwitcher,
        HotkeyCommand.Portal,
    };

    /// <summary>Commands that no longer exist as hotkeys. Their enum members are kept only so an older
    /// settings.json that rebound one still loads; <c>AppSettings.ResolveHotkeys</c> ignores their bindings
    /// (otherwise the old chord would stay claimed from the OS with nothing behind it), and the settings
    /// window drops them on its next save.</summary>
    public static readonly IReadOnlySet<HotkeyCommand> Retired = new HashSet<HotkeyCommand>
    {
        HotkeyCommand.Peek, HotkeyCommand.UndoNav, HotkeyCommand.RedoNav, HotkeyCommand.ToggleNav,
    };

    /// <summary>The out-of-the-box chords. Ctrl+Alt+Arrow is the nav layer (M0: Win+Ctrl+Arrow is the
    /// native switch); the palette and open-map commands sit on Ctrl+Alt+P / Ctrl+Alt+M. Move-windows has
    /// no default chord (reached via "m" on the map), so it isn't listed here — see <see cref="HotkeyCommand.MoveWindows"/>.</summary>
    public static readonly IReadOnlyDictionary<HotkeyCommand, HotkeyChord> Defaults =
        new Dictionary<HotkeyCommand, HotkeyChord>
        {
            [HotkeyCommand.Dive]           = new(NavMods, HotkeyKey.ArrowDown),
            [HotkeyCommand.Surface]        = new(NavMods, HotkeyKey.ArrowUp),
            [HotkeyCommand.MoveLeft]       = new(NavMods, HotkeyKey.ArrowLeft),
            [HotkeyCommand.MoveRight]      = new(NavMods, HotkeyKey.ArrowRight),
            [HotkeyCommand.CommandPalette] = new(NavMods, HotkeyKey.P),
            [HotkeyCommand.OpenMap]        = new(NavMods, HotkeyKey.M),
            [HotkeyCommand.AppLauncher]    = new(NavMods, HotkeyKey.O),
            [HotkeyCommand.ToggleSwitcher] = new(NavMods, HotkeyKey.W),
            [HotkeyCommand.Portal]         = new(NavMods, HotkeyKey.K),
        };

    private const HotkeyModifiers NavMods = HotkeyModifiers.Control | HotkeyModifiers.Alt;

    public static string DisplayName(HotkeyCommand command) => command switch
    {
        HotkeyCommand.Dive           => "Down",
        HotkeyCommand.Surface        => "Up",
        HotkeyCommand.MoveLeft       => "Move left",
        HotkeyCommand.MoveRight      => "Move right",
        HotkeyCommand.UndoNav        => "Back (history)",
        HotkeyCommand.RedoNav        => "Forward (history)",
        HotkeyCommand.ToggleNav      => "Back & forth (history)",
        HotkeyCommand.Peek           => "Peek at the board",
        HotkeyCommand.CommandPalette => "Command palette",
        HotkeyCommand.OpenMap        => "Open map",
        HotkeyCommand.AppLauncher    => "App launcher",
        HotkeyCommand.ToggleSwitcher => "Collapse / expand switcher",
        HotkeyCommand.MoveWindows    => "Move windows",
        HotkeyCommand.Portal         => "Portal the active window",
        _ => command.ToString(),
    };

    /// <summary>Render a trigger key for display: arrows as "Up"/"Down"/…, digits as "0".."9", the rest verbatim.</summary>
    public static string KeyDisplay(HotkeyKey key) => key switch
    {
        HotkeyKey.ArrowUp    => "Up",
        HotkeyKey.ArrowDown  => "Down",
        HotkeyKey.ArrowLeft  => "Left",
        HotkeyKey.ArrowRight => "Right",
        HotkeyKey.Space      => "Space",
        >= HotkeyKey.D0 and <= HotkeyKey.D9 => ((int)(key - HotkeyKey.D0)).ToString(),
        _ => key.ToString(), // letters (A–Z) and function keys (F1–F12) render as their member name
    };
}
