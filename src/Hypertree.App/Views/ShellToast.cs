using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Hypertree.App.Views;

/// <summary>
/// A card centred on the primary screen saying Hypertree is waiting for Windows Explorer. While explorer.exe
/// is down there is no shell to switch desktops with, so every Hypertree hotkey does nothing. Without this,
/// that reads as Hypertree having hung.
/// </summary>
/// <remarks>
/// Not an Action Center notification: those are drawn by the shell, which is exactly what has gone. It
/// stays up for as long as explorer is down, then briefly says Hypertree is ready again and fades out.
/// Click-through and non-activating like the taskbar label, so it never takes focus or blocks a click on
/// whatever is underneath (Task Manager, most likely).
/// </remarks>
internal sealed class ShellToast : Window
{
    private static readonly TimeSpan Fade = TimeSpan.FromMilliseconds(180);
    private static readonly TimeSpan ReadyHold = TimeSpan.FromSeconds(2);
    private static readonly IBrush Waiting = new SolidColorBrush(Color.Parse("#F5B342")); // amber: not working right now
    private static readonly IBrush Ready = new SolidColorBrush(Palette.Here);           // green: back

    private readonly Border _card;
    private readonly Border _dot;
    private readonly TextBlock _title;
    private readonly TextBlock _body;
    private readonly TextBlock _hint;
    private DispatcherTimer? _pending; // the hold-then-fade after "ready", or the hide after a fade
    private bool _styled;
    private bool _live; // shown for real (not a design shot), so it should centre itself on screen

    public ShellToast()
    {
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        SizeToContent = SizeToContent.WidthAndHeight;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;

        _dot = new Border { Width = 10, Height = 10, CornerRadius = new CornerRadius(5), VerticalAlignment = VerticalAlignment.Center };
        _title = new TextBlock { Foreground = Palette.InkBrush, FontSize = 17, FontWeight = FontWeight.SemiBold };
        _body = new TextBlock { Foreground = Palette.InkBrush, FontSize = 13, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };
        _hint = new TextBlock { Foreground = Palette.MutedBrush, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxWidth = 420 };

        _card = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF2, Palette.CardBg.R, Palette.CardBg.G, Palette.CardBg.B)),
            BorderBrush = Palette.StrokeBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(22, 18),
            Opacity = 0,
            Transitions = new Transitions { new DoubleTransition { Property = OpacityProperty, Duration = Fade } },
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { _dot, _title } },
                    _body,
                    _hint,
                },
            },
        };
        Content = _card;

        LayoutUpdated += (_, _) => Center();
    }

    /// <summary>Whether the "waiting for Explorer" message is what's showing.</summary>
    public bool IsWaiting { get; private set; }

    /// <summary>Show (or keep showing) the waiting message. Stays until <see cref="ShowReady"/>.</summary>
    public void ShowWaiting()
    {
        if (IsWaiting && IsVisible) { Lift(); return; }
        IsWaiting = true;
        Compose(waiting: true);
        Appear();
    }

    /// <summary>Say Hypertree is working again, then fade out. Does nothing unless the waiting message is
    /// up, so a reconnect the user never saw a problem with doesn't pop anything.</summary>
    public void ShowReady()
    {
        if (!IsWaiting) return;
        IsWaiting = false;
        Compose(waiting: false);
        Appear();
        Schedule(ReadyHold, Disappear);
    }

    /// <summary>Set the card's content for either state without showing it. Also the design-shot entry.</summary>
    internal void Compose(bool waiting)
    {
        if (waiting)
            SetText(Waiting,
                "Waiting for Windows Explorer",
                "Windows Explorer (explorer.exe) has stopped, so Hypertree can't switch desktops right now. " +
                "Hypertree will start working again by itself as soon as Explorer is back.",
                "If Explorer doesn't come back, press Ctrl+Shift+Esc, choose Run new task, and enter explorer.");
        else
            SetText(Ready, "Hypertree is ready", "Windows Explorer is back.", null);
    }

    /// <summary>Design shots only: show the card at full opacity with no fade, so a render captures it.</summary>
    internal void ForStill()
    {
        _card.Transitions = null;
        _card.Opacity = 1;
    }

    private void SetText(IBrush dot, string title, string body, string? hint)
    {
        _dot.Background = dot;
        _title.Text = title;
        _body.Text = body;
        _hint.Text = hint;
        _hint.IsVisible = hint is not null;
    }

    private void Appear()
    {
        Cancel();
        _live = true;
        if (!IsVisible) Show();
        if (!_styled && TryGetPlatformHandle() is { } h)
        {
            WindowFx.SetClickThrough(h.Handle);
            WindowFx.DisableTransitions(h.Handle);
            _styled = true;
        }
        Lift();
        _card.Opacity = 1;
    }

    private void Disappear()
    {
        _card.Opacity = 0;
        Schedule(Fade, () => { if (_card.Opacity == 0) Hide(); });
    }

    // A restarting explorer brings its own always-on-top windows (the taskbar) up over ours.
    private void Lift() => WindowFx.LiftTopmost(TryGetPlatformHandle()?.Handle ?? 0);

    private void Schedule(TimeSpan after, Action then)
    {
        Cancel();
        _pending = new DispatcherTimer { Interval = after };
        _pending.Tick += (_, _) => { Cancel(); then(); };
        _pending.Start();
    }

    private void Cancel()
    {
        _pending?.Stop();
        _pending = null;
    }

    // Centre on the primary screen, in physical pixels since Position is.
    private void Center()
    {
        if (!_live || !IsVisible || Bounds.Width <= 0) return;
        Screen? screen = Screens.Primary ?? (Screens.All.Count > 0 ? Screens.All[0] : null);
        if (screen is null) return;
        double scale = screen.Scaling;
        PixelRect area = screen.WorkingArea;
        var at = new PixelPoint(area.X + (area.Width - (int)(Bounds.Width * scale)) / 2,
                                area.Y + (area.Height - (int)(Bounds.Height * scale)) / 2);
        if (Position != at) Position = at;
    }
}
