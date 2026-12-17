using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Hypertree.Portals;

namespace Hypertree.App.Views;

/// <summary>
/// The crop picker for a <see cref="PortalWindow"/>: a dimmed, topmost window laid exactly over the portal's
/// live view, where you drag out the part to keep. It exists because DWM paints a thumbnail over everything
/// its host window draws — a selection drawn by the portal itself would be hidden under the live view.
/// A drag raises <see cref="Completed"/> with the selection in this window's physical pixels (origin at its
/// top-left, i.e. the live view's); a click, Esc, or clicking elsewhere cancels.
/// </summary>
internal sealed class PortalCropOverlay : Window
{
    private static readonly IBrush Dim = new SolidColorBrush(Color.FromArgb(0x66, 0x00, 0x00, 0x00));
    private static readonly IBrush SelectionFill = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF));

    private readonly PxRect _screenRect;
    private readonly Canvas _canvas;
    private readonly Rectangle _selection;
    private Point? _start;
    private bool _done;

    /// <summary>The dragged selection, in physical pixels relative to the overlay's top-left.</summary>
    public event Action<PxRect>? Completed;

    /// <summary>R — drop the current crop and show the whole window again.</summary>
    public event Action? ResetRequested;

    /// <param name="canReset">The portal is cropped now, so R (reset) is offered.</param>
    public PortalCropOverlay(PxRect screenRect, bool canReset)
    {
        _screenRect = screenRect;
        RequestedThemeVariant = ThemeVariant.Dark;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = new PixelPoint(screenRect.Left, screenRect.Top);
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        Background = Dim; // not fully transparent, so the whole area takes the drag
        Cursor = new Cursor(StandardCursorType.Cross);

        _selection = new Rectangle
        {
            Stroke = Palette.AccentBrush, StrokeThickness = 2, Fill = SelectionFill, IsVisible = false,
        };
        _canvas = new Canvas { Background = Brushes.Transparent };
        _canvas.Children.Add(_selection);

        var hint = new Border
        {
            Background = Palette.CardBgBrush, CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 3),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 8, 0, 0), IsHitTestVisible = false,
            Child = new TextBlock
            {
                Text = canReset ? "Drag to crop · R to reset · Esc to cancel" : "Drag to crop · Esc to cancel",
                FontSize = 11, Foreground = Palette.InkBrush,
                FontFamily = new FontFamily("Cascadia Code,Consolas,monospace"),
            },
        };
        Content = new Panel { Children = { _canvas, hint } };

        _canvas.PointerPressed += OnPressed;
        _canvas.PointerMoved += OnMoved;
        _canvas.PointerReleased += OnReleased;
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; Finish(null); }
            else if (e.Key == Key.R && canReset) { e.Handled = true; Finish(null); ResetRequested?.Invoke(); }
        };
        Deactivated += (_, _) => Finish(null); // clicked away — treat as cancel
    }

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        // Size from the scaling of the monitor we actually landed on, so the overlay covers the live view
        // exactly on mixed-DPI setups.
        Width = _screenRect.Width / RenderScaling;
        Height = _screenRect.Height / RenderScaling;
        Position = new PixelPoint(_screenRect.Left, _screenRect.Top);
        Activate();
        Focus();
    }

    private void OnPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(_canvas).Properties.IsLeftButtonPressed) return;
        _start = e.GetPosition(_canvas);
        e.Pointer.Capture(_canvas);
        e.Handled = true;
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        if (_start is not { } a) return;
        Point b = e.GetPosition(_canvas);
        Rect r = new Rect(a, b).Normalize();
        Canvas.SetLeft(_selection, r.X);
        Canvas.SetTop(_selection, r.Y);
        _selection.Width = r.Width;
        _selection.Height = r.Height;
        _selection.IsVisible = true;
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_start is not { } a) return;
        _start = null;
        e.Pointer.Capture(null);
        Rect r = new Rect(a, e.GetPosition(_canvas)).Normalize();
        double s = RenderScaling;
        Finish(new PxRect((int)Math.Round(r.X * s), (int)Math.Round(r.Y * s),
                          (int)Math.Round(r.Width * s), (int)Math.Round(r.Height * s)));
    }

    private void Finish(PxRect? selection)
    {
        if (_done) return;
        _done = true;
        Close();
        // A click (no real drag) cancels; the portal applies the minimum crop size on top of this.
        if (selection is { Width: >= 4, Height: >= 4 } s) Completed?.Invoke(s);
    }
}
