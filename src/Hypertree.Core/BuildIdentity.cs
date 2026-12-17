using System.Runtime.InteropServices;

namespace Hypertree;

/// <summary>How this copy of Hypertree is installed, as far as <see cref="BuildIdentity"/> cares.</summary>
public enum BuildInstall
{
    /// <summary>A normal installed copy (Velopack Setup), which updates itself.</summary>
    Installed,
    /// <summary>The portable zip, extracted by hand.</summary>
    Portable,
    /// <summary>Not installed at all: a <c>dotnet run</c> or a bare build output.</summary>
    NotInstalled,
}

/// <summary>
/// The one-line "what am I running" shown under the version on Settings → About, e.g.
/// <c>Windows ARM64 · win-arm64 channel</c>, or <c>Windows x64 (emulated on ARM64) · win channel</c>. It covers
/// the build's architecture (flagging emulation, which is invisible otherwise), how it's installed, and the
/// Velopack update channel it follows. Bug reports need these, and an ARM64 user needs them to tell which
/// build they're on. Ported from ../perch's <c>Perch.Data.BuildIdentity</c>.
/// </summary>
/// <remarks>
/// <see cref="RuntimeInformation.OSArchitecture"/> is the machine's real architecture even from an emulated
/// process: an x64 .NET process on an ARM64 PC reports <c>process=X64 os=Arm64</c> (measured for perch). That's
/// unlike Windows PowerShell's .NET Framework, which says X64, which is why <c>install.ps1</c> reads the
/// registry instead.
/// </remarks>
public static class BuildIdentity
{
    /// <summary>The Velopack channel the native Windows ARM64 build is packed on (x64 uses the default <c>win</c>).</summary>
    public const string WindowsArm64Channel = "win-arm64";

    /// <summary>The line for this process.</summary>
    public static string Describe(BuildInstall install, string? channel) =>
        Describe("Windows", RuntimeInformation.ProcessArchitecture, RuntimeInformation.OSArchitecture, install, channel);

    /// <summary>The pure form: <paramref name="os"/> is a display name ("Windows").</summary>
    public static string Describe(string os, Architecture process, Architecture machine, BuildInstall install, string? channel)
    {
        var parts = new List<string>(3) { Platform(os, process, machine) };
        switch (install)
        {
            case BuildInstall.NotInstalled:
                // A dev run has no package, so no channel to name.
                parts.Add("not installed (dev build)");
                return string.Join(" · ", parts);
            case BuildInstall.Portable:
                parts.Add("portable");
                break;
        }
        if (!string.IsNullOrWhiteSpace(channel)) parts.Add($"{channel.Trim()} channel");
        return string.Join(" · ", parts);
    }

    /// <summary>"Windows ARM64", or "Windows x64 (emulated on ARM64)" when the process isn't native.</summary>
    public static string Platform(string os, Architecture process, Architecture machine) =>
        process == machine
            ? $"{os} {ArchName(process)}"
            : $"{os} {ArchName(process)} (emulated on {ArchName(machine)})";

    /// <summary>True when this process runs emulated on a machine that has a native build to move to: an x64
    /// Hypertree on ARM64 Windows.</summary>
    public static bool IsEmulatedX64OnArm64(Architecture process, Architecture machine) =>
        process == Architecture.X64 && machine == Architecture.Arm64;

    /// <summary>Display names for the architectures .NET reports: "x64", "ARM64", "x86", "ARM"; anything newer
    /// falls back to its enum name.</summary>
    public static string ArchName(Architecture arch) => arch switch
    {
        Architecture.X64 => "x64",
        Architecture.Arm64 => "ARM64",
        Architecture.X86 => "x86",
        Architecture.Arm => "ARM",
        _ => arch.ToString(),
    };
}
