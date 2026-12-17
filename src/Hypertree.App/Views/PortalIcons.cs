using Avalonia.Controls;
using Avalonia.Media;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Hypertree.App.Views;

/// <summary>
/// The portal's small line icons, drawn as vector paths rather than font glyphs. Symbol characters (↗ ✂ ✕ …)
/// depend on whichever font happens to carry them and rendered as boxes for some users; a path renders the
/// same everywhere. Each is authored in a 14×14 box and drawn as a 1.4px round-capped stroke.
/// </summary>
internal static class PortalIcons
{
    public const string Jump = "M8,2 H12 V6 M12,2 L6.5,7.5 M11,8.5 V11 A1,1 0 0 1 10,12 H3 A1,1 0 0 1 2,11 V4 A1,1 0 0 1 3,3 H5.5";
    public const string Crop = "M4,1 V9 A1,1 0 0 0 5,10 H13 M1,4 H9 A1,1 0 0 1 10,5 V13";
    public const string FullScreen = "M2,5 V2 H5 M9,2 H12 V5 M12,9 V12 H9 M5,12 H2 V9";
    public const string ExitFullScreen = "M5,2 V5 H2 M12,5 H9 V2 M9,12 V9 H12 M2,9 H5 V12";
    // A counter-clockwise "undo" arrow: put the whole window back.
    public const string ResetCrop = "M3,5.5 H9 A3,3 0 0 1 9,11.5 H5.5 M5.5,3 L3,5.5 L5.5,8";
    public const string Close = "M3,3 L11,11 M11,3 L3,11";
    public const string Check = "M2.5,7.5 L5.5,10.5 L11.5,3.5";

    public static ShapePath Create(string data, IBrush stroke) => new()
    {
        Data = Geometry.Parse(data),
        Stroke = stroke,
        StrokeThickness = 1.4,
        StrokeLineCap = PenLineCap.Round,
        StrokeJoin = PenLineJoin.Round,
        Width = 14,
        Height = 14,
    };
}
