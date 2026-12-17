using System.Runtime.InteropServices;
using Hypertree;
using Xunit;

namespace Hypertree.Tests;

public class BuildIdentityTests
{
    [Fact]
    public void NativeArm64Install_NamesArchAndChannel() =>
        Assert.Equal("Windows ARM64 · win-arm64 channel",
            BuildIdentity.Describe("Windows", Architecture.Arm64, Architecture.Arm64, BuildInstall.Installed, "win-arm64"));

    [Fact]
    public void X64OnArm64_FlagsEmulation() =>
        Assert.Equal("Windows x64 (emulated on ARM64) · win channel",
            BuildIdentity.Describe("Windows", Architecture.X64, Architecture.Arm64, BuildInstall.Installed, "win"));

    [Fact]
    public void NativeX64Install() =>
        Assert.Equal("Windows x64 · win channel",
            BuildIdentity.Describe("Windows", Architecture.X64, Architecture.X64, BuildInstall.Installed, "win"));

    [Fact]
    public void Portable_SaysSoBeforeTheChannel() =>
        Assert.Equal("Windows x64 · portable · win channel",
            BuildIdentity.Describe("Windows", Architecture.X64, Architecture.X64, BuildInstall.Portable, "win"));

    [Fact]
    public void DevBuild_HasNoChannel() =>
        Assert.Equal("Windows ARM64 · not installed (dev build)",
            BuildIdentity.Describe("Windows", Architecture.Arm64, Architecture.Arm64, BuildInstall.NotInstalled, "win"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void UnknownChannel_IsLeftOut(string? channel) =>
        Assert.Equal("Windows x64",
            BuildIdentity.Describe("Windows", Architecture.X64, Architecture.X64, BuildInstall.Installed, channel));

    [Theory]
    [InlineData(Architecture.X64, Architecture.Arm64, true)]
    [InlineData(Architecture.Arm64, Architecture.Arm64, false)]
    [InlineData(Architecture.X64, Architecture.X64, false)]
    [InlineData(Architecture.X86, Architecture.Arm64, false)]
    public void OnlyX64OnArm64_HasANativeBuildToMoveTo(Architecture process, Architecture machine, bool expected) =>
        Assert.Equal(expected, BuildIdentity.IsEmulatedX64OnArm64(process, machine));

    [Fact]
    public void ThisProcess_ProducesALine() =>
        Assert.StartsWith("Windows ", BuildIdentity.Describe(BuildInstall.NotInstalled, null));
}
