using System.Runtime.InteropServices;
using VoxlClient.Services;

namespace VoxlClient.Tests;

public class LinuxUpdateTests
{
    [Theory]
    [InlineData("Deb", Architecture.X64, "VoxlClient_0.2.9-1_amd64.deb")]
    [InlineData("Deb", Architecture.Arm64, "VoxlClient_0.2.9-1_arm64.deb")]
    [InlineData("Rpm", Architecture.X64, "VoxlClient-0.2.9-1.x86_64.rpm")]
    [InlineData("Rpm", Architecture.Arm64, "VoxlClient-0.2.9-1.aarch64.rpm")]
    [InlineData("AppImage", Architecture.X64, "VoxlClient-0.2.9.linux.x86_64.AppImage")]
    [InlineData("AppImage", Architecture.Arm64, "VoxlClient-0.2.9.linux.aarch64.AppImage")]
    [InlineData("Unknown", Architecture.X64, null)]
    [InlineData("Deb", Architecture.X86, null)]
    public void SelectsExactAsset(string format, Architecture cpu, string? expected) =>
        Assert.Equal(expected, LinuxUpdate.AssetName(Enum.Parse<LinuxFormat>(format), cpu, "0.2.9"));

    [Fact]
    public void UsesNativeInstallerWithSeparateArguments()
    {
        const string path = "/tmp/update dir/package";
        var deb = LinuxUpdate.Installer(LinuxFormat.Deb, path, _ => true)!;
        Assert.Equal("/usr/bin/pkexec", deb.FileName);
        Assert.Equal(["/usr/bin/dpkg", "--install", path], deb.ArgumentList);
        var rpm = LinuxUpdate.Installer(LinuxFormat.Rpm, path, _ => true)!;
        Assert.Equal(["/usr/bin/rpm", "--upgrade", path], rpm.ArgumentList);
        var fallback = LinuxUpdate.Installer(LinuxFormat.Deb, path, file => file == "/usr/bin/pkcon")!;
        Assert.Equal("/usr/bin/pkcon", fallback.FileName);
        Assert.Equal(path, fallback.ArgumentList.Last());
        Assert.Null(LinuxUpdate.Installer(LinuxFormat.Deb, path, _ => false));
        Assert.Null(LinuxUpdate.Installer(LinuxFormat.AppImage, path, _ => true));
    }

    [Fact]
    public async Task RequiresMatchingDigestAtInstallation()
    {
        var path = Path.GetTempFileName();
        try
        {
            const string empty = "sha256:e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";
            Assert.False(await LinuxUpdate.MatchesDigestAsync(path, null));
            Assert.True(await LinuxUpdate.MatchesDigestAsync(path, empty));
            await File.WriteAllTextAsync(path, "changed");
            Assert.False(await LinuxUpdate.MatchesDigestAsync(path, empty));
        }
        finally { File.Delete(path); }
    }
}
