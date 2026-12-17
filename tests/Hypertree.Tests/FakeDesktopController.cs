using Hypertree.Desktops;

namespace Hypertree.Tests;

/// <summary>
/// In-memory <see cref="IDesktopController"/> for testing the navigation model with zero OS
/// involvement. Backed by a fixed list of desktops; records every SwitchTo so tests can assert
/// exactly which desktop the model drove to (and how many times).
/// </summary>
internal sealed class FakeDesktopController : IDesktopController
{
    private readonly List<DesktopInfo> _desktops;

    /// <summary>Every SwitchTo target, in order — the model's observable output.</summary>
    public List<DesktopId> Switches { get; } = new();

    public FakeDesktopController(IReadOnlyList<DesktopId> ids, int currentIndex = 0)
    {
        _desktops = ids.Select((id, i) => new DesktopInfo(id, $"d{i}", i)).ToList();
        Current = ids[currentIndex];
    }

    public int Count => _desktops.Count;
    public DesktopId Current { get; private set; }
    public IReadOnlyList<DesktopInfo> List() => _desktops;

    /// <summary>Per-desktop window counts a test can populate to exercise the map badges; empty by
    /// default, so every tile reads as zero windows.</summary>
    public Dictionary<DesktopId, int> WinCounts { get; } = new();
    public IReadOnlyDictionary<DesktopId, int> WindowCounts() => WinCounts;

    /// <summary>Per-desktop window lists a test can seed to exercise the move picker; empty by default.</summary>
    public Dictionary<DesktopId, List<WindowInfo>> Windows { get; } = new();
    public IReadOnlyList<WindowInfo> WindowsOn(DesktopId id)
        => Windows.TryGetValue(id, out var list) ? list : new List<WindowInfo>();

    /// <summary>Windows on every seeded desktop other than <see cref="Current"/>, each stamped with its
    /// desktop's name — the pull picker's source list.</summary>
    public IReadOnlyList<WindowInfo> WindowsElsewhere()
        => Windows.Where(kv => kv.Key != Current)
                  .SelectMany(kv => kv.Value.Select(w => w with { DesktopName = GetName(kv.Key) }))
                  .ToList();

    /// <summary>Windows on every seeded desktop, each stamped with its desktop's id and name — the window
    /// finder's source list.</summary>
    public IReadOnlyList<WindowInfo> AllWindows()
        => Windows.SelectMany(kv => kv.Value.Select(w => w with { DesktopName = GetName(kv.Key), Desktop = kv.Key }))
                  .ToList();

    /// <summary>Every ActivateWindow call, in order — so the window finder's focus step is assertable.</summary>
    public List<nint> Activations { get; } = new();
    public void ActivateWindow(nint hwnd) => Activations.Add(hwnd);

    /// <summary>The seeded desktop holding <paramref name="hwnd"/>, or null if no desktop lists it.</summary>
    public DesktopId? DesktopOf(nint hwnd)
        => Windows.Where(kv => kv.Value.Any(w => w.Hwnd == hwnd)).Select(kv => (DesktopId?)kv.Key).FirstOrDefault();

    /// <summary>Every MoveWindowToDesktop call, in order — so the move flow's output is assertable.</summary>
    public List<(nint hwnd, DesktopId to)> Moves { get; } = new();

    public void SwitchTo(DesktopId id)
    {
        Switches.Add(id);
        Current = id;
    }

    /// <summary>Simulate a desktop switch made outside Hypertree (another launcher jumping to one of its
    /// windows, Task View, Win+Ctrl+Arrow): <see cref="Current"/> moves without the model ever asking, so
    /// nothing lands in <see cref="Switches"/> and the model's cursor is left behind.</summary>
    public void JumpExternally(DesktopId id) => Current = id;

    /// <summary>Simulate an external desktop deletion (e.g. the user removing it from Task View), so
    /// reconciliation can be tested. Removes it from the list; if it was current, falls back.</summary>
    public void Remove(DesktopId id, DesktopId fallback)
    {
        _desktops.RemoveAll(d => d.Id == id);
        if (Current == id) Current = fallback;
    }

    /// <summary>Every Reorder call, in order — so a main-timeline drop's OS reorder is assertable.</summary>
    public List<(DesktopId id, int index)> Reorders { get; } = new();

    /// <summary>Reorder like the shell does (remove, then insert at the given ordinal), so the fake's
    /// <see cref="List"/> — and therefore the model's re-derived main timeline — reflects the move.</summary>
    public void Reorder(DesktopId id, int index)
    {
        Reorders.Add((id, index));
        int at = _desktops.FindIndex(d => d.Id == id);
        if (at < 0) return;
        DesktopInfo moved = _desktops[at];
        _desktops.RemoveAt(at);
        _desktops.Insert(Math.Clamp(index, 0, _desktops.Count), moved);
        for (int i = 0; i < _desktops.Count; i++) _desktops[i] = _desktops[i] with { Index = i };
    }

    /// <summary>Append a desktop like the shell does. The model never creates (App does), but a test that
    /// exercises "new desktop" needs the created desktop to be live in <see cref="List"/> afterwards.</summary>
    public DesktopId Create(string name)
    {
        var id = new DesktopId(Guid.NewGuid());
        _desktops.Add(new DesktopInfo(id, name, _desktops.Count));
        return id;
    }

    // Not exercised by the navigation model — the fake only needs Current + SwitchTo + Remove.
    public void Rename(DesktopId id, string name) => throw new NotSupportedException();
    public string GetName(DesktopId id) => _desktops.First(d => d.Id == id).Name;
    public void MoveWindowToDesktop(nint hwnd, DesktopId id) => Moves.Add((hwnd, id));
    public void PinWindow(nint hwnd) { }
    public void UnpinWindow(nint hwnd) { }
}
