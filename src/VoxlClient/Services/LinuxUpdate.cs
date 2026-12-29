using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace VoxlClient.Services;

internal enum LinuxFormat { Unknown, AppImage, Deb, Rpm }

internal static class LinuxUpdate
{
    private static readonly Lazy<LinuxFormat> Detected = new(Detect);
    internal static LinuxFormat Format => Detected.Value;
    internal static bool IsPackage => Format is LinuxFormat.Deb or LinuxFormat.Rpm;
    internal static bool Supported => Format == LinuxFormat.AppImage ||
        (IsPackage && Installer(Format, "", File.Exists) != null);

    private static LinuxFormat Detect()
    {
        if (!OperatingSystem.IsLinux()) return LinuxFormat.Unknown;
        if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("APPIMAGE")))
            return LinuxFormat.AppImage;

        // Both packages install the same binary. Query ownership, not the distro.
        const string exe = "/opt/VoxlClient/VoxlClient";
        if (Environment.ProcessPath != exe) return LinuxFormat.Unknown;
        if (Query("/usr/bin/dpkg-query", "-S", exe) == "voxlclient: " + exe)
            return LinuxFormat.Deb;
        return Query("/usr/bin/rpm", "-qf", "--queryformat", "%{NAME}", exe) == "VoxlClient"
            ? LinuxFormat.Rpm : LinuxFormat.Unknown;
    }

    private static string? Query(string tool, params string[] args)
    {
        if (!File.Exists(tool)) return null;
        try
        {
            var info = new ProcessStartInfo(tool) { RedirectStandardOutput = true };
            foreach (var arg in args) info.ArgumentList.Add(arg);
            using var process = Process.Start(info)!;
            if (!process.WaitForExit(2000))
            {
                process.Kill();
                return null;
            }
            return process.ExitCode == 0 ? process.StandardOutput.ReadToEnd().Trim() : null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            return null;
        }
    }

    internal static string? AssetName(LinuxFormat format, Architecture arch, string version)
    {
        if (arch is not (Architecture.X64 or Architecture.Arm64) || !Version.TryParse(version, out _))
            return null;
        var cpu = arch == Architecture.Arm64 ? "aarch64" : "x86_64";
        return format switch
        {
            LinuxFormat.Deb => $"VoxlClient_{version}-1_{(arch == Architecture.Arm64 ? "arm64" : "amd64")}.deb",
            LinuxFormat.Rpm => $"VoxlClient-{version}-1.{cpu}.rpm",
            LinuxFormat.AppImage => $"VoxlClient-{version}.linux.{cpu}.AppImage",
            _ => null
        };
    }

    internal static ProcessStartInfo? Installer(LinuxFormat format, string path, Func<string, bool> exists)
    {
        if (format is not (LinuxFormat.Deb or LinuxFormat.Rpm)) return null;
        var deb = format == LinuxFormat.Deb;
        var tool = deb ? "/usr/bin/dpkg" : "/usr/bin/rpm";
        if (exists("/usr/bin/pkexec") && exists(tool))
            return new ProcessStartInfo("/usr/bin/pkexec") {
                ArgumentList = { tool, deb ? "--install" : "--upgrade", path }
            };
        // Release packages are local files outside the distro's signed repositories.
        if (exists("/usr/bin/pkcon"))
            return new ProcessStartInfo("/usr/bin/pkcon") {
                ArgumentList = { "--noninteractive", "--allow-untrusted", "install-local", path }
            };
        return null;
    }

    internal static async Task<bool> MatchesDigestAsync(string path, string? digest)
    {
        if (digest?.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) != true) return false;
        await using var stream = File.OpenRead(path);
        var hash = await SHA256.HashDataAsync(stream);
        return Convert.ToHexString(hash).Equals(digest[7..], StringComparison.OrdinalIgnoreCase);
    }

    internal static async Task<bool> InstallAsync(string path, string? digest)
    {
        var installer = Installer(Format, path, File.Exists);
        var exe = Environment.ProcessPath;
        if (installer is null || exe is null || !await MatchesDigestAsync(path, digest)) return false;
        using var process = Process.Start(installer);
        if (process is null) return false;
        await process.WaitForExitAsync();
        if (process.ExitCode != 0) return false;

        // Only the package manager is privileged. Relaunch as the desktop user after
        // the previous process releases its single-instance lock.
        const string script = """
            while kill -0 "$1" 2>/dev/null; do sleep 0.2; done
            exec "$2"
            """;
        using var restart = Process.Start(new ProcessStartInfo("/bin/sh") {
            ArgumentList = { "-c", script, "voxl-restart", Environment.ProcessId.ToString(), exe }
        });
        return restart != null;
    }
}
