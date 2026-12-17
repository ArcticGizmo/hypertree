namespace Hypertree.Portals;

/// <summary>An integer rectangle in physical pixels (origin + size). Used for portal crops (in the source
/// window's own pixels) and for where a portal draws its live view (in the portal's client pixels).</summary>
public readonly record struct PxRect(int Left, int Top, int Width, int Height)
{
    public int Right => Left + Width;
    public int Bottom => Top + Height;
    public bool IsEmpty => Width <= 0 || Height <= 0;
}

/// <summary>A corner of the screen a portal can be sent to.</summary>
public enum PortalCorner { TopLeft, TopRight, BottomLeft, BottomRight }

/// <summary>
/// The pure maths behind a portal: letterboxing the source into the portal body, turning a selection
/// dragged over the live view into a crop of the source, and keeping a saved crop inside a source that
/// may have shrunk since. Kept out of the view so it can be tested without a window.
/// </summary>
public static class PortalGeometry
{
    /// <summary>Smallest crop edge, in source pixels. A drag smaller than this reads as a click, and a
    /// sliver-sized crop would be unusable anyway.</summary>
    public const int MinCropPx = 16;

    /// <summary>The largest rectangle with the content's aspect ratio that fits centred inside
    /// <paramref name="box"/> (letterboxing). An empty content or box yields an empty rectangle.</summary>
    public static PxRect Fit(int contentWidth, int contentHeight, PxRect box)
    {
        if (contentWidth <= 0 || contentHeight <= 0 || box.IsEmpty) return new PxRect(box.Left, box.Top, 0, 0);
        double scale = Math.Min((double)box.Width / contentWidth, (double)box.Height / contentHeight);
        int w = Math.Max(1, (int)Math.Round(contentWidth * scale));
        int h = Math.Max(1, (int)Math.Round(contentHeight * scale));
        return new PxRect(box.Left + (box.Width - w) / 2, box.Top + (box.Height - h) / 2, w, h);
    }

    /// <summary>
    /// The crop of the source that a selection dragged over the live view stands for. <paramref name="displayed"/>
    /// is where the live view currently sits and <paramref name="currentCrop"/> is the part of the source it
    /// shows (so a crop of a crop narrows further). The selection is clipped to the displayed area first.
    /// Returns null when what's left is too small to be a deliberate crop.
    /// </summary>
    public static PxRect? CropFromSelection(PxRect selection, PxRect displayed, PxRect currentCrop)
    {
        if (displayed.IsEmpty || currentCrop.IsEmpty) return null;
        int l = Math.Clamp(selection.Left, displayed.Left, displayed.Right);
        int t = Math.Clamp(selection.Top, displayed.Top, displayed.Bottom);
        int r = Math.Clamp(selection.Right, displayed.Left, displayed.Right);
        int b = Math.Clamp(selection.Bottom, displayed.Top, displayed.Bottom);
        if (r <= l || b <= t) return null;

        double sx = (double)currentCrop.Width / displayed.Width;
        double sy = (double)currentCrop.Height / displayed.Height;
        int cl = currentCrop.Left + (int)Math.Round((l - displayed.Left) * sx);
        int ct = currentCrop.Top + (int)Math.Round((t - displayed.Top) * sy);
        int cr = currentCrop.Left + (int)Math.Round((r - displayed.Left) * sx);
        int cb = currentCrop.Top + (int)Math.Round((b - displayed.Top) * sy);
        var crop = new PxRect(cl, ct, cr - cl, cb - ct);
        return crop.Width < MinCropPx || crop.Height < MinCropPx ? null : crop;
    }

    /// <summary>
    /// The part of a <paramref name="sourceWidth"/>×<paramref name="sourceHeight"/> source a portal should show:
    /// the saved crop clipped to the source as it is now, or the whole source when there is no crop or the
    /// source has shrunk until the crop no longer usefully overlaps it.
    /// </summary>
    public static PxRect EffectiveCrop(PxRect? crop, int sourceWidth, int sourceHeight)
    {
        var whole = new PxRect(0, 0, Math.Max(0, sourceWidth), Math.Max(0, sourceHeight));
        if (crop is not { } c) return whole;
        int l = Math.Clamp(c.Left, 0, whole.Width);
        int t = Math.Clamp(c.Top, 0, whole.Height);
        int r = Math.Clamp(c.Right, 0, whole.Width);
        int b = Math.Clamp(c.Bottom, 0, whole.Height);
        if (r - l < MinCropPx || b - t < MinCropPx) return whole;
        return new PxRect(l, t, r - l, b - t);
    }

    /// <summary>
    /// Where a portal being dragged should land, for the screen under the cursor:
    /// <list type="number">
    /// <item>kept on the screen (<paramref name="bounds"/>) — so dragging into an edge stops flush against it
    /// however far you overshoot, which matters on the right and bottom where the window sticks out past the
    /// cursor and a plain "within N pixels" test is overshot at once;</item>
    /// <item>then pulled flush to the nearest edge within <paramref name="threshold"/> pixels, from either
    /// side — the work area's edges (top of the taskbar) and the screen's own (bottom of the taskbar).</item>
    /// </list>
    /// Each axis is independent, so a drag into a corner lands in it. A window bigger than the screen is
    /// aligned to its top-left.
    /// </summary>
    public static (int X, int Y) Snap(PxRect window, PxRect workArea, PxRect bounds, int threshold)
    {
        int x = SnapAxis(window.Left, window.Width, bounds.Left, bounds.Right,
                         new[] { workArea.Left, workArea.Right, bounds.Left, bounds.Right }, threshold);
        int y = SnapAxis(window.Top, window.Height, bounds.Top, bounds.Bottom,
                         new[] { workArea.Top, workArea.Bottom, bounds.Top, bounds.Bottom }, threshold);
        return (x, y);
    }

    private static int SnapAxis(int start, int size, int min, int max, int[] edges, int threshold)
    {
        if (size >= max - min) return min; // bigger than the screen: nothing to snap, align to its start
        int pos = Math.Clamp(start, min, max - size);
        int best = pos, bestDistance = threshold + 1;
        foreach (int edge in edges)
        {
            // Either this window's start edge or its end edge can meet the target edge; stay on screen.
            foreach (int candidate in new[] { edge, edge - size })
            {
                int distance = Math.Abs(candidate - pos);
                if (distance >= bestDistance || candidate < min || candidate + size > max) continue;
                best = candidate;
                bestDistance = distance;
            }
        }
        return best;
    }

    /// <summary>The top-left that puts a <paramref name="width"/>×<paramref name="height"/> window flush
    /// into <paramref name="corner"/> of <paramref name="area"/>.</summary>
    public static (int X, int Y) InCorner(PortalCorner corner, int width, int height, PxRect area) => corner switch
    {
        PortalCorner.TopLeft => (area.Left, area.Top),
        PortalCorner.TopRight => (area.Right - width, area.Top),
        PortalCorner.BottomLeft => (area.Left, area.Bottom - height),
        _ => (area.Right - width, area.Bottom - height),
    };

    /// <summary>The body height that shows a <paramref name="crop"/> at <paramref name="bodyWidth"/> without
    /// letterboxing — what "fit the portal to its content" resizes to.</summary>
    public static int HeightForWidth(PxRect crop, int bodyWidth)
        => crop.IsEmpty ? bodyWidth : Math.Max(1, (int)Math.Round(bodyWidth * (double)crop.Height / crop.Width));
}
