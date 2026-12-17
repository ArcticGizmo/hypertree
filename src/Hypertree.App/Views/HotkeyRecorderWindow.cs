using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Hypertree.Platform;

namespace Hypertree.App.Views;

/// <summary>
/// A small modal that records a new key chord for one command, modelled on ../shrike's but transactional:
/// a pressed chord is only <em>proposed</em> — shown in the box, replaceable by pressing another — and
/// nothing changes until Save. Cancel, Esc or closing the window leaves the shortcut as it was. While keys
/// are held the box shows the modifiers live ("Ctrl + Alt + …"). A chord the owner rejects (already used by
/// another command) is shown with the reason and Save stays disabled.
/// </summary>
/// <remarks>
/// The global hotkeys are suspended while the settings window is open (see <c>App.OpenSettings</c>), which
/// is what lets a currently-bound chord reach this window at all: Windows hands a registered chord to its
/// hotkey before any window sees the keys. Both buttons are unfocusable, so Space and Enter always reach the
/// recorder; Enter saves and Esc cancels when no modifier is held.
/// </remarks>
internal sealed class HotkeyRecorderWindow : Window
{
    private static readonly IBrush Fg = Palette.InkBrush;
    private static readonly IBrush Dim = Palette.MutedBrush;
    private static readonly IBrush Accent = Palette.AccentBrush;
    private static readonly IBrush Warn = new SolidColorBrush(Color.Parse("#F0B84E"));
    private const string WaitingHint =
        "Hold Ctrl, Alt, Shift or Win and press a letter, number, arrow, Space or F-key.";

    private readonly HotkeyChord? _current;
    private readonly Func<HotkeyChord, string?> _validate;
    private readonly TextBlock _chord;
    private readonly TextBlock _hint;
    private readonly Button _save;
    private HotkeyChord? _proposed;   // the last complete chord pressed, valid or not
    private bool _proposedValid;      // _proposed passed validation and differs from the current chord
    private bool _holdingProposal;    // the keys of the chord just proposed are still down: keep showing it

    /// <param name="command">The command being rebound, named in the title.</param>
    /// <param name="current">Its chord now (null when unset), shown for reference and kept on Cancel.</param>
    /// <param name="validate">Returns why a chord can't be used (e.g. it's taken), or null to accept it.</param>
    public HotkeyRecorderWindow(string command, HotkeyChord? current, Func<HotkeyChord, string?> validate)
    {
        _current = current;
        _validate = validate;

        Title = "Change shortcut";
        try { Icon = DevChrome.AppWindowIcon(); } catch { }
        RequestedThemeVariant = ThemeVariant.Dark;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = Palette.CardBgBrush;
        AddAccentStyle(Styles);

        _chord = new TextBlock
        {
            FontFamily = new FontFamily("Cascadia Code,Consolas,monospace"),
            FontSize = 18,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        _hint = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap, MinHeight = 30 };

        var cancel = new Button { Content = "Cancel", Focusable = false };
        cancel.Click += (_, _) => Close(null);
        _save = new Button { Content = "Save", Focusable = false, IsEnabled = false, MinWidth = 72, HorizontalContentAlignment = HorizontalAlignment.Center };
        _save.Classes.Add("accent");
        _save.Click += (_, _) => Save();

        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new StackPanel
                {
                    Spacing = 3,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = $"Change the shortcut for “{command}”", FontSize = 14,
                            FontWeight = FontWeight.SemiBold, Foreground = Fg, TextWrapping = TextWrapping.Wrap,
                        },
                        new TextBlock
                        {
                            Text = "Currently: " + (current?.Display().Replace("+", " + ") ?? "not set"),
                            FontSize = 12, Foreground = Dim,
                        },
                    },
                },
                new Border
                {
                    Background = new SolidColorBrush(Color.Parse("#171D29")),
                    BorderBrush = Accent,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(8),
                    MinHeight = 60,
                    Padding = new Thickness(12),
                    Child = _chord,
                },
                _hint,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { cancel, _save },
                },
            },
        };

        Render(HotkeyModifiers.None);
        ShowHint(WaitingHint, Dim);
    }

    /// <summary>The accent (primary-action) button look, shared with the settings window. Fluent paints a
    /// button's background on its ContentPresenter, so the colours go there; the :disabled rule comes last so a
    /// disabled accent button doesn't look clickable.</summary>
    internal static void AddAccentStyle(Styles styles)
    {
        var bg = Palette.CardBgBrush;
        styles.Add(new Style(x => x.OfType<Button>().Class("accent").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, Accent),
                new Setter(ContentPresenter.ForegroundProperty, bg),
            },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("accent").Class(":pointerover").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(Color.Parse("#8DBBFF"))),
                new Setter(ContentPresenter.ForegroundProperty, bg),
            },
        });
        styles.Add(new Style(x => x.OfType<Button>().Class("accent").Class(":disabled").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(Color.Parse("#2A3A55"))),
                new Setter(ContentPresenter.ForegroundProperty, Dim),
            },
        });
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

        if (modifiers == HotkeyModifiers.None)
        {
            if (e.Key == Key.Escape) { Close(null); return; }
            if (e.Key == Key.Enter) { Save(); return; }
        }

        if (IsModifierKey(e.Key))
        {
            _holdingProposal = false; // a new modifier starts a new combination
            Render(modifiers | ModifierOf(e.Key));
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

        Propose(new HotkeyChord(modifiers, key));
        _holdingProposal = true;
        Render(modifiers);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        e.Handled = true;
        HotkeyModifiers modifiers = ToHotkeyModifiers(e.KeyModifiers);
        if (IsModifierKey(e.Key)) modifiers &= ~ModifierOf(e.Key);
        if (modifiers == HotkeyModifiers.None) _holdingProposal = false;
        Render(modifiers);
    }

    // A complete chord was pressed: it becomes the proposal, and Save follows whether it can be used.
    private void Propose(HotkeyChord chord)
    {
        _proposed = chord;
        if (chord == _current)
        {
            _proposedValid = false;
            ShowHint("That's the shortcut it already has. Press another, or Cancel.", Dim);
        }
        else if (_validate(chord) is { } problem)
        {
            _proposedValid = false;
            ShowHint(problem + " Press another combination.", Warn);
        }
        else
        {
            _proposedValid = true;
            ShowHint("Press Save (or Enter) to keep it, or press another combination to replace it.", Dim);
        }
        _save.IsEnabled = _proposedValid;
    }

    /// <summary>Design-shot only: show <paramref name="chord"/> as if it had just been pressed and let go.</summary>
    internal void ProposeForShot(HotkeyChord chord)
    {
        Propose(chord);
        Render(HotkeyModifiers.None);
    }

    private void Save()
    {
        if (_proposedValid && _proposed is { } chord) Close(chord);
    }

    // The box: the modifiers being held (with "…" for the key still to come), else the proposed chord, else a
    // waiting prompt. The proposal stays on screen once the keys are let go, and while its own keys are still
    // held, so it doesn't flick back to "Ctrl + Alt + …" the moment the trigger key is pressed.
    private void Render(HotkeyModifiers held)
    {
        if (held != HotkeyModifiers.None && !(_proposed is not null && _holdingProposal))
        {
            _chord.Text = string.Join(" + ", ModifierNames(held)) + " + …";
            _chord.Foreground = Fg;
            return;
        }
        if (_proposed is { } p)
        {
            _chord.Text = p.Display().Replace("+", " + ");
            _chord.Foreground = _proposedValid ? Accent : Warn;
            return;
        }
        _chord.Text = "Waiting for keys…";
        _chord.Foreground = Dim;
    }

    private void ShowHint(string text, IBrush brush)
    {
        _hint.Text = text;
        _hint.Foreground = brush;
    }

    private static IEnumerable<string> ModifierNames(HotkeyModifiers m)
    {
        if (m.HasFlag(HotkeyModifiers.Control)) yield return "Ctrl";
        if (m.HasFlag(HotkeyModifiers.Alt)) yield return "Alt";
        if (m.HasFlag(HotkeyModifiers.Shift)) yield return "Shift";
        if (m.HasFlag(HotkeyModifiers.Win)) yield return "Win";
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
