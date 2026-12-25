using System.Text;

namespace VoxlClient.Core.Protocol;

public readonly record struct ResolvedVoxlEndpoint(
    Uri WebSocketUri,
    string? AuthorizationHeaderValue);

/// <summary>
/// Normalizes user-provided Voxl addresses (http/https/ws/wss or bare host:port without protocol)
/// into one or more WebSocket URI candidates and builds the appropriate Authorization header.
/// </summary>
public static class VoxlEndpointResolver
{
    public static bool TryResolve(
        string? rawAddress,
        string? username,
        string? password,
        out ResolvedVoxlEndpoint resolved,
        out string? error)
    {
        if (TryResolveCandidates(rawAddress, username, password, out var candidates, out error) && candidates.Count > 0)
        {
            resolved = candidates[0];
            return true;
        }

        resolved = default;
        return false;
    }

    /// <summary>
    /// Resolves address into ordered connection candidates.
    /// When no protocol prefix (http/https/ws/wss) is specified, returns [wss://..., ws://...]
    /// so the client automatically probes TLS first and falls back to plaintext seamlessly.
    /// </summary>
    public static bool TryResolveCandidates(
        string? rawAddress,
        string? username,
        string? password,
        out IReadOnlyList<ResolvedVoxlEndpoint> candidates,
        out string? error)
    {
        candidates = [];
        error = null;

        if (string.IsNullOrWhiteSpace(rawAddress))
        {
            error = "请输入 Voxl 主机地址";
            return false;
        }

        var trimmed = rawAddress.Trim();
        var hasExplicitScheme = trimmed.Contains("://", StringComparison.Ordinal);

        if (!hasExplicitScheme)
        {
            // Auto-probe: try WSS (TLS) first, then WS (plaintext)
            if (!TryBuildSingle($"wss://{trimmed}", username, password, out var wss, out error))
                return false;

            if (!TryBuildSingle($"ws://{trimmed}", username, password, out var ws, out _))
            {
                candidates = [wss];
                return true;
            }

            candidates = [wss, ws];
            return true;
        }

        if (!TryBuildSingle(trimmed, username, password, out var single, out error))
            return false;

        candidates = [single];
        return true;
    }

    private static bool TryBuildSingle(
        string addressWithScheme,
        string? username,
        string? password,
        out ResolvedVoxlEndpoint resolved,
        out string? error)
    {
        resolved = default;
        error = null;

        if (!Uri.TryCreate(addressWithScheme, UriKind.Absolute, out var uri))
        {
            error = "主机地址格式无效";
            return false;
        }

        var scheme = uri.Scheme.ToLowerInvariant() switch
        {
            "http" => "ws",
            "https" => "wss",
            "ws" => "ws",
            "wss" => "wss",
            _ => null
        };

        if (scheme is null)
        {
            error = "仅支持 http://、https://、ws://、wss:// 或直接填写 主机:端口";
            return false;
        }

        var path = uri.AbsolutePath;
        if (string.IsNullOrEmpty(path) || path == "/")
        {
            path = "/ws";
        }
        else if (!path.EndsWith("/ws", StringComparison.OrdinalIgnoreCase))
        {
            path = path.TrimEnd('/') + "/ws";
        }

        var builder = new UriBuilder(uri)
        {
            Scheme = scheme,
            Path = path,
            Fragment = ""
        };

        // Extract ?token=... from URL if password wasn't explicitly supplied
        var effectivePassword = string.IsNullOrWhiteSpace(password) ? null : password;
        if (effectivePassword is null && !string.IsNullOrEmpty(uri.Query))
        {
            var token = ExtractQueryParam(uri.Query, "token");
            if (!string.IsNullOrEmpty(token))
            {
                effectivePassword = token;
            }
        }

        string? authHeader = null;
        if (!string.IsNullOrEmpty(effectivePassword))
        {
            if (!string.IsNullOrWhiteSpace(username))
            {
                var basic = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{effectivePassword}"));
                authHeader = $"Basic {basic}";
            }
            else
            {
                authHeader = $"Bearer {effectivePassword}";
            }
        }

        resolved = new ResolvedVoxlEndpoint(builder.Uri, authHeader);
        return true;
    }

    private static string? ExtractQueryParam(string query, string key)
    {
        var span = query.AsSpan();
        if (span.Length > 0 && span[0] == '?')
            span = span[1..];

        while (!span.IsEmpty)
        {
            var amp = span.IndexOf('&');
            var part = amp >= 0 ? span[..amp] : span;
            span = amp >= 0 ? span[(amp + 1)..] : ReadOnlySpan<char>.Empty;

            var eq = part.IndexOf('=');
            if (eq <= 0)
                continue;

            if (part[..eq].Equals(key.AsSpan(), StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(part[(eq + 1)..].ToString());
            }
        }

        return null;
    }
}
