namespace VoxlClient.Core.Storage;

public sealed class HostProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "New VPS";
    public string Address { get; set; } = "ws://127.0.0.1:6901/ws";
    public string Username { get; set; } = "";
    public string Password { get; set; } = "";
    public bool AutoResize { get; set; } = true;
    public bool AutoReconnect { get; set; } = true;
    public bool IgnoreTlsErrors { get; set; } = true;
    public bool IsFavorite { get; set; }
    public string? LastRemoteOs { get; set; }
    public DateTimeOffset? LastConnectedAt { get; set; }
}
