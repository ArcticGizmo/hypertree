using System;
using System.IO;
using System.Linq;
using Hypertree.Desktops;
using Hypertree.Platform;
using Hypertree.Portals;
using Hypertree.Settings;
using Xunit;

namespace Hypertree.Tests;

/// <summary>
/// The pure parts of portals: letterboxing the live view, turning a drag over it into a crop of the source,
/// keeping a saved crop valid when the source shrinks, the portals.json round-trip, and the hotkey.
/// </summary>
public class PortalTests
{
    // ── Fit (letterbox) ───────────────────────────────────────────────────────

    [Fact]
    public void Fit_letterboxes_a_wide_source_into_a_tall_box()
    {
        PxRect r = PortalGeometry.Fit(1600, 900, new PxRect(10, 20, 400, 400));
        Assert.Equal(new PxRect(10, 20 + 87, 400, 225), r); // 225 high, centred: (400-225)/2 rounds down to 87
    }

    [Fact]
    public void Fit_pillarboxes_a_tall_source_into_a_wide_box()
    {
        PxRect r = PortalGeometry.Fit(500, 1000, new PxRect(0, 0, 600, 300));
        Assert.Equal(new PxRect(225, 0, 150, 300), r);
    }

    [Fact]
    public void Fit_of_nothing_is_empty()
    {
        Assert.True(PortalGeometry.Fit(0, 100, new PxRect(0, 0, 100, 100)).IsEmpty);
        Assert.True(PortalGeometry.Fit(100, 100, new PxRect(0, 0, 0, 100)).IsEmpty);
    }

    // ── Crop from a selection ─────────────────────────────────────────────────

    [Fact]
    public void Selection_over_a_half_scale_view_maps_to_double_size_source_pixels()
    {
        // The whole 800×600 source is shown at 400×300.
        var displayed = new PxRect(0, 0, 400, 300);
        var whole = new PxRect(0, 0, 800, 600);
        PxRect? crop = PortalGeometry.CropFromSelection(new PxRect(100, 50, 200, 100), displayed, whole);
        Assert.Equal(new PxRect(200, 100, 400, 200), crop);
    }

    [Fact]
    public void Cropping_a_crop_narrows_within_it()
    {
        // Already showing source (200,100)-(600,300) at 400×200, i.e. 1:1.
        var displayed = new PxRect(0, 0, 400, 200);
        var current = new PxRect(200, 100, 400, 200);
        PxRect? crop = PortalGeometry.CropFromSelection(new PxRect(0, 0, 100, 100), displayed, current);
        Assert.Equal(new PxRect(200, 100, 100, 100), crop);
    }

    [Fact]
    public void Selection_spilling_outside_the_view_is_clipped_to_it()
    {
        var displayed = new PxRect(0, 0, 100, 100);
        var whole = new PxRect(0, 0, 100, 100);
        PxRect? crop = PortalGeometry.CropFromSelection(new PxRect(-50, -50, 100, 100), displayed, whole);
        Assert.Equal(new PxRect(0, 0, 50, 50), crop);
    }

    [Fact]
    public void A_tiny_selection_is_not_a_crop()
    {
        var view = new PxRect(0, 0, 400, 300);
        Assert.Null(PortalGeometry.CropFromSelection(new PxRect(10, 10, 5, 50), view, view));
        Assert.Null(PortalGeometry.CropFromSelection(new PxRect(500, 500, 50, 50), view, view)); // wholly outside
    }

    // ── Effective crop ────────────────────────────────────────────────────────

    [Fact]
    public void No_crop_shows_the_whole_source()
        => Assert.Equal(new PxRect(0, 0, 640, 480), PortalGeometry.EffectiveCrop(null, 640, 480));

    [Fact]
    public void A_crop_is_clipped_to_a_source_that_shrank()
        => Assert.Equal(new PxRect(100, 100, 200, 100),
                        PortalGeometry.EffectiveCrop(new PxRect(100, 100, 500, 500), 300, 200));

    [Fact]
    public void A_crop_left_outside_a_shrunken_source_falls_back_to_the_whole_window()
        => Assert.Equal(new PxRect(0, 0, 300, 200),
                        PortalGeometry.EffectiveCrop(new PxRect(400, 400, 100, 100), 300, 200));

    [Fact]
    public void Fitting_to_content_keeps_the_crop_aspect()
        => Assert.Equal(270, PortalGeometry.HeightForWidth(new PxRect(0, 0, 1920, 1080), 480));

    // ── Snapping ──────────────────────────────────────────────────────────────

    // A 1080p screen with a 40px taskbar along the bottom.
    private static readonly PxRect Screen = new(0, 0, 1920, 1080);
    private static readonly PxRect WorkArea = new(0, 0, 1920, 1040);
    private static (int, int) Snap(int x, int y, int w = 400, int h = 300)
        => PortalGeometry.Snap(new PxRect(x, y, w, h), WorkArea, Screen, threshold: 20);

    [Fact]
    public void Overshooting_the_right_edge_lands_flush_against_it()
        // The window sticks out past the cursor on the right, so a drag "into" that edge overshoots by far
        // more than the snap reach. It must still end up flush, not partly off screen.
        => Assert.Equal((1520, 500), Snap(1700, 500));

    [Fact]
    public void Approaching_the_right_edge_snaps_to_it()
        => Assert.Equal((1520, 500), Snap(1505, 500));

    [Fact]
    public void Near_the_top_of_the_taskbar_snaps_onto_it()
        => Assert.Equal((700, 740), Snap(700, 752));

    [Fact]
    public void Overshooting_the_bottom_lands_on_the_bottom_of_the_taskbar()
        => Assert.Equal((700, 780), Snap(700, 1000));

    [Fact]
    public void A_drag_into_the_bottom_right_corner_lands_in_it()
        => Assert.Equal((1520, 740), Snap(1530, 745));

    [Fact]
    public void A_drag_near_one_edge_snaps_only_that_axis()
        => Assert.Equal((0, 500), Snap(12, 500));

    [Fact]
    public void A_drag_away_from_the_edges_is_left_alone()
        => Assert.Equal((700, 400), Snap(700, 400));

    [Fact]
    public void Snapping_works_on_a_screen_left_of_the_primary()
        => Assert.Equal((-1920, 0), PortalGeometry.Snap(new PxRect(-1910, 15, 400, 300),
                                                          new PxRect(-1920, 0, 1920, 1040),
                                                          new PxRect(-1920, 0, 1920, 1080), threshold: 20));

    [Fact]
    public void A_window_bigger_than_the_screen_aligns_to_its_top_left()
        => Assert.Equal((0, 0), Snap(300, 200, w: 2500, h: 1200));

    [Theory]
    [InlineData(PortalCorner.TopLeft, 0, 0)]
    [InlineData(PortalCorner.TopRight, 1520, 0)]
    [InlineData(PortalCorner.BottomLeft, 0, 740)]
    [InlineData(PortalCorner.BottomRight, 1520, 740)]
    public void Corners_put_the_window_flush_in_them(PortalCorner corner, int x, int y)
        => Assert.Equal((x, y), PortalGeometry.InCorner(corner, 400, 300, WorkArea));

    // ── Persistence ───────────────────────────────────────────────────────────

    private static FilePortalStore StoreInTempDir()
        => new(Path.Combine(Path.GetTempPath(), "hypertree-tests", Guid.NewGuid().ToString("N")));

    [Fact]
    public void Portals_round_trip_through_the_store()
    {
        var store = StoreInTempDir();
        var a = new PortalState(0x1234, "notepad", -1900, 40, 480.5, 300, new PxRect(0, 31, 640, 449), Topmost: false);
        var b = new PortalState(0x5678, "msedge", 100, 200, 320, 240, null);
        store.Save(new[] { a, b });

        var loaded = store.Load();
        Assert.Equal(new[] { a, b }, loaded.ToArray());
    }

    [Fact]
    public void Missing_or_corrupt_portals_file_loads_as_none()
    {
        var store = StoreInTempDir();
        Assert.Empty(store.Load());
        File.WriteAllText(store.Path, "{ not json");
        Assert.Empty(store.Load());
    }

    // ── Hotkey + desktop lookup ───────────────────────────────────────────────

    [Fact]
    public void Portal_hotkey_defaults_to_ctrl_alt_k_and_is_listed()
    {
        Assert.Contains(HotkeyCommand.Portal, Hotkeys.Order);
        Assert.Equal(new HotkeyChord(HotkeyModifiers.Control | HotkeyModifiers.Alt, HotkeyKey.K),
                     new AppSettings().ResolveHotkeys()[HotkeyCommand.Portal]);
    }

    [Fact]
    public void No_two_default_hotkeys_share_a_chord()
    {
        var chords = Hotkeys.Defaults.Values.ToList();
        Assert.Equal(chords.Count, chords.Distinct().Count());
    }
}
