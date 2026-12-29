using System.Runtime.InteropServices;

namespace VoxlClient.Services;

public static class UpdateAssetSelector
{
    public static ReleaseAsset? SelectPreferredAsset(ReleaseInfo release)
    {
        var version = release.TagName.TrimStart('v');
        var arch = RuntimeInformation.ProcessArchitecture;

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            var runtime = arch == Architecture.Arm64 ? "win-arm64"
                : OperatingSystem.IsWindowsVersionAtLeast(10) ? "win-x64"
                : "win7-x64";
            var exact = $"VoxlClient_{version}.{runtime}.zip";
            return release.Assets.FirstOrDefault(a => a.Name.Equals(exact, StringComparison.OrdinalIgnoreCase))
                   ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith($".{runtime}.zip", StringComparison.OrdinalIgnoreCase));
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            var runtime = arch == Architecture.Arm64 ? "osx-arm64" : "osx-x64";
            var zipExact = $"VoxlClient_{version}.{runtime}.zip";
            var dmgExact = $"VoxlClient_{version}.{runtime}.dmg";

            // Prefer zip for in-process extraction with progress; fallback to dmg via hdiutil.
            return release.Assets.FirstOrDefault(a => a.Name.Equals(zipExact, StringComparison.OrdinalIgnoreCase))
                   ?? release.Assets.FirstOrDefault(a => a.Name.Equals(dmgExact, StringComparison.OrdinalIgnoreCase))
                   ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith($".{runtime}.zip", StringComparison.OrdinalIgnoreCase))
                   ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith($".{runtime}.dmg", StringComparison.OrdinalIgnoreCase));
        }

        var name = LinuxUpdate.AssetName(LinuxUpdate.Format, arch, version);
        return name == null ? null : release.Assets.FirstOrDefault(a => a.Name == name);
    }
}
