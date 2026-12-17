using System.Diagnostics;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Hypertree.App.Updates;
using Hypertree.Changelog;
using Hypertree.Platform;
using Hypertree.Settings;

namespace Hypertree.App.Views;

/// <summary>
/// How the Settings window's Updates row reaches the app's shared update flow. The window never checks
/// or installs itself — one flow means one set of Windows notifications, whichever surface started it.
/// </summary>
/// <param name="Check">Start a check (the app notifies, and calls back into this window).</param>
/// <param name="Install">Download + install the release the last check found; restarts the app.</param>
/// <param name="Last">
/// The most recent check's result, so a window opened afterwards still offers to install it.
/// </param>
internal sealed record UpdateHooks(Action Check, Action Install, Func<UpdateCheckResult?> Last);

/// <summary>
/// The settings window, laid out like ../perch's and ../shrike's: a navigation rail on the left (General,
/// Appearance, Navigation, Shortcuts, About &amp; updates) and one page at a time on the right, each made of
/// titled cards whose rows put the setting's name and explanation on the left and its control on the right.
/// Rendered in Fluent <b>dark</b> to match the board/palette look, and summoned from the tray, the map's cog,
/// or the command palette. Because a tray/hotkey process is a background process, it force-foregrounds on
/// open via <see cref="IForegroundActivator"/> so it takes input immediately.
///
/// There's no Save button — every edit applies and persists at once (see <see cref="ApplyLive"/>); closing
/// the window (or Esc) just dismisses it. Every global hotkey can be rebound: click a chord and press the new
/// combination. About shows what's running — version, architecture (flagging x64 emulation on ARM64), install
/// type and update channel — next to the update controls.
/// </summary>
internal sealed class SettingsWindow : Window
{
    private static readonly IBrush Ink = Palette.InkBrush;
    private static readonly IBrush Muted = Palette.MutedBrush;
    private static readonly IBrush Accent = Palette.AccentBrush;
    private static readonly IBrush Warn = new SolidColorBrush(Color.Parse("#F0B84E"));
    private static readonly IBrush WindowBg = Palette.CardBgBrush;                       // #12161F
    private static readonly IBrush RailBg = new SolidColorBrush(Color.Parse("#0D1017"));
    private static readonly IBrush SurfaceBg = new SolidColorBrush(Color.Parse("#171D29")); // cards
    private static readonly IBrush NavHover = new SolidColorBrush(Color.Parse("#161B26"));
    private static readonly IBrush NavSelected = new SolidColorBrush(Color.Parse("#1B2331"));
    private static readonly IBrush Stroke = Palette.StrokeBrush;
    private static readonly FontFamily Mono = new("Cascadia Code,Consolas,monospace");

    private const double RailWidth = 188;

    private readonly IForegroundActivator _activator;
    private readonly Action<AppSettings, bool> _onSave;
    private readonly AppSettings _initial; // carries fields this window doesn't edit (e.g. templates) through Save

    private readonly ToggleSwitch _startOnLogin;
    private readonly ComboBox _taskbarLabelPlacement;
    private readonly ToggleSwitch _showSwitcher;
    private readonly ComboBox _mapStyle;
    private readonly ToggleSwitch _displayBeforeMoving;
    private readonly ToggleSwitch _animateNavigation;
    private readonly ToggleSwitch _sweepFromLeadingEdge;
    private readonly ToggleSwitch _autoRestoreMonitorLayout;
    private readonly ToggleSwitch _showChangelog;

    // The working set of chords, edited in place by the rebind capture; committed to overrides on Save.
    private readonly Dictionary<HotkeyCommand, HotkeyChord> _chords;
    private readonly Dictionary<HotkeyCommand, Button> _chordButtons = new();
    private readonly TextBlock _hotkeyHint;
    private HotkeyCommand? _capturing; // the command awaiting a new chord, or null when not capturing
    private bool _ready;               // set once the ctor has built everything; gates live-apply against
                                       // any change event that fires while the controls are still wiring up

    // Updates: a status line, the check button, and an install button revealed only once a newer release
    // has been found. The checking/downloading itself belongs to the app (one flow, one set of Windows
    // notifications, whichever surface started it) — this window only drives it and mirrors it.
    private readonly TextBlock _updateStatus;
    private readonly Button _checkUpdate;
    private readonly Button _installUpdate;
    private readonly UpdateHooks _updates;

    // The shell: rail items and the pages they show. The About item carries a dot lit while an update waits.
    private readonly Panel _pageHost = new();
    private readonly Dictionary<string, Control> _pages = new();
    private readonly List<(string Key, Button Item)> _navItems = new();
    private readonly Ellipse _updateDot = new()
    {
        Width = 7, Height = 7, Fill = Palette.AccentBrush, VerticalAlignment = VerticalAlignment.Center,
        IsVisible = false,
    };
    private string _currentPage = "";

    public SettingsWindow(AppSettings settings, bool startOnLogin,
                          Action<AppSettings, bool> onSave, IForegroundActivator activator,
                          UpdateHooks updates)
    {
        _activator = activator;
        _onSave = onSave;
        _updates = updates;
        _initial = settings;
        _chords = new Dictionary<HotkeyCommand, HotkeyChord>(settings.ResolveHotkeys());

        Title = "Hypertree Settings";
        try { Icon = DevChrome.AppWindowIcon(); } catch { }
        RequestedThemeVariant = ThemeVariant.Dark;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        // Resizable with a floor; each page scrolls on its own once it outgrows the height. 600 tall fits
        // comfortably even on a 1080p/150% laptop.
        Width = 820;
        Height = 600;
        MinWidth = 680;
        MinHeight = 440;
        Background = WindowBg;
        AddShellStyles();

        _startOnLogin = Toggle(startOnLogin);
        _taskbarLabelPlacement = LabelPlacementSelector(settings.TaskbarLabelPlacement);
        _showSwitcher = Toggle(settings.ShowSwitcher);
        _mapStyle = MapStyleSelector(settings.MapStyle);
        _displayBeforeMoving = Toggle(settings.DisplayBeforeMoving);
        _animateNavigation = Toggle(settings.AnimateNavigation);
        _sweepFromLeadingEdge = Toggle(settings.SweepFromLeadingEdge);
        _autoRestoreMonitorLayout = Toggle(settings.AutoRestoreMonitorLayout);
        _showChangelog = Toggle(settings.ShowChangelogOnUpdate);
        _hotkeyHint = new TextBlock
        {
            Foreground = Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap,
            Text = CaptureIdleHint,
        };

        _updateStatus = new TextBlock
        {
            Foreground = Ink, FontSize = 12, TextWrapping = TextWrapping.Wrap,
            Text = "Check whether a newer release of Hypertree is available. The result also arrives as a Windows notification.",
        };
        _checkUpdate = new Button { Content = "Check for updates" };
        _checkUpdate.Click += (_, _) => _updates.Check();
        _installUpdate = new Button { Content = "Download & install", IsVisible = false };
        _installUpdate.Classes.Add("accent");
        _installUpdate.Click += (_, _) => _updates.Install();

        // No Save/Cancel — each control applies (and persists) the moment it changes; see ApplyLive.
        foreach (ToggleSwitch t in new[]
                 { _startOnLogin, _showSwitcher, _displayBeforeMoving,
                   _animateNavigation, _sweepFromLeadingEdge, _autoRestoreMonitorLayout, _showChangelog })
            t.IsCheckedChanged += (_, _) => ApplyLive();
        _mapStyle.SelectionChanged += (_, _) => ApplyLive();
        _taskbarLabelPlacement.SelectionChanged += (_, _) => ApplyLive();

        // The sweep direction only means something while the animation plays.
        _sweepFromLeadingEdge.IsEnabled = _animateNavigation.IsChecked ?? true;
        _animateNavigation.IsCheckedChanged += (_, _) =>
            _sweepFromLeadingEdge.IsEnabled = _animateNavigation.IsChecked ?? false;

        Content = BuildShell();
        SelectPage("general");

        // Tunnel so we intercept the chord before anything else swallows it (and Esc-to-close, since there's
        // no Cancel button to carry IsCancel).
        AddHandler(KeyDownEvent, OnPreviewKeyDown, RoutingStrategies.Tunnel);
        // A check run before this window opened still counts: pick its result up so an available update is
        // installable from here without re-checking (matching the tray menu and the palette).
        if (_updates.Last() is { } last) OnUpdateResult(last);
        _ready = true;
    }

    // ── Shell ───────────────────────────────────────────────────────────────────────

    private Control BuildShell()
    {
        var nav = new StackPanel { Margin = new Thickness(0, 4, 0, 0) };
        AddPage(nav, "general", "General", BuildGeneralPage);
        AddPage(nav, "appearance", "Appearance", BuildAppearancePage);
        AddPage(nav, "navigation", "Navigation", BuildNavigationPage);
        AddPage(nav, "shortcuts", "Shortcuts", BuildShortcutsPage);
        AddPage(nav, "about", new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { new TextBlock { Text = "About & updates", VerticalAlignment = VerticalAlignment.Center }, _updateDot },
        }, BuildAboutPage);

        var brand = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 9, Margin = new Thickness(18, 18, 16, 14),
        };
        if (LoadIcon() is { } icon)
            brand.Children.Add(new Image { Source = icon, Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center });
        brand.Children.Add(new TextBlock
        {
            Text = "Settings", Foreground = Ink, FontSize = 15, FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
        });

        // Version + architecture, so "which build is this?" is answered from any page; the detail is on About.
        var footer = new StackPanel
        {
            Margin = new Thickness(18, 10, 16, 14), Spacing = 3,
            Children =
            {
                new TextBlock { Text = $"v{AppVersion} · {ArchSummary()}", Foreground = Muted, FontSize = 11 },
                new TextBlock { Text = "Changes save automatically.", Foreground = Muted, FontSize = 11, Opacity = 0.75 },
            },
        };

        var rail = new DockPanel();
        DockPanel.SetDock(brand, Dock.Top);
        DockPanel.SetDock(footer, Dock.Bottom);
        rail.Children.Add(brand);
        rail.Children.Add(footer);
        rail.Children.Add(new ScrollViewer { Content = nav, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });

        var railHost = new Border
        {
            Width = RailWidth, Background = RailBg,
            BorderBrush = Stroke, BorderThickness = new Thickness(0, 0, 1, 0),
            Child = rail,
        };

        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        Grid.SetColumn(railHost, 0);
        Grid.SetColumn(_pageHost, 1);
        grid.Children.Add(railHost);
        grid.Children.Add(_pageHost);
        return grid;
    }

    private void AddPage(StackPanel nav, string key, object title, Action<StackPanel> build)
    {
        var content = new StackPanel { Spacing = 6, Margin = new Thickness(28, 22, 28, 24) };
        build(content);
        var page = new ScrollViewer
        {
            Content = content, IsVisible = false,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        };
        _pages[key] = page;
        _pageHost.Children.Add(page);

        var item = new Button { Content = title };
        item.Classes.Add("nav");
        item.Click += (_, _) => SelectPage(key);
        nav.Children.Add(item);
        _navItems.Add((key, item));
    }

    /// <summary>The page keys in rail order (the design-shot harness renders each).</summary>
    internal IEnumerable<string> PageKeys => _navItems.Select(n => n.Key);

    /// <summary>Show a page by key: "general", "appearance", "navigation", "shortcuts" or "about".</summary>
    internal void ShowPage(string key) => SelectPage(key);

    private void SelectPage(string key)
    {
        if (!_pages.ContainsKey(key)) return;
        // Leaving Shortcuts mid-capture would leave a button reading "Press keys…" with no visible hint.
        if (key != _currentPage && _capturing is HotkeyCommand c) { RestoreLabel(c); EndCapture(reset: true); }
        _currentPage = key;
        foreach (var (k, page) in _pages) page.IsVisible = k == key;
        foreach (var (k, item) in _navItems) item.Classes.Set("selected", k == key);
    }

    // The rail items and the accent button are styled through the template (Fluent paints a Button's
    // background on its ContentPresenter, so a plain Background setter loses to :pointerover).
    private void AddShellStyles()
    {
        // Fluent's dark ToggleSwitch fills "on" with the system accent, which here is a grey barely apart from
        // "off". Point its "on" brushes at Hypertree's blue so a toggle's state reads at a glance.
        var accentHover = new SolidColorBrush(Color.Parse("#8DBBFF"));
        Resources["ToggleSwitchFillOn"] = Accent;
        Resources["ToggleSwitchFillOnPointerOver"] = accentHover;
        Resources["ToggleSwitchFillOnPressed"] = accentHover;
        Resources["ToggleSwitchStrokeOn"] = Accent;
        Resources["ToggleSwitchKnobFillOn"] = WindowBg;
        Resources["ToggleSwitchKnobFillOnPointerOver"] = WindowBg;
        Resources["ToggleSwitchKnobFillOnPressed"] = WindowBg;

        Styles.Add(new Style(x => x.OfType<Button>().Class("nav"))
        {
            Setters =
            {
                new Setter(BackgroundProperty, Brushes.Transparent),
                new Setter(ForegroundProperty, Muted),
                new Setter(HorizontalAlignmentProperty, HorizontalAlignment.Stretch),
                new Setter(HorizontalContentAlignmentProperty, HorizontalAlignment.Left),
                new Setter(VerticalContentAlignmentProperty, VerticalAlignment.Center),
                new Setter(HeightProperty, 40d),
                new Setter(PaddingProperty, new Thickness(15, 0, 10, 0)),
                new Setter(CornerRadiusProperty, new CornerRadius(0)),
                new Setter(BorderThicknessProperty, new Thickness(3, 0, 0, 0)),
                new Setter(BorderBrushProperty, Brushes.Transparent),
                new Setter(FontSizeProperty, 13d),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("nav").Class(":pointerover").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, NavHover),
                new Setter(ContentPresenter.BorderBrushProperty, Brushes.Transparent),
                new Setter(ContentPresenter.ForegroundProperty, Ink),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("nav").Class(":pressed").Template().OfType<ContentPresenter>())
        {
            Setters = { new Setter(ContentPresenter.BackgroundProperty, NavSelected) },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("nav").Class("selected").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, NavSelected),
                new Setter(ContentPresenter.BorderBrushProperty, Accent),
                new Setter(ContentPresenter.ForegroundProperty, Ink),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("accent").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, Accent),
                new Setter(ContentPresenter.ForegroundProperty, WindowBg),
            },
        });
        Styles.Add(new Style(x => x.OfType<Button>().Class("accent").Class(":pointerover").Template().OfType<ContentPresenter>())
        {
            Setters =
            {
                new Setter(ContentPresenter.BackgroundProperty, new SolidColorBrush(Color.Parse("#8DBBFF"))),
                new Setter(ContentPresenter.ForegroundProperty, WindowBg),
            },
        });
    }

    // ── Pages ───────────────────────────────────────────────────────────────────────

    private void BuildGeneralPage(StackPanel page)
    {
        page.Children.Add(PageTitle("General", "How Hypertree starts and looks after your windows."));

        page.Children.Add(Section("Startup"));
        page.Children.Add(Card(
            Row("Start Hypertree when I log in", null, _startOnLogin)));

        page.Children.Add(Section("Monitors"));
        page.Children.Add(Card(
            Row("Restore my window layout automatically",
                "When you reconnect a monitor setup Hypertree has seen before, it puts your windows back where "
                + "they were without asking. Leave off to get a notification you click to restore instead.",
                _autoRestoreMonitorLayout)));
    }

    private void BuildAppearancePage(StackPanel page)
    {
        page.Children.Add(PageTitle("Appearance", "How the map and the on-screen helpers are drawn."));

        page.Children.Add(Section("Map"));
        page.Children.Add(Card(
            Row("Map style",
                "How every board is drawn — the flash, the map, previews and the move flow. “Board” is the "
                + "screen-tile view, “Metro” a transit diagram, “ASCII” a monospace terminal look. Cycle it "
                + "with “v” on the map.",
                _mapStyle)));

        page.Children.Add(Section("On screen"));
        page.Children.Add(Card(
            Row("Desktop name pill",
                "A small pill naming the desktop you're on, docked where you pick (“Bottom center” sits over "
                + "the taskbar). It fades while the cursor is near so what's underneath stays clickable.",
                _taskbarLabelPlacement),
            Row("Floating branch switcher",
                "A draggable panel listing every branch in map order with the desktop a click would land on. "
                + "Click its header, or press the switcher shortcut, to collapse it to a logo bubble.",
                _showSwitcher)));
    }

    private void BuildNavigationPage(StackPanel page)
    {
        page.Children.Add(PageTitle("Navigation", "What happens when you move between desktops and branches."));

        page.Children.Add(Section("Moving"));
        page.Children.Add(Card(
            Row("Show the board before diving or surfacing",
                "The first dive or surface (up/down between branches) only brings the board up so you can see "
                + "where you are; keep the modifiers held and press again to move. Left/right within a row "
                + "goes straight away.",
                _displayBeforeMoving)));

        page.Children.Add(Section("Animation"));
        page.Children.Add(Card(
            Row("Animate navigation moves",
                "Sweeps a soft gradient across in the direction you moved. Follows the Windows “Show "
                + "animations” setting: with that off, no animation plays.",
                _animateNavigation),
            Row("Sweep from the leading edge",
                "The wipe begins on the side you move toward. Turn off to have it begin on the opposite side "
                + "and sweep toward where you're heading.",
                _sweepFromLeadingEdge)));
    }

    // The hotkeys, grouped so the list reads as a few short cards rather than one long one. Any command not
    // named in a group (a future addition) still gets a row, in "More".
    private static readonly (string Title, HotkeyCommand[] Commands)[] HotkeyGroups =
    {
        ("Moving around", new[] { HotkeyCommand.Dive, HotkeyCommand.Surface, HotkeyCommand.MoveLeft, HotkeyCommand.MoveRight }),
        ("History", new[] { HotkeyCommand.UndoNav, HotkeyCommand.RedoNav, HotkeyCommand.ToggleNav }),
        ("Opening things", new[] { HotkeyCommand.Peek, HotkeyCommand.OpenMap, HotkeyCommand.CommandPalette,
                                   HotkeyCommand.AppLauncher, HotkeyCommand.MoveWindows, HotkeyCommand.ToggleSwitcher }),
    };

    private void BuildShortcutsPage(StackPanel page)
    {
        page.Children.Add(PageTitle("Shortcuts", "Global hotkeys. Click a shortcut, then press the new combination."));

        var placed = new HashSet<HotkeyCommand>();
        var groups = new List<(string Title, List<HotkeyCommand> Commands)>();
        foreach (var (title, commands) in HotkeyGroups)
        {
            var present = commands.Where(c => Hotkeys.Order.Contains(c)).ToList();
            placed.UnionWith(present);
            if (present.Count > 0) groups.Add((title, present));
        }
        var rest = Hotkeys.Order.Where(c => !placed.Contains(c)).ToList();
        if (rest.Count > 0) groups.Add(("More", rest));

        foreach (var (title, commands) in groups)
        {
            page.Children.Add(Section(title));
            page.Children.Add(Card(commands.Select(HotkeyRow).ToArray()));
        }

        var reset = new Button { Content = "Reset to defaults", VerticalAlignment = VerticalAlignment.Top };
        reset.Click += (_, _) => ResetHotkeys();
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 12, 0, 0) };
        _hotkeyHint.Margin = new Thickness(2, 0, 16, 0);
        _hotkeyHint.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(_hotkeyHint, 0);
        Grid.SetColumn(reset, 1);
        footer.Children.Add(_hotkeyHint);
        footer.Children.Add(reset);
        page.Children.Add(footer);
    }

    private Control HotkeyRow(HotkeyCommand cmd)
    {
        var button = new Button
        {
            Content = _chords[cmd].Display(),
            FontFamily = Mono, FontSize = 12, FontWeight = FontWeight.Normal, MinWidth = 170,
            HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        button.Click += (_, _) => BeginCapture(cmd);
        _chordButtons[cmd] = button;
        return Row(Hotkeys.DisplayName(cmd), null, button, compact: true);
    }

    private void BuildAboutPage(StackPanel page)
    {
        // Identity header: icon, name, version, and the one-line build summary (selectable for bug reports).
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 0, 0, 6) };
        if (LoadIcon() is { } icon)
            header.Children.Add(new Image { Source = icon, Width = 44, Height = 44, VerticalAlignment = VerticalAlignment.Center });
        header.Children.Add(new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center, Spacing = 2,
            Children =
            {
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = "Hypertree", Foreground = Accent, FontSize = 22, FontWeight = FontWeight.SemiBold },
                        new TextBlock { Text = $"v{AppVersion}", Foreground = Muted, FontSize = 13, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 4) },
                    },
                },
                new TextBlock { Text = "A tree of virtual desktops you can dive, surface and move through.", Foreground = Muted, FontSize = 12 },
            },
        });
        page.Children.Add(header);

        // What's running. Architecture and channel are the two that matter on Windows on ARM: an x64 copy on an
        // ARM64 PC runs under emulation and follows the x64 ("win") feed, invisible anywhere else in the app.
        page.Children.Add(Section("This build"));
        var copy = new Button { Content = "Copy details", Margin = new Thickness(0, 0, 0, 0) };
        copy.Click += async (_, _) => await CopyBuildDetailsAsync(copy);
        var buildRows = new List<Control>
        {
            InfoRow("Version", $"v{AppVersion}"),
            InfoRow("Architecture", InstallInfo.Platform),
            InfoRow("Update channel", InstallInfo.Channel ?? "None (not installed)"),
            InfoRow("Installed as", InstallLabel(InstallInfo.Install)),
        };
        if (InstallInfo.IsEmulated)
            buildRows.Add(Note(
                "This PC is ARM64, but this copy is the x64 build running under emulation, and it keeps updating "
                + "to x64. To move to the native ARM64 build, exit Hypertree and re-run the install one-liner, "
                + "answering Yes when it offers to overwrite. Your branches and settings are kept.", Warn));
        buildRows.Add(ActionRow(copy));
        page.Children.Add(Card(buildRows.ToArray()));

        page.Children.Add(Section("Updates"));
        // Status and buttons share one block: a hairline between a sentence and the buttons it describes reads
        // as two unrelated rows.
        page.Children.Add(Card(new StackPanel
        {
            Children = { Padded(_updateStatus), ActionRow(_checkUpdate, _installUpdate) },
        }));

        page.Children.Add(Section("What's new"));
        var view = new Button { Content = "View changelog" };
        view.Click += (_, _) => OpenFullChangelog();
        page.Children.Add(Card(
            Row("Show what's new after an update",
                "Pop a “what’s new” window listing the releases since the version you were last on.",
                _showChangelog),
            Row("Full changelog", "Everything Hypertree can do, newest first.", view)));

        page.Children.Add(Section("Links"));
        var repo = new Button { Content = "GitHub repository" };
        repo.Click += (_, _) => OpenUrl(UpdateChecker.DefaultRepoUrl);
        var issue = new Button { Content = "Report an issue" };
        issue.Click += (_, _) => OpenUrl(UpdateChecker.DefaultRepoUrl + "/issues");
        page.Children.Add(Card(ActionRow(repo, issue)));
    }

    private static string InstallLabel(BuildInstall install) => install switch
    {
        BuildInstall.Installed => "Installed (updates itself)",
        BuildInstall.Portable => "Portable (update by replacing it)",
        _ => "Not installed (dev build)",
    };

    // "ARM64", or "x64 (emulated)" — the short form for the rail footer.
    private static string ArchSummary()
    {
        var process = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture;
        return InstallInfo.IsEmulated ? $"{BuildIdentity.ArchName(process)} (emulated)" : BuildIdentity.ArchName(process);
    }

    private async Task CopyBuildDetailsAsync(Button button)
    {
        string text = $"Hypertree v{AppVersion} · {InstallInfo.Identity}";
        try
        {
            if (GetTopLevel(this)?.Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(text);
                button.Content = "Copied";
                DispatcherTimer.RunOnce(() => button.Content = "Copy details", TimeSpan.FromSeconds(2));
            }
        }
        catch { /* clipboard busy (another app holds it) — the values are on screen regardless */ }
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { /* no browser registered — nothing useful to do from a settings button */ }
    }

    // ── Live apply ──────────────────────────────────────────────────────────────────

    // Build the settings from the current control state — the rebound chords overlaid on the defaults (like
    // ResolveHotkeys), plus the fields this window doesn't edit, carried through untouched.
    private AppSettings CurrentSettings()
    {
        // Persist only the chords that differ from the built-in defaults, so future default changes still
        // reach commands the user never touched (mirrors how ResolveHotkeys overlays them).
        var overrides = new List<HotkeyBinding>();
        foreach (HotkeyCommand cmd in Hotkeys.Order)
        {
            HotkeyChord chord = _chords[cmd];
            if (!chord.Equals(Hotkeys.Defaults[cmd]))
                overrides.Add(new HotkeyBinding(cmd, chord.Modifiers, chord.Key));
        }

        // Only the fields this window actually edits are listed; every other setting — the switcher's
        // position/collapse state, map & picker zoom, the map legend, templates, custom commands, the
        // stamped last-seen version, and anything added to AppSettings in future — rides across untouched
        // via `with`, so toggling one option can never silently reset an unrelated one.
        return _initial with
        {
            TaskbarLabelPlacement = (LabelPlacement)Math.Max(0, _taskbarLabelPlacement.SelectedIndex),
            ShowSwitcher = _showSwitcher.IsChecked ?? false,
            MapStyle = (MapStyle)Math.Max(0, _mapStyle.SelectedIndex),
            DisplayBeforeMoving = _displayBeforeMoving.IsChecked ?? true,
            AnimateNavigation = _animateNavigation.IsChecked ?? true,
            SweepFromLeadingEdge = _sweepFromLeadingEdge.IsChecked ?? true,
            AutoRestoreMonitorLayout = _autoRestoreMonitorLayout.IsChecked ?? false,
            ShowChangelogOnUpdate = _showChangelog.IsChecked ?? true,
            HotkeyBindings = overrides,
        };
    }

    // Apply-and-persist on every change. With no Save button, each toggle or rebind takes effect at once:
    // App's save handler writes settings.json and re-applies everything (taskbar label, map style, startup),
    // so calling it per change keeps the running app in lockstep with the panel. Gated until the ctor is done.
    private void ApplyLive()
    {
        if (!_ready) return;
        _onSave(CurrentSettings(), _startOnLogin.IsChecked ?? false);
    }

    // ── Hotkey rebinding ────────────────────────────────────────────────────────────

    private const string CaptureIdleHint = "Shortcuts need a modifier (Ctrl, Alt, Shift or Win). Esc cancels a capture.";

    private void BeginCapture(HotkeyCommand cmd)
    {
        // Abandon any capture already in progress (restores its label), then arm the new one.
        if (_capturing is HotkeyCommand prev && prev != cmd) RestoreLabel(prev);
        _capturing = cmd;
        _chordButtons[cmd].Content = "Press keys…";
        SetHint($"Press the new combination for “{Hotkeys.DisplayName(cmd)}”. Esc cancels.", Warn);
    }

    private void OnPreviewKeyDown(object? sender, KeyEventArgs e)
    {
        if (_capturing is not HotkeyCommand cmd)
        {
            // No Cancel button to carry IsCancel, so Esc closes the (already-applied) window here.
            if (e.Key == Key.Escape) { e.Handled = true; Close(); }
            return;
        }
        e.Handled = true; // swallow the chord so it doesn't leak to the window (or close it) mid-capture

        if (e.Key == Key.Escape) { RestoreLabel(cmd); EndCapture(reset: true); return; }
        if (IsModifierKey(e.Key)) return; // wait for the non-modifier that completes the chord

        HotkeyKey? key = MapKey(e.Key);
        if (key is null) { SetHint("Unsupported key — use a letter, digit, arrow or F-key.", Warn); return; }

        HotkeyModifiers mods = MapModifiers(e.KeyModifiers);
        if (mods == HotkeyModifiers.None)
        {
            SetHint("Add a modifier (Ctrl / Alt / Shift / Win) — bare keys aren't allowed.", Warn);
            return;
        }

        var chord = new HotkeyChord(mods, key.Value);
        foreach (KeyValuePair<HotkeyCommand, HotkeyChord> kv in _chords)
        {
            if (kv.Key != cmd && kv.Value == chord)
            {
                SetHint($"{chord.Display()} is already used by “{Hotkeys.DisplayName(kv.Key)}”.", Warn);
                return;
            }
        }

        _chords[cmd] = chord;
        _chordButtons[cmd].Content = chord.Display();
        EndCapture(reset: true);
        ApplyLive(); // rebinding takes effect at once, like every other setting
    }

    private void ResetHotkeys()
    {
        if (_capturing is HotkeyCommand c) RestoreLabel(c);
        _capturing = null;
        foreach (HotkeyCommand cmd in Hotkeys.Order)
        {
            _chords[cmd] = Hotkeys.Defaults[cmd];
            _chordButtons[cmd].Content = _chords[cmd].Display();
        }
        SetHint("Shortcuts reset to defaults.", Muted);
        ApplyLive();
    }

    private void RestoreLabel(HotkeyCommand cmd) => _chordButtons[cmd].Content = _chords[cmd].Display();

    private void EndCapture(bool reset)
    {
        _capturing = null;
        if (reset) SetHint(CaptureIdleHint, Muted);
    }

    private void SetHint(string text, IBrush colour)
    {
        _hotkeyHint.Text = text;
        _hotkeyHint.Foreground = colour;
    }

    private static bool IsModifierKey(Key k) => k is
        Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
        Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System;

    private static HotkeyModifiers MapModifiers(KeyModifiers km)
    {
        HotkeyModifiers m = HotkeyModifiers.None;
        if (km.HasFlag(KeyModifiers.Control)) m |= HotkeyModifiers.Control;
        if (km.HasFlag(KeyModifiers.Alt)) m |= HotkeyModifiers.Alt;
        if (km.HasFlag(KeyModifiers.Shift)) m |= HotkeyModifiers.Shift;
        if (km.HasFlag(KeyModifiers.Meta)) m |= HotkeyModifiers.Win;
        return m;
    }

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
        >= Key.F1 and <= Key.F12 => (HotkeyKey)((int)HotkeyKey.F1 + (k - Key.F1)),
        _ => null,
    };

    /// <summary>Force to the foreground and take focus — the app calls this right after Show(), since a
    /// global hotkey / tray click in a background process doesn't grant foreground rights on its own.</summary>
    public void TakeFocus()
    {
        if (TryGetPlatformHandle() is { } handle) _activator.ForceForeground(handle.Handle);
        Activate();
        Dispatcher.UIThread.Post(() => _navItems.FirstOrDefault(n => n.Key == _currentPage).Item?.Focus());
    }

    // ── Changelog ────────────────────────────────────────────────────────────────────

    // Pops the whole file in the same window the post-update "what's new" uses (without the suppress
    // button — this is a deliberate look, not an interruption).
    private void OpenFullChangelog()
    {
        string? markdown = ChangelogMarkdown.LoadEmbedded();
        var sections = markdown is null
            ? Array.Empty<ChangelogSection>()
            : ChangelogParser.Parse(markdown);

        var window = new ChangelogWindow("What's new in Hypertree",
            "Everything Hypertree can do, newest first.", sections, _activator)
        {
            Topmost = true, // sit above the settings window that launched it
        };
        window.Show(this);
        window.TakeFocus();
    }

    // ── Updates ────────────────────────────────────────────────────────────────────
    // The buttons drive the app's shared update flow (so a check from here raises the same Windows
    // notifications as one from the tray or the palette); the status line mirrors it, because a window you
    // deliberately opened is a fine place to read the detail. The rail's About item shows a dot while a found
    // update waits to be installed.

    /// <summary>A check has started — from here or from any other surface.</summary>
    public void OnUpdateCheckStarted()
    {
        _checkUpdate.IsEnabled = false;
        _installUpdate.IsVisible = false;
        _updateDot.IsVisible = false;
        SetUpdateStatus("Checking for updates…", Muted);
    }

    /// <summary>A check finished: reveal the install button when there's something to install.</summary>
    public void OnUpdateResult(UpdateCheckResult result)
    {
        bool available = result.Availability == UpdateAvailability.Available;
        _checkUpdate.IsEnabled = true;
        _installUpdate.IsEnabled = true;
        _installUpdate.IsVisible = available;
        _updateDot.IsVisible = available;

        switch (result.Availability)
        {
            case UpdateAvailability.Available:
                SetUpdateStatus($"Update available: v{result.AvailableVersion} (you have v{result.CurrentVersion}).", Accent);
                break;
            case UpdateAvailability.UpToDate:
                SetUpdateStatus($"You’re up to date — v{result.CurrentVersion} is the latest release.", Ink);
                break;
            case UpdateAvailability.NotApplicable:
                SetUpdateStatus("Update checks only run in an installed build — this looks like a dev build. Install Hypertree from a GitHub release and it’ll check automatically.", Muted);
                break;
            default:
                SetUpdateStatus("Couldn’t check for updates — the feed was unreachable. Check your connection and try again.", Warn);
                break;
        }
    }

    /// <summary>The update is downloading; the app restarts itself if it lands.</summary>
    public void OnUpdateApplying()
    {
        _checkUpdate.IsEnabled = false;
        _installUpdate.IsEnabled = false;
        SetUpdateStatus("Downloading and installing… Hypertree will restart.", Accent);
    }

    /// <summary>The download or install didn't complete — the found release is no longer installable.</summary>
    public void OnUpdateFailed()
    {
        _checkUpdate.IsEnabled = true;
        _installUpdate.IsEnabled = true;
        _installUpdate.IsVisible = false;
        _updateDot.IsVisible = false;
        SetUpdateStatus("Update failed — the download or install didn’t complete. Try again.", Warn);
    }

    private void SetUpdateStatus(string text, IBrush colour)
    {
        _updateStatus.Text = text;
        _updateStatus.Foreground = colour;
    }

    // ── Layout helpers ───────────────────────────────────────────────────────────────

    // The product version, read from the assembly (set by <Version> in the csproj), minus any "+commit".
    private static string AppVersion =>
        (System.Reflection.Assembly.GetExecutingAssembly()
            .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            is [System.Reflection.AssemblyInformationalVersionAttribute attr, ..]
            ? attr.InformationalVersion.Split('+')[0]
            : "0.0.0");

    private static Bitmap? LoadIcon()
    {
        try { return new Bitmap(AssetLoader.Open(new Uri("avares://hypertree/Assets/icon.png"))); }
        catch { return null; }
    }

    private static ToggleSwitch Toggle(bool value) => new()
    {
        IsChecked = value, OnContent = null, OffContent = null, MinWidth = 0,
    };

    // The map-style dropdown. Item order matches the MapStyle enum (Board, Metro, ASCII), so the selected
    // index is the enum value — see CurrentSettings.
    private static ComboBox MapStyleSelector(MapStyle style) => new()
    {
        MinWidth = 150,
        ItemsSource = new[] { "Board", "Metro", "ASCII" },
        SelectedIndex = (int)style,
    };

    // The desktop-label placement dropdown. Item order matches the LabelPlacement enum (Off first, then the
    // corners/edges), so the selected index is the enum value — read back in CurrentSettings.
    private static ComboBox LabelPlacementSelector(LabelPlacement placement) => new()
    {
        MinWidth = 150,
        ItemsSource = new[]
        {
            "Off", "Top left", "Top center", "Top right", "Bottom left", "Bottom center", "Bottom right",
        },
        SelectedIndex = (int)placement,
    };

    private static Control PageTitle(string title, string subtitle) => new StackPanel
    {
        Spacing = 3, Margin = new Thickness(0, 0, 0, 4),
        Children =
        {
            new TextBlock { Text = title, Foreground = Ink, FontSize = 20, FontWeight = FontWeight.SemiBold },
            new TextBlock { Text = subtitle, Foreground = Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap },
        },
    };

    private static Control Section(string text) => new TextBlock
    {
        Text = text.ToUpperInvariant(), Foreground = Accent, FontSize = 11, FontWeight = FontWeight.SemiBold,
        LetterSpacing = 0.6, Margin = new Thickness(2, 14, 0, 2),
    };

    // A rounded card holding rows, with a hairline between each.
    private static Control Card(params Control[] rows)
    {
        var stack = new StackPanel();
        for (int i = 0; i < rows.Length; i++)
        {
            if (i > 0) stack.Children.Add(new Border { Height = 1, Background = Stroke });
            stack.Children.Add(rows[i]);
        }
        return new Border
        {
            Background = SurfaceBg, BorderBrush = Stroke, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), ClipToBounds = true, Child = stack,
        };
    }

    // A setting: name (and an optional explanation under it) on the left, its control on the right.
    private static Control Row(string label, string? hint, Control control, bool compact = false)
    {
        var text = new StackPanel { Spacing = 3, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(new TextBlock { Text = label, Foreground = Ink, FontSize = 13, TextWrapping = TextWrapping.Wrap });
        if (hint is not null)
            text.Children.Add(new TextBlock { Text = hint, Foreground = Muted, FontSize = 11, TextWrapping = TextWrapping.Wrap });

        control.VerticalAlignment = VerticalAlignment.Center;
        control.HorizontalAlignment = HorizontalAlignment.Right;
        control.Margin = new Thickness(20, 0, 0, 0);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = compact ? new Thickness(16, 7, 12, 7) : new Thickness(16, 12, 14, 12),
        };
        Grid.SetColumn(text, 0);
        Grid.SetColumn(control, 1);
        grid.Children.Add(text);
        grid.Children.Add(control);
        return grid;
    }

    // A read-only fact: name on the left, a selectable value on the right (so it can be copied piecemeal).
    private static Control InfoRow(string label, string value)
    {
        var name = new TextBlock { Text = label, Foreground = Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center };
        var val = new SelectableTextBlock
        {
            Text = value, Foreground = Ink, FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap,
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("140,*"), Margin = new Thickness(16, 9, 14, 9) };
        Grid.SetColumn(name, 0);
        Grid.SetColumn(val, 1);
        grid.Children.Add(name);
        grid.Children.Add(val);
        return grid;
    }

    private static Control Note(string text, IBrush colour) => new TextBlock
    {
        Text = text, Foreground = colour, FontSize = 11, TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(16, 10, 14, 10),
    };

    private static Control Padded(Control child)
    {
        child.Margin = new Thickness(16, 12, 14, 4);
        return child;
    }

    // Buttons in a row at the left of a card, after its text.
    private static Control ActionRow(params Button[] buttons)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(16, 10, 14, 12) };
        foreach (var b in buttons) row.Children.Add(b);
        return row;
    }
}
