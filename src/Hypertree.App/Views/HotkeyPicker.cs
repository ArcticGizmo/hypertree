using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Hypertree.Platform;
using Path = Avalonia.Controls.Shapes.Path;

namespace Hypertree.App.Views;

/// <summary>
/// A settings field for one global hotkey, modelled on ../shrike's: the current chord drawn as keycaps,
/// a click opens <see cref="HotkeyRecorderWindow"/> to record a new one (applied only on its Save), and a × clears it so the command
/// has no shortcut. <see cref="ChordChanged"/> fires on every change the user makes (not on a programmatic
/// set of <see cref="Chord"/>).
/// </summary>
internal sealed class HotkeyPicker : UserControl
{
    private static readonly IBrush Fg = Palette.InkBrush;
    private static readonly IBrush Dim = Palette.MutedBrush;
    private static readonly IBrush CapBg = new SolidColorBrush(Color.Parse("#222B3A"));
    private static readonly IBrush CapEdge = new SolidColorBrush(Color.Parse("#34425A"));
    private static readonly FontFamily Mono = new("Cascadia Code,Consolas,monospace");

    private readonly string _command;
    private readonly Func<HotkeyChord, string?> _validate;
    private readonly StackPanel _caps = new() { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _clear;
    private HotkeyChord? _chord;

    /// <summary>The user recorded or cleared a chord (the new value is <see cref="Chord"/>).</summary>
    public event Action? ChordChanged;

    /// <summary>The bound chord, or null when the command has no shortcut.</summary>
    public HotkeyChord? Chord
    {
        get => _chord;
        set { _chord = value; Refresh(); }
    }

    /// <param name="command">The command's display name, shown in the recorder.</param>
    /// <param name="validate">Why a chord can't be used (e.g. taken by another command), or null to accept.</param>
    public HotkeyPicker(string command, HotkeyChord? chord, Func<HotkeyChord, string?> validate)
    {
        _command = command;
        _validate = validate;
        _chord = chord;

        var record = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left,
            MinHeight = 32,
            Content = _caps,
            [ToolTip.TipProperty] = "Click, then press the shortcut you want",
        };
        record.Click += async (_, _) => await RecordAsync();

        var cross = new Path
        {
            Width = 9, Height = 9, Stretch = Stretch.Uniform,
            StrokeThickness = 1.6, StrokeLineCap = PenLineCap.Round,
            Data = Geometry.Parse("M1,1 L9,9 M9,1 L1,9"),
        };
        _clear = new Button
        {
            Content = cross,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Center,
            [ToolTip.TipProperty] = "Clear — leave this shortcut unset",
        };
        cross.Bind(Shape.StrokeProperty, _clear.GetObservable(ForegroundProperty));
        _clear.Click += (_, _) => { Chord = null; ChordChanged?.Invoke(); };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        grid.Children.Add(record);
        Grid.SetColumn(_clear, 1);
        grid.Children.Add(_clear);
        Content = grid;

        Refresh();
    }

    private async Task RecordAsync()
    {
        if (TopLevel.GetTopLevel(this) is not Window owner) return;
        HotkeyChord? result = await new HotkeyRecorderWindow(_command, _chord, _validate).ShowDialog<HotkeyChord?>(owner);
        if (result is null || result == _chord) return;
        Chord = result;
        ChordChanged?.Invoke();
    }

    private void Refresh()
    {
        _caps.Children.Clear();
        // Kept in the layout (just invisible) when there's nothing to clear, so every row's keycaps line up.
        _clear.Opacity = _chord is null ? 0 : 1;
        _clear.IsHitTestVisible = _chord is not null;

        if (_chord is null)
        {
            _caps.Children.Add(new TextBlock { Text = "Not set — click to record", Foreground = Dim, FontSize = 12 });
            return;
        }

        string[] parts = _chord.Display().Split('+');
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0) _caps.Children.Add(new TextBlock { Text = "+", Foreground = Dim, VerticalAlignment = VerticalAlignment.Center });
            _caps.Children.Add(new Border
            {
                Background = CapBg,
                BorderBrush = CapEdge,
                BorderThickness = new Thickness(1, 1, 1, 2),
                CornerRadius = new CornerRadius(4),
                Padding = new Thickness(6, 1),
                Child = new TextBlock { Text = parts[i], Foreground = Fg, FontSize = 11, FontFamily = Mono },
            });
        }
    }
}
