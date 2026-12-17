using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Hypertree.Portals;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Hypertree.App.Views;

/// <summary>
/// A brief spotlight on a window, so after a jump you can see at a glance which screen (and which of many
/// windows) you landed on: every screen dims except a rounded cut-out over the window, which gets a wide,
/// soft accent glow. It fades in, holds, fades out and closes itself.
///
/// One click-through, non-activating, topmost window per screen rather than one spanning them all: each is
/// laid out at its own monitor's scaling, so the cut-out lines up on mixed-DPI setups. A window straddling
/// two screens gets its cut-out (and glow) drawn in both.
/// </summary>
internal sealed class WindowHighlight : Window
{
    private const int FadeInMs = 150, HoldMs = 900, FadeOutMs = 600;
    private const double CornerRadius_ = 8; // Windows 11's window corner radius, in DIPs
    private static readonly Color DimColor = Color.FromArgb(0x99, 0x00, 0x00, 0x00);

    private readonly PixelRect _screen;
    private readonly PxRect _frame;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private long _startedAt;

    /// <summary>Spotlight <paramref name="frame"/> (a window's visible frame, physical screen pixels) across
    /// <paramref name="screens"/>.</summary>
    public static void Flash(PxRect frame, IReadOnlyList<Screen> screens)
    {
        if (frame.IsEmpty) return;
        foreach (Screen screen in screens) new WindowHighlight(screen.Bounds, frame).Show();
    }

    private WindowHighlight(PixelRect screen, PxRect frame)
    {
        _screen = screen;
        _frame = frame;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = screen.Position;
        CanResize = false;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Background = Brushes.Transparent;
        TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
        Opacity = 0; // until laid out at the scaling of the monitor it actually landed on
        _timer.Tick += (_, _) => Animate();
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        nint handle = TryGetPlatformHandle()?.Handle ?? 0;
        WindowFx.SetClickThrough(handle);
        double s = RenderScaling;
        double w = _screen.Width / s, h = _screen.Height / s;
        Width = w;
        Height = h;
        Position = _screen.Position;

        // The window's frame in this screen's DIPs (it may lie partly or wholly off this screen).
        var hole = new Rect((_frame.Left - _screen.X) / s, (_frame.Top - _screen.Y) / s, _frame.Width / s, _frame.Height / s);
        Content = BuildSpotlight(new Rect(0, 0, w, h), hole);

        WindowFx.LiftTopmost(handle);
        _startedAt = Environment.TickCount64;
        _timer.Start();
    }

    private static Control BuildSpotlight(Rect whole, Rect hole)
    {
        var canvas = new Canvas { Width = whole.Width, Height = whole.Height };

        // Dim everything but a rounded cut-out over the window (even-odd: the inner shape punches through).
        canvas.Children.Add(new ShapePath
        {
            Fill = new SolidColorBrush(DimColor),
            Data = new GeometryGroup
            {
                FillRule = FillRule.EvenOdd,
                Children =
                {
                    new RectangleGeometry(whole),
                    new RectangleGeometry(hole, CornerRadius_, CornerRadius_),
                },
            },
        });

        // A crisp accent edge with three stacked glows outside it — tight and bright, a medium halo, and a
        // wide soft falloff — so the light spreads well out into the dim and fades gradually.
        Color a = Palette.AccentBrush is ISolidColorBrush b ? b.Color : Colors.DeepSkyBlue;
        var glow = new Border
        {
            Width = hole.Width, Height = hole.Height,
            BorderBrush = Palette.AccentBrush,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(CornerRadius_),
            BoxShadow = new BoxShadows(
                new BoxShadow { Blur = 8, Spread = 1, Color = Color.FromArgb(0xE6, a.R, a.G, a.B) },
                new[]
                {
                    new BoxShadow { Blur = 28, Spread = 6, Color = Color.FromArgb(0x99, a.R, a.G, a.B) },
                    new BoxShadow { Blur = 72, Spread = 16, Color = Color.FromArgb(0x55, a.R, a.G, a.B) },
                }),
        };
        Canvas.SetLeft(glow, hole.X);
        Canvas.SetTop(glow, hole.Y);
        canvas.Children.Add(glow);
        return canvas;
    }

    private void Animate()
    {
        long t = Environment.TickCount64 - _startedAt;
        if (t < FadeInMs) Opacity = Ease((double)t / FadeInMs);
        else if (t < FadeInMs + HoldMs) Opacity = 1;
        else if (t < FadeInMs + HoldMs + FadeOutMs) Opacity = 1 - Ease((double)(t - FadeInMs - HoldMs) / FadeOutMs);
        else { _timer.Stop(); Close(); }
    }

    private static double Ease(double x) => 1 - Math.Pow(1 - Math.Clamp(x, 0, 1), 3); // ease-out cubic
}
