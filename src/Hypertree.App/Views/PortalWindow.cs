using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;
using Hypertree.App.Portals;
using Hypertree.Desktops;
using Hypertree.Portals;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Hypertree.App.Views;

/// <summary>
/// A portal: a small floating window showing a live view of another window — usually one on a different
/// desktop — that follows you across desktops. Pinned to every desktop and (by default) kept on top, like
/// <see cref="SwitcherWindow"/>.
///
/// The live view is a DWM thumbnail, so it costs nothing to keep up to date, but DWM paints it <em>over</em>
/// whatever this window draws in that rectangle. So the chrome (title strip, buttons, resize gutter) sits
/// around the body, never on it, and the crop selection is drawn by a separate window on top
/// (<see cref="PortalCropOverlay"/>). Input still reaches this window everywhere, thumbnail or not.
///
/// What a click does: the title strip drags, the edges resize, a click on the live view raises
/// <see cref="BorrowRequested"/> (the controller brings the real window here to use), the buttons jump to the
/// source / crop / close, and a right-click anywhere opens the full menu. The window itself only reports
/// these; <see cref="PortalController"/> decides what they do.
/// </summary>
internal sealed class PortalWindow : Window
{
    private static readonly IBrush Ink = Palette.InkBrush;
    private static readonly IBrush Muted = Palette.MutedBrush;
    private static readonly IBrush Accent = Palette.AccentBrush;
    private static readonly IBrush FrameBg = Palette.CardBgBrush;
    private static readonly IBrush FrameBorder = Palette.StrokeBrush;
    private static readonly IBrush BodyBg = new SolidColorBrush(Color.FromRgb(0x0B, 0x0E, 0x12));
    private static readonly IBrush Hover = new SolidColorBrush(Color.FromArgb(0x22, 0xFF, 0xFF, 0xFF));
    private static readonly FontFamily Mono = new("Cascadia Code,Consolas,monospace");

    private const double HeaderHeight = 24;  // DIPs
    private const double Gutter = 4;         // DIPs of frame around the body — the resize grip
    private const double DefaultBodyWidth = 480;
    private const double MinPortalWidth = 160, MinPortalHeight = 100;
    private const int TickMs = 400;          // source liveness / title / size poll
    private const int RelistMs = 1000;       // re-assert topmost (a surfacing window can bury us)

    /// <summary>The window this portal shows.</summary>
    public nint Source { get; }

    private readonly IDesktopController _desktops;
    private readonly Func<bool> _mayLift;
    private readonly string _processName;
    private readonly PortalState? _saved;
    private readonly int _cascade;
    private readonly DispatcherTimer _tick;
    private readonly DispatcherTimer _relift;
    private readonly TextBlock _title;
    private readonly TextBlock _notice;
    private readonly Border _body;
    private readonly MenuItem _topmostItem;

    private DwmThumbnail? _thumb;
    private PxRect? _crop;          // in source pixels; null = the whole window
    private PxRect _displayed;      // where the live view sits now, in client pixels
    private bool _topmost = true;
    private bool _pinned, _borrowed, _suppressed, _initialised, _shuttingDown;
    private bool _minimised;
    private (int W, int H) _sourceSize;

    // Full screen: the bounds to go back to (null while windowed).
    private (PixelPoint Position, double Width, double Height)? _restore;
    private readonly ShapePath _fullScreenIcon = PortalIcons.Create(PortalIcons.FullScreen, Muted);
    private bool _cropping; // the crop overlay is up: don't relift over it
    private Control? _resetCropButton; // shown only while there's a crop to undo

    // Our own drag (rather than the OS move loop) so it can snap to the screen's edges and corners.
    private bool _pressed, _dragging;
    private PixelPoint _dragWindowStart;
    private POINT _dragCursorStart;
    private const int DragThresholdPx = 4;
    private const double SnapDip = 20;

    /// <summary>↗ / menu: switch to the source's desktop and focus it.</summary>
    public event Action<PortalWindow>? JumpRequested;
    /// <summary>A click on the live view / menu: bring the real window here to use it.</summary>
    public event Action<PortalWindow>? BorrowRequested;
    /// <summary>✕ / menu: the user closed the portal.</summary>
    public event Action<PortalWindow>? CloseRequested;
    /// <summary>The source window no longer exists.</summary>
    public event Action<PortalWindow>? SourceGone;
    /// <summary>Position, size, crop or on-top changed — worth saving.</summary>
    public event Action<PortalWindow>? StateChanged;

    /// <param name="mayLift">Whether the portal may re-assert itself on top right now. False while one of
    /// Hypertree's own overlays (the navigation flash) is up, so the portal doesn't climb over it.</param>
    public PortalWindow(nint source, IDesktopController desktops, PortalState? saved, int cascade, Func<bool> mayLift)
    {
        Source = source;
        _desktops = desktops;
        _mayLift = mayLift;
        _saved = saved;
        _cascade = cascade;
        _processName = PortalNative.ProcessNameOf(source);
        _crop = saved?.Crop;
        _topmost = saved?.Topmost ?? true;

        RequestedThemeVariant = ThemeVariant.Dark;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.Manual;
        CanResize = true; // no OS frame, but BeginResizeDrag from the gutter handles
        ShowInTaskbar = false;
        ShowActivated = false; // appearing must not steal focus from the window you portalled
        Topmost = _topmost;
        Background = FrameBg;
        Title = "Portal";

        _title = new TextBlock
        {
            FontFamily = Mono, FontSize = 11, Foreground = Ink,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(6, 0, 6, 0),
        };
        _notice = new TextBlock
        {
            FontFamily = Mono, FontSize = 12, Foreground = Muted, TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center, Margin = new Thickness(12),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            IsVisible = false,
        };
        _body = new Border { Background = BodyBg, Cursor = new Cursor(StandardCursorType.Hand), Child = _notice };
        _body.PointerPressed += (_, e) => { if (e.GetCurrentPoint(_body).Properties.IsLeftButtonPressed) e.Handled = true; };
        _body.PointerReleased += OnBodyReleased;

        _topmostItem = new MenuItem { Header = "Always on top" };
        Content = BuildLayout();
        _resetCropButton!.IsVisible = _crop is not null;
        ContextMenu = BuildMenu();
        SyncTopmostTick();

        _tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TickMs) };
        _tick.Tick += (_, _) => Tick();
        _relift = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(RelistMs) };
        _relift.Tick += (_, _) => { if (_mayLift() && !_cropping) WindowFx.LiftTopmost(HostHandle); };
        KeyDown += (_, e) => { if (e.Key == Key.Escape && _restore is not null) { e.Handled = true; ToggleFullScreen(); } };

        _body.SizeChanged += (_, _) => PlaceThumbnail();
        ScalingChanged += (_, _) => PlaceThumbnail();
        PositionChanged += (_, _) => { if (_initialised) StateChanged?.Invoke(this); };
        SizeChanged += (_, _) => { if (_initialised) StateChanged?.Invoke(this); };

        // Size and place before the first show, so the portal appears where it belongs rather than at the
        // corner and then jumping. The thumbnail (which needs our handle) reports the same frame size later.
        _sourceSize = PortalNative.FrameSize(source);
        PlaceInitially();
    }

    /// <summary>This portal's own window handle.</summary>
    public nint HostHandle => TryGetPlatformHandle()?.Handle ?? 0;

    /// <summary>What to save so the portal comes back after a restart. Full screen is saved as the
    /// windowed bounds it would return to.</summary>
    public PortalState Snapshot()
    {
        var (pos, w, h) = _restore ?? (Position, ClientSize.Width, ClientSize.Height);
        return new((long)Source, _processName, pos.X, pos.Y, w, h, _crop, _topmost);
    }

    // ── Layout ───────────────────────────────────────────────────────────────────

    private Control BuildLayout()
    {
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 1, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                HeaderButton(PortalIcons.Create(PortalIcons.Jump, Muted), "Jump to source", () => JumpRequested?.Invoke(this)),
                (_resetCropButton = HeaderButton(PortalIcons.Create(PortalIcons.ResetCrop, Muted),
                                                 "Reset crop (show the whole window)", ResetCrop)),
                HeaderButton(PortalIcons.Create(PortalIcons.Crop, Muted), "Crop… (drag over the view)", BeginCrop),
                HeaderButton(_fullScreenIcon, "Full screen (double-click the strip; Esc to leave)", ToggleFullScreen),
                HeaderButton(PortalIcons.Create(PortalIcons.Close, Muted), "Close portal", () => CloseRequested?.Invoke(this)),
            },
        };
        var strip = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Height = HeaderHeight };
        Grid.SetColumn(_title, 0);
        Grid.SetColumn(buttons, 1);
        strip.Children.Add(_title);
        strip.Children.Add(buttons);

        // The strip is the drag handle (transparent but present so the whole strip takes the press). A
        // double-click toggles full screen.
        var header = new Border { Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.SizeAll), Child = strip };
        header.PointerPressed += OnHeaderPressed;
        header.PointerMoved += OnHeaderMoved;
        header.PointerReleased += OnHeaderReleased;

        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        Grid.SetRow(header, 0);
        Grid.SetRow(_body, 1);
        grid.Children.Add(header);
        grid.Children.Add(_body);

        var frame = new Border
        {
            BorderBrush = FrameBorder, BorderThickness = new Thickness(1),
            Padding = new Thickness(Gutter, 0, Gutter, Gutter),
            Child = grid,
        };

        // Resize handles over the frame's edges and corners. They overlap the body by a pixel or two, which is
        // fine: DWM may paint over them, but input still lands on them.
        var root = new Panel();
        root.Children.Add(frame);
        const double e = 6, c = 12;
        AddHandle(root, WindowEdge.North, StandardCursorType.TopSide, double.NaN, e, HorizontalAlignment.Stretch, VerticalAlignment.Top);
        AddHandle(root, WindowEdge.South, StandardCursorType.BottomSide, double.NaN, e, HorizontalAlignment.Stretch, VerticalAlignment.Bottom);
        AddHandle(root, WindowEdge.West, StandardCursorType.LeftSide, e, double.NaN, HorizontalAlignment.Left, VerticalAlignment.Stretch);
        AddHandle(root, WindowEdge.East, StandardCursorType.RightSide, e, double.NaN, HorizontalAlignment.Right, VerticalAlignment.Stretch);
        AddHandle(root, WindowEdge.NorthWest, StandardCursorType.TopLeftCorner, c, c, HorizontalAlignment.Left, VerticalAlignment.Top);
        AddHandle(root, WindowEdge.NorthEast, StandardCursorType.TopRightCorner, c, c, HorizontalAlignment.Right, VerticalAlignment.Top);
        AddHandle(root, WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner, c, c, HorizontalAlignment.Left, VerticalAlignment.Bottom);
        AddHandle(root, WindowEdge.SouthEast, StandardCursorType.BottomRightCorner, c, c, HorizontalAlignment.Right, VerticalAlignment.Bottom);
        return root;
    }

    private void AddHandle(Panel root, WindowEdge edge, StandardCursorType cursor, double width, double height,
                           HorizontalAlignment h, VerticalAlignment v)
    {
        var handle = new Border
        {
            Background = Brushes.Transparent, Cursor = new Cursor(cursor),
            Width = width, Height = height, HorizontalAlignment = h, VerticalAlignment = v,
        };
        handle.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(handle).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            BeginResizeDrag(edge, e);
        };
        root.Children.Add(handle);
    }

    private static Control HeaderButton(ShapePath icon, string tip, Action act)
    {
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.VerticalAlignment = VerticalAlignment.Center;
        var button = new Border
        {
            Width = 24, Height = 20, CornerRadius = new CornerRadius(4),
            Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = icon,
        };
        ToolTip.SetTip(button, tip);
        button.PointerEntered += (_, _) => { button.Background = Hover; icon.Stroke = Ink; };
        button.PointerExited += (_, _) => { button.Background = Brushes.Transparent; icon.Stroke = Muted; };
        button.PointerPressed += (_, e) => e.Handled = true; // don't start a drag of the strip underneath
        button.PointerReleased += (_, e) =>
        {
            e.Handled = true;
            if (e.InitialPressMouseButton == MouseButton.Left) act();
        };
        return button;
    }

    private ContextMenu BuildMenu()
    {
        MenuItem Item(string header, Action act)
        {
            var item = new MenuItem { Header = header, FontFamily = Mono, FontSize = 12 };
            item.Click += (_, _) => act();
            return item;
        }
        _topmostItem.FontFamily = Mono;
        _topmostItem.FontSize = 12;
        _topmostItem.Click += (_, _) => SetTopmost(!_topmost);

        return new ContextMenu
        {
            Items =
            {
                Item("Jump to source", () => JumpRequested?.Invoke(this)),
                Item("Use it here", () => BorrowRequested?.Invoke(this)),
                new Separator(),
                Item("Crop…", BeginCrop),
                Item("Crop to content (hide title bar)", CropToContent),
                Item("Reset crop", ResetCrop),
                new Separator(),
                Item("Fit portal to content", FitToContent),
                Item("Actual size", () => SizeToScale(1.0)),
                Item("Half size", () => SizeToScale(0.5)),
                Item("Full screen", ToggleFullScreen),
                new MenuItem
                {
                    Header = "Move to corner", FontFamily = Mono, FontSize = 12,
                    Items =
                    {
                        Item("Top left", () => MoveToCorner(PortalCorner.TopLeft)),
                        Item("Top right", () => MoveToCorner(PortalCorner.TopRight)),
                        Item("Bottom left", () => MoveToCorner(PortalCorner.BottomLeft)),
                        Item("Bottom right", () => MoveToCorner(PortalCorner.BottomRight)),
                    },
                },
                _topmostItem,
                new Separator(),
                Item("Close portal", () => CloseRequested?.Invoke(this)),
            },
        };
    }

    private void SyncTopmostTick()
        => _topmostItem.Icon = _topmost ? PortalIcons.Create(PortalIcons.Check, Accent) : null;

    // ── Lifecycle ────────────────────────────────────────────────────────────────

    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (_initialised) { EnsurePinned(); return; } // re-shown after a borrow
        WindowFx.SetToolWindow(HostHandle); // no taskbar / alt-tab entry; still clickable
        EnsurePinned();

        _thumb = new DwmThumbnail(HostHandle, Source);
        if (_thumb.SourceSize is { Width: > 0, Height: > 0 } size) _sourceSize = size;
        _minimised = PortalNative.IsMinimised(Source);
        _title.Text = PortalNative.TitleOf(Source);
        UpdateNotice();
        PlaceThumbnail();

        _tick.Start();
        if (_topmost) _relift.Start();
        _initialised = true;
    }

    // Saved geometry if we have it (and it's still on a screen — monitors come and go); otherwise a 480-wide
    // body at the source's aspect, docked to the bottom right of the screen under the cursor (each further
    // portal steps up-left so they don't stack exactly).
    private void PlaceInitially()
    {
        if (_saved is { } s && Screens.ScreenFromPoint(new PixelPoint(s.X + 16, s.Y + 16)) is not null)
        {
            Width = Math.Max(MinPortalWidth, s.Width);
            Height = Math.Max(MinPortalHeight, s.Height);
            Position = new PixelPoint(s.X, s.Y);
            return;
        }

        PxRect crop = PortalGeometry.EffectiveCrop(_crop, _sourceSize.W, _sourceSize.H);
        double aspect = crop.IsEmpty ? 0.75 : (double)crop.Height / crop.Width;
        double bodyH = Math.Clamp(DefaultBodyWidth * aspect, 120, 640);
        Width = DefaultBodyWidth + 2 * Gutter + 2;
        Height = bodyH + HeaderHeight + Gutter + 2;

        Screen? screen = Screens.ScreenFromPoint(CursorPosition()) ?? Screens.Primary;
        if (screen is null) return;
        double scale = screen.Scaling;
        int margin = (int)(24 * scale), step = (int)(32 * scale) * _cascade;
        int x = screen.WorkingArea.Right - (int)(Width * scale) - margin - step;
        int y = screen.WorkingArea.Bottom - (int)(Height * scale) - margin - step;
        Position = new PixelPoint(Math.Max(screen.WorkingArea.X, x), Math.Max(screen.WorkingArea.Y, y));
    }

    private static PixelPoint CursorPosition()
        => GetCursorPos(out POINT p) ? new PixelPoint(p.X, p.Y) : default;

    /// <summary>Pin again after the shell restarted (a new explorer.exe has no record of the old pin).</summary>
    public void Repin()
    {
        _pinned = false;
        if (IsVisible) EnsurePinned();
    }

    private void EnsurePinned()
    {
        if (_pinned) return;
        nint h = HostHandle;
        if (h == 0) return;
        try { _desktops.PinWindow(h); _pinned = true; }
        catch (Exception ex) { Diagnostics.Swallowed(ex, "PortalWindow.EnsurePinned"); }
    }

    /// <summary>While the real window is borrowed onto this desktop the portal steps aside (hidden), and
    /// comes back when it's sent home.</summary>
    public void SetBorrowed(bool borrowed)
    {
        _borrowed = borrowed;
        ApplyVisibility();
    }

    /// <summary>Hidden while Hypertree's map / overlay is up (it would otherwise sit on top of it), like the
    /// switcher. Also how the portal is first shown: the controller sets the current state on a new portal.</summary>
    public void SetSuppressed(bool suppressed)
    {
        _suppressed = suppressed;
        ApplyVisibility();
    }

    // Shown unless borrowed or suppressed. Re-pinned on every show, since hiding can drop the pin.
    private void ApplyVisibility()
    {
        if (_shuttingDown) return;
        if (_borrowed || _suppressed)
        {
            if (!IsVisible) return;
            _tick.Stop();
            _relift.Stop();
            Hide();
            return;
        }
        if (IsVisible) return;
        _pinned = false;
        Show(); // the first show initialises in OnOpened
        EnsurePinned();
        if (!_initialised) return;
        _tick.Start();
        if (_topmost) _relift.Start();
        Tick();
        PlaceThumbnail();
    }

    /// <summary>Close for good: stop the timers and release the thumbnail before the window goes.</summary>
    public void Shutdown()
    {
        if (_shuttingDown) return;
        _shuttingDown = true;
        _tick.Stop();
        _relift.Stop();
        _thumb?.Dispose();
        _thumb = null;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        _tick.Stop();
        _relift.Stop();
        _thumb?.Dispose();
        _thumb = null;
        base.OnClosed(e);
    }

    // ── The live view ────────────────────────────────────────────────────────────

    private void Tick()
    {
        if (!PortalNative.IsAlive(Source)) { SourceGone?.Invoke(this); return; }

        string title = PortalNative.TitleOf(Source);
        if (title != _title.Text) _title.Text = title;

        bool minimised = PortalNative.IsMinimised(Source);
        (int, int) size = _thumb?.SourceSize ?? (0, 0);
        if (minimised == _minimised && size == _sourceSize) return;
        _minimised = minimised;
        _sourceSize = size;
        UpdateNotice();
        PlaceThumbnail();
    }

    // The body shows a line of text only when there's no live view to show (DWM would paint over it otherwise).
    private void UpdateNotice()
    {
        string text = _thumb is not { Ok: true } ? "This window can't be shown in a portal."
                    : _minimised ? "Minimised — click to restore it (it stays on its own desktop)."
                    : "";
        _notice.Text = text;
        _notice.IsVisible = text.Length > 0;
    }

    private void PlaceThumbnail()
    {
        if (_thumb is not { Ok: true } || _borrowed) return;
        PxRect body = BodyPixels();
        if (_minimised || body.IsEmpty || _sourceSize.W <= 0 || _sourceSize.H <= 0)
        {
            _thumb.Hide();
            _displayed = default;
            return;
        }
        PxRect crop = PortalGeometry.EffectiveCrop(_crop, _sourceSize.W, _sourceSize.H);
        _displayed = PortalGeometry.Fit(crop.Width, crop.Height, body);
        _thumb.Place(_displayed, crop);
    }

    // The body's rectangle in this window's physical client pixels (borderless, so client = window).
    private PxRect BodyPixels()
    {
        Point? origin = _body.TranslatePoint(new Point(0, 0), this);
        if (origin is not { } o) return default;
        double s = RenderScaling;
        return new PxRect((int)Math.Round(o.X * s), (int)Math.Round(o.Y * s),
                          (int)Math.Round(_body.Bounds.Width * s), (int)Math.Round(_body.Bounds.Height * s));
    }

    private void OnBodyReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        e.Handled = true;
        if (_minimised) { PortalNative.RestoreWithoutFocus(Source); Tick(); return; }
        BorrowRequested?.Invoke(this);
    }

    // ── Crop and size ────────────────────────────────────────────────────────────

    /// <summary>Open the crop overlay over the live view; a drag there becomes the new crop.</summary>
    public void BeginCrop()
    {
        if (_thumb is not { Ok: true } || _displayed.IsEmpty) return;
        PxRect shown = _displayed;
        var onScreen = new PxRect(Position.X + shown.Left, Position.Y + shown.Top, shown.Width, shown.Height);
        var overlay = new PortalCropOverlay(onScreen, canReset: _crop is not null);
        _cropping = true;
        overlay.Closed += (_, _) => _cropping = false;
        overlay.ResetRequested += ResetCrop;
        overlay.Completed += selection =>
        {
            PxRect current = PortalGeometry.EffectiveCrop(_crop, _sourceSize.W, _sourceSize.H);
            if (PortalGeometry.CropFromSelection(selection, new PxRect(0, 0, shown.Width, shown.Height), current) is not { } crop)
                return;
            SetCrop(crop);
        };
        overlay.Show();
    }

    private void CropToContent()
    {
        if (PortalNative.ContentArea(Source) is not { } area) return;
        SetCrop(area);
    }

    private void ResetCrop()
    {
        if (_crop is not null) SetCrop(null);
    }

    // Apply a new crop (null = the whole window): show or hide the reset button, and refit to its aspect.
    private void SetCrop(PxRect? crop)
    {
        _crop = crop;
        if (_resetCropButton is not null) _resetCropButton.IsVisible = crop is not null;
        FitToContent();
    }

    /// <summary>Keep the body's width and set its height to the content's aspect, so nothing is letterboxed.</summary>
    private void FitToContent()
    {
        PxRect crop = PortalGeometry.EffectiveCrop(_crop, _sourceSize.W, _sourceSize.H);
        PxRect body = BodyPixels();
        if (crop.IsEmpty || body.IsEmpty) { PlaceThumbnail(); return; }
        ResizeBodyTo(body.Width, PortalGeometry.HeightForWidth(crop, body.Width));
    }

    /// <summary>Show the content at <paramref name="scale"/> of its real pixel size (1.0 = actual size).</summary>
    private void SizeToScale(double scale)
    {
        PxRect crop = PortalGeometry.EffectiveCrop(_crop, _sourceSize.W, _sourceSize.H);
        if (crop.IsEmpty) return;
        ResizeBodyTo((int)Math.Round(crop.Width * scale), (int)Math.Round(crop.Height * scale));
    }

    // Resize the window so the body is the given physical size, clamped to a usable minimum and to the screen.
    private void ResizeBodyTo(int bodyWidthPx, int bodyHeightPx)
    {
        double s = RenderScaling;
        double chromeW = Bounds.Width - _body.Bounds.Width;
        double chromeH = Bounds.Height - _body.Bounds.Height;
        double w = bodyWidthPx / s + chromeW, h = bodyHeightPx / s + chromeH;

        if (Screens.ScreenFromWindow(this) is { } screen)
        {
            double maxW = screen.WorkingArea.Width / screen.Scaling, maxH = screen.WorkingArea.Height / screen.Scaling;
            double fit = Math.Min(1.0, Math.Min(maxW / w, maxH / h)); // shrink both to keep the aspect
            w *= fit; h *= fit;
        }
        Width = Math.Max(MinPortalWidth, w);
        Height = Math.Max(MinPortalHeight, h);
        PlaceThumbnail();
        StateChanged?.Invoke(this);
    }

    // ── Moving: snapping drag, corners, full screen ─────────────────────────────

    private void OnHeaderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control header || !e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (e.ClickCount == 2) { _pressed = false; ToggleFullScreen(); return; }
        _pressed = true;
        _dragging = false;
        GetCursorPos(out _dragCursorStart);
        _dragWindowStart = Position;
        e.Pointer.Capture(header);
    }

    private void OnHeaderMoved(object? sender, PointerEventArgs e)
    {
        if (!_pressed || !GetCursorPos(out POINT now)) return;
        int dx = now.X - _dragCursorStart.X, dy = now.Y - _dragCursorStart.Y;
        if (!_dragging)
        {
            if (dx * dx + dy * dy < DragThresholdPx * DragThresholdPx) return;
            _dragging = true;
            // Dragging a full-screen portal un-fullscreens it under the cursor, as Windows does for a
            // maximised window: keep the grab point at the same fraction of the strip's width.
            if (_restore is { } r)
            {
                double frac = Bounds.Width > 0 ? (_dragCursorStart.X - Position.X) / (Bounds.Width * RenderScaling) : 0.5;
                ExitFullScreen(r, keepPosition: false);
                int newW = (int)(r.Width * RenderScaling);
                _dragWindowStart = new PixelPoint(_dragCursorStart.X - (int)(frac * newW), _dragCursorStart.Y - (int)(HeaderHeight / 2 * RenderScaling));
            }
        }

        var target = new PixelPoint(_dragWindowStart.X + dx, _dragWindowStart.Y + dy);
        Screen? screen = Screens.ScreenFromPoint(new PixelPoint(now.X, now.Y));
        // Snap unless Shift is held (move freely, e.g. partly off screen).
        if (screen is not null && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            var size = PixelSize();
            var (x, y) = PortalGeometry.Snap(new PxRect(target.X, target.Y, size.Width, size.Height),
                                             ToPx(screen.WorkingArea), ToPx(screen.Bounds),
                                             (int)Math.Round(SnapDip * screen.Scaling));
            target = new PixelPoint(x, y);
        }
        Position = target;
    }

    private void OnHeaderReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_pressed) return;
        _pressed = false;
        e.Pointer.Capture(null);
        if (_dragging) { _dragging = false; StateChanged?.Invoke(this); }
    }

    private void MoveToCorner(PortalCorner corner)
    {
        if (_restore is { } r) ExitFullScreen(r, keepPosition: false);
        if (Screens.ScreenFromWindow(this) is not { } screen) return;
        var size = PixelSize();
        var (x, y) = PortalGeometry.InCorner(corner, size.Width, size.Height, ToPx(screen.WorkingArea));
        Position = new PixelPoint(x, y);
        StateChanged?.Invoke(this);
    }

    /// <summary>Fill the portal's whole screen (taskbar included) with the live view, or go back.</summary>
    private void ToggleFullScreen()
    {
        if (_restore is { } r) { ExitFullScreen(r, keepPosition: true); return; }
        if (Screens.ScreenFromWindow(this) is not { } screen) return;
        _restore = (Position, Width, Height);
        Position = screen.Bounds.Position;
        Width = screen.Bounds.Width / screen.Scaling;
        Height = screen.Bounds.Height / screen.Scaling;
        _fullScreenIcon.Data = Geometry.Parse(PortalIcons.ExitFullScreen);
        if (_topmost && _mayLift()) WindowFx.LiftTopmost(HostHandle);
        PlaceThumbnail();
        StateChanged?.Invoke(this);
    }

    private void ExitFullScreen((PixelPoint Position, double Width, double Height) r, bool keepPosition)
    {
        _restore = null;
        Width = r.Width;
        Height = r.Height;
        if (keepPosition) Position = r.Position;
        _fullScreenIcon.Data = Geometry.Parse(PortalIcons.FullScreen);
        PlaceThumbnail();
        StateChanged?.Invoke(this);
    }

    private PixelSize PixelSize()
        => new((int)Math.Round(Bounds.Width * RenderScaling), (int)Math.Round(Bounds.Height * RenderScaling));

    private static PxRect ToPx(PixelRect r) => new(r.X, r.Y, r.Width, r.Height);

    private void SetTopmost(bool topmost)
    {
        _topmost = topmost;
        Topmost = topmost;
        if (topmost) { _relift.Start(); WindowFx.LiftTopmost(HostHandle); } else _relift.Stop();
        SyncTopmostTick();
        StateChanged?.Invoke(this);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct POINT { public int X, Y; }
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
}
