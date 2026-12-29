using VoxlClient.Core.Storage;

namespace VoxlClient.Core.Protocol;

public sealed record ResolvedTcpEndpoint(string Host, int Port, string DisplayUri);

public static class RemoteEndpointResolver
{
    public static int DefaultPort(DesktopProtocol protocol) => protocol switch
    {
        DesktopProtocol.Vnc => 5900,
        DesktopProtocol.Rdp => 3389,
        _ => 6901
    };

    public static bool TryResolveTcp(
        string? rawAddress,
        DesktopProtocol protocol,
        out ResolvedTcpEndpoint? endpoint,
        out string? error)
    {
        endpoint = null;
        error = null;

        if (string.IsNullOrWhiteSpace(rawAddress))
        {
            error = "请输入主机地址";
            return false;
        }

        var trimmed = rawAddress.Trim();
        var defaultPort = DefaultPort(protocol);
        var scheme = protocol == DesktopProtocol.Vnc ? "vnc" : "rdp";

        // Strip known scheme prefixes if provided
        if (trimmed.Contains("://", StringComparison.Ordinal))
        {
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) || string.IsNullOrWhiteSpace(uri.Host))
            {
                error = "主机地址格式无效";
                return false;
            }
            var port = uri.IsDefaultPort || uri.Port <= 0 ? defaultPort : uri.Port;
            endpoint = new ResolvedTcpEndpoint(uri.Host, port, $"{scheme}://{uri.Host}:{port}");
            return true;
        }

        // Parse host, host:port, [ipv6], or [ipv6]:port
        var candidate = $"tcp://{trimmed}";
        if (!Uri.TryCreate(candidate, UriKind.Absolute, out var parsed) || string.IsNullOrWhiteSpace(parsed.Host))
        {
            error = "主机地址格式无效";
            return false;
        }

        var finalPort = parsed.IsDefaultPort || parsed.Port <= 0 ? defaultPort : parsed.Port;
        if (finalPort is < 1 or > 65535)
        {
            error = "端口号无效（需在 1–65535 之间）";
            return false;
        }

        // For VNC, allow display number shorthand like :1 -> 5901 when port < 100
        if (protocol == DesktopProtocol.Vnc && trimmed.Contains(':') && finalPort < 100)
            finalPort += 5900;

        endpoint = new ResolvedTcpEndpoint(parsed.Host, finalPort, $"{scheme}://{parsed.Host}:{finalPort}");
        return true;
    }
}
