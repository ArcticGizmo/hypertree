using System.Text.Json;

namespace Hypertree.Portals;

/// <summary>
/// One open portal, as saved so it comes back after Hypertree restarts (an update, a crash, a manual exit).
/// A window handle only lives as long as its window, so a portal is restored only when the same handle is
/// still a window of the same process — anything else means the source is gone and the portal is dropped.
/// </summary>
/// <param name="Hwnd">The source window's handle.</param>
/// <param name="ProcessName">The source's process name, checked on restore so a recycled handle that now
/// belongs to something else isn't mistaken for the source.</param>
/// <param name="X">The portal window's left edge, in physical screen pixels.</param>
/// <param name="Y">The portal window's top edge, in physical screen pixels.</param>
/// <param name="Width">The portal window's width, in device-independent pixels.</param>
/// <param name="Height">The portal window's height, in device-independent pixels.</param>
/// <param name="Crop">The part of the source shown, in the source's pixels; null shows the whole window.</param>
/// <param name="Topmost">Whether the portal stays above other windows.</param>
public sealed record PortalState(long Hwnd, string ProcessName, int X, int Y, double Width, double Height,
                                 PxRect? Crop, bool Topmost = true);

/// <summary>Loads and saves the open portals.</summary>
public interface IPortalStore
{
    IReadOnlyList<PortalState> Load();
    void Save(IReadOnlyList<PortalState> portals);
}

/// <summary>
/// Stores open portals as JSON under <c>%APPDATA%\hypertree\portals.json</c>, apart from settings (they're
/// runtime state, not preferences). Best-effort like the other stores: a missing or corrupt file loads as
/// no portals rather than throwing.
/// </summary>
public sealed class FilePortalStore : IPortalStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public string Path { get; }

    public FilePortalStore() : this(Hypertree.Store.StateDirectory.Path) { }

    /// <summary>Testing seam: keep <c>portals.json</c> in an explicit directory.</summary>
    internal FilePortalStore(string directory)
    {
        Directory.CreateDirectory(directory);
        Path = System.IO.Path.Combine(directory, "portals.json");
    }

    public IReadOnlyList<PortalState> Load()
    {
        try
        {
            if (!File.Exists(Path)) return Array.Empty<PortalState>();
            return JsonSerializer.Deserialize<List<PortalState>>(File.ReadAllText(Path), Options)
                   ?? (IReadOnlyList<PortalState>)Array.Empty<PortalState>();
        }
        catch (Exception ex)
        {
            Diagnostics.Swallowed(ex, "FilePortalStore.Load");
            return Array.Empty<PortalState>();
        }
    }

    public void Save(IReadOnlyList<PortalState> portals)
    {
        try { Hypertree.Store.StateDirectory.WriteAtomic(Path, JsonSerializer.Serialize(portals, Options)); }
        catch (Exception ex) { Diagnostics.Swallowed(ex, "FilePortalStore.Save"); }
    }
}
