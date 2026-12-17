using System;
using System.Runtime.InteropServices;
using Velopack;
using Velopack.Locators;

namespace Hypertree.App.Updates;

/// <summary>
/// How this copy of Hypertree got onto the machine and which Velopack channel it updates from, for the
/// Settings → About identity line (see <see cref="BuildIdentity"/>). Probed once and cached; any probe that
/// throws collapses to "not installed", which only changes the wording, never fails the window.
/// </summary>
internal static class InstallInfo
{
    private static readonly Lazy<BuildInstall> DetectedInstall = new(DetectInstall);
    private static readonly Lazy<string?> DetectedChannel = new(DetectChannel);

    /// <summary>Installed (self-updating), portable, or a dev run.</summary>
    public static BuildInstall Install => DetectedInstall.Value;

    /// <summary>
    /// The Velopack channel this copy was packed on, and so the feed it updates from: <c>win</c> (x64) or
    /// <c>win-arm64</c>. Read from the install's own package manifest (<c>sq.version</c>) through Velopack's
    /// locator. Null for a dev run, or if the locator can't say.
    /// </summary>
    public static string? Channel => DetectedChannel.Value;

    /// <summary>"Windows ARM64", or "Windows x64 (emulated on ARM64)".</summary>
    public static string Platform =>
        BuildIdentity.Platform("Windows", RuntimeInformation.ProcessArchitecture, RuntimeInformation.OSArchitecture);

    /// <summary>The whole line, e.g. <c>Windows ARM64 · win-arm64 channel</c>.</summary>
    public static string Identity => BuildIdentity.Describe(Install, Channel);

    /// <summary>True when an x64 copy is running under emulation on ARM64 Windows.</summary>
    public static bool IsEmulated =>
        BuildIdentity.IsEmulatedX64OnArm64(RuntimeInformation.ProcessArchitecture, RuntimeInformation.OSArchitecture);

    private static BuildInstall DetectInstall()
    {
        try
        {
            var manager = new UpdateManager(UpdateChecker.DefaultRepoUrl);
            if (!manager.IsInstalled) return BuildInstall.NotInstalled;
            return manager.IsPortable ? BuildInstall.Portable : BuildInstall.Installed;
        }
        catch
        {
            return BuildInstall.NotInstalled;
        }
    }

    private static string? DetectChannel()
    {
        if (Install == BuildInstall.NotInstalled) return null;
        try { return VelopackLocator.IsCurrentSet ? VelopackLocator.Current.Channel : null; }
        catch { return null; }
    }
}
