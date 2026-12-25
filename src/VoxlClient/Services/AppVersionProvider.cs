using System.Reflection;

namespace VoxlClient.Services;

public static class AppVersionProvider
{
    public static string GetCurrentVersion()
    {
        var assembly = typeof(AppVersionProvider).Assembly;
        var info = assembly.GetCustomAttributes<AssemblyInformationalVersionAttribute>()
            .FirstOrDefault()
            ?.InformationalVersion;

        if (!string.IsNullOrWhiteSpace(info))
        {
            var versionPart = info.Split('+', 2)[0];
            if (Version.TryParse(versionPart.TrimStart('v'), out var parsed))
                return parsed.ToString();
        }

        var nameVersion = assembly.GetName().Version;
        if (nameVersion is not null)
        {
            var build = Math.Max(0, nameVersion.Build);
            return new Version(nameVersion.Major, nameVersion.Minor, build).ToString();
        }

        return "0.1.0";
    }
}
