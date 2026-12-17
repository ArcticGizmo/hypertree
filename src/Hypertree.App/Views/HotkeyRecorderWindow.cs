using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Hypertree.Platform;

namespace Hypertree.App.Views;

/// <summary>
/// A small modal that records the next key chord, modelled on ../shrike's: it shows the held modifiers live
/// ("Ctrl + Alt + …") and closes with the chord as soon as it's a valid hotkey. Esc (with no modifier held)
/// or Cancel closes with null. A chord the owner rejects (already used by another command) shows why in the
/// hint and keeps waiting, so the user can try another without reopening.
/// </summary>
/// <remarks>
/// The global hotkeys are suspended while the settings window is open (see <c>App.OpenSettings</c>), which
/// is what lets a currently-bound chord reach this window at all: Windows hands a registered chord to its
/// hotkey before any window sees the keys.
/// </remarks>
internal sealed class HotkeyRecorderWindow : Window
{
    private static readonly IBrush Fg = Palette.InkBrush;
    private static readonly IBrush Dim = Palette.MutedBrush;
    private static readonly IBrush Warn = new SolidColorBrush(Color.Parse("#F0B84E"));
    private const string DefaultHint =
        "Hold Ctrl, Alt, Shift or Win and press a letter, number, arrow, Space or F-key. Esc cancels.";

    private readonly Func<HotkeyChord, string?> _validate;
    private readonly TextBlock _chord;
    private readonly TextBlock _hint;

    /// <param name="command">The command being rebound, named in the title.</param>
    /// <param name="validate">Returns why a chord can't be used (e.g. it's taken), or null to accept it.</param>
    public HotkeyRecorderWindow(string command, Func<HotkeyChord, string?> validate)
    {
        _validate = validate;

        Title = "Record shortcut";
        try { Icon = DevChrome.AppWindowIcon(); } catch { }
        RequestedThemeVariant = ThemeVariant.Dark;
        Width = 400;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Palette.CardBgBrush;

        _chord = new TextBlock
        {
            FontFamily = new FontFamily("Cascadia Code,Consolas,monospace"),
            FontSize = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _hint = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap };

        var cancel = new Button
        {
            Content = "Cancel",
            HorizontalAlignment = HorizontalAlignment.Right,
            Focusable = false, // keeps Space/Enter flowing to the recorder instead of pressing Cancel
        };
        cancel.Click += (_, _) => Close(null);

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = $"Press the new shortcut for “{command}”", FontSize = 14,
                    FontWeight = FontWeight.SemiBold, Foreground = Fg, TextWrapping = TextWrapping.Wrap,
                },
                new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#171D29")),
                    BorderBrush = Palette.AccentBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    MinHeight = 60,
                    Padding = new Thickness(12),
                    Child = _chord,
                },
                _hint,
                cancel,
            },
        };

        ShowLive(HotkeyModifiers.None);
        ShowHint(DefaultHint, Dim);
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        Focus();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        e.Handled = true; // every key is input here; none should reach the window's default handling
        HotkeyModifiers modifiers = ToHotkeyModifiers(e.KeyModifiers);

        if (e.Key == Key.Escape && modifiers == HotkeyModifiers.None)
        {
            Close(null);
            return;
        }

        if (IsModifierKey(e.Key))
        {
            ShowLive(modifiers | ModifierOf(e.Key));
            return;
        }

        if (MapKey(e.Key) is not { } key)
        {
            ShowHint("That key can't be a shortcut — use a letter, number, arrow, Space or F-key.", Warn);
            return;
        }
        if (modifiers == HotkeyModifiers.None)
        {
            ShowHint("Add a modifier (Ctrl, Alt, Shift or Win) — bare keys aren't allowed.", Warn);
            return;
        }

        var chord = new HotkeyChord(modifiers, key);
        if (_validate(chord) is { } problem)
        {
            ShowHint(problem, Warn);
            return;
        }
        Close(chord);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        e.Handled = true;
        HotkeyModifiers modifiers = ToHotkeyModifiers(e.KeyModifiers);
        if (IsModifierKey(e.Key)) modifiers &= ~ModifierOf(e.Key);
        ShowLive(modifiers);
    }

    private void ShowLive(HotkeyModifiers modifiers)
    {
        if (modifiers == HotkeyModifiers.None)
        {
            _chord.Text = "Waiting for keys…";
            _chord.Foreground = Dim;
            return;
        }
        var parts = new List<string>(4);
        if (modifiers.HasFlag(HotkeyModifiers.Control)) parts.Add("Ctrl");
        if (modifiers.HasFlag(HotkeyModifiers.Alt)) parts.Add("Alt");
        if (modifiers.HasFlag(HotkeyModifiers.Shift)) parts.Add("Shift");
        if (modifiers.HasFlag(HotkeyModifiers.Win)) parts.Add("Win");
        _chord.Text = string.Join(" + ", parts) + " + …";
        _chord.Foreground = Fg;
    }

    private void ShowHint(string text, IBrush brush)
    {
        _hint.Text = text;
        _hint.Foreground = brush;
    }

    private static HotkeyModifiers ToHotkeyModifiers(KeyModifiers m)
    {
        HotkeyModifiers result = HotkeyModifiers.None;
        if (m.HasFlag(KeyModifiers.Control)) result |= HotkeyModifiers.Control;
        if (m.HasFlag(KeyModifiers.Alt)) result |= HotkeyModifiers.Alt;
        if (m.HasFlag(KeyModifiers.Shift)) result |= HotkeyModifiers.Shift;
        if (m.HasFlag(KeyModifiers.Meta)) result |= HotkeyModifiers.Win;
        return result;
    }

    private static bool IsModifierKey(Key key) => key == Key.System || ModifierOf(key) != HotkeyModifiers.None;

    // KeyModifiers can lag the key event that changes them, so the pressed modifier key is folded in explicitly.
    private static HotkeyModifiers ModifierOf(Key key) => key switch
    {
        Key.LeftCtrl or Key.RightCtrl => HotkeyModifiers.Control,
        Key.LeftAlt or Key.RightAlt => HotkeyModifiers.Alt,
        Key.LeftShift or Key.RightShift => HotkeyModifiers.Shift,
        Key.LWin or Key.RWin => HotkeyModifiers.Win,
        _ => HotkeyModifiers.None,
    };

    // Avalonia Key → the OS-agnostic HotkeyKey. The letter / digit / function-key ranges are contiguous in
    // both enums, so they map by offset; the rest are named explicitly.
    private static HotkeyKey? MapKey(Key k) => k switch
    {
        Key.Up    => HotkeyKey.ArrowUp,
        Key.Down  => HotkeyKey.ArrowDown,
        Key.Left  => HotkeyKey.ArrowLeft,
        Key.Right => HotkeyKey.ArrowRight,
        Key.Space => HotkeyKey.Space,
        >= Key.A  and <= Key.Z   => (HotkeyKey)((int)HotkeyKey.A  + (k - Key.A)),
        >= Key.D0 and <= Key.D9  => (HotkeyKey)((int)HotkeyKey.D0 + (k - Key.D0)),
        >= Key.NumPad0 and <= Key.NumPad9 => (HotkeyKey)((int)HotkeyKey.D0 + (k - Key.NumPad0)),
        >= Key.F1 and <= Key.F12 => (HotkeyKey)((int)HotkeyKey.F1 + (k - Key.F1)),
        _ => null,
    };
}
