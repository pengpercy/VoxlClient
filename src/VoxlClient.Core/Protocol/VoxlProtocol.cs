using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace VoxlClient.Core.Protocol;

/// <summary>
/// Binary message type prefix bytes defined by tembo/voxl (web/src/protocol.ts).
/// </summary>
public static class VoxlBinType
{
    /// <summary>Server: H.264 stripe update (16-byte header + Annex-B payload).</summary>
    public const byte Video = 0x01;
    /// <summary>Server: Opus desktop audio packet.</summary>
    public const byte Audio = 0x02;
    /// <summary>Server: cursor image (14-byte header + RGBA pixels).</summary>
    public const byte Cursor = 0x03;
    /// <summary>Server: clipboard image (PNG).</summary>
    public const byte ClipImage = 0x04;
    /// <summary>Client: clipboard image (PNG).</summary>
    public const byte ClipImageUp = 0x11;
    /// <summary>Client: microphone Opus packet.</summary>
    public const byte MicOpus = 0x12;
    /// <summary>Client: microphone PCM (s16le mono 48 kHz).</summary>
    public const byte MicPcm = 0x13;
}

public readonly record struct VideoHeader(
    bool IsKeyFrame,
    uint FrameId,
    uint PipeTenthsMs,
    byte StripeIndex,
    byte PartsCount)
{
    public const int Size = 16;

    public double PipeMs => PipeTenthsMs / 10.0;

    public static bool TryParse(ReadOnlySpan<byte> data, out VideoHeader header)
    {
        if (data.Length < Size || data[0] != VoxlBinType.Video)
        {
            header = default;
            return false;
        }

        header = new VideoHeader(
            IsKeyFrame: (data[1] & 1) == 1,
            FrameId: BinaryPrimitives.ReadUInt32BigEndian(data.Slice(2, 4)),
            PipeTenthsMs: BinaryPrimitives.ReadUInt32BigEndian(data.Slice(6, 4)),
            StripeIndex: data[10],
            PartsCount: data[12]);
        return true;
    }
}

public readonly record struct CursorPacket(
    ushort Width,
    ushort Height,
    ushort HotX,
    ushort HotY,
    uint Serial,
    byte[] RgbaPixels)
{
    public const int HeaderSize = 14;

    public static bool TryParse(ReadOnlySpan<byte> data, out CursorPacket packet)
    {
        if (data.Length < HeaderSize || data[0] != VoxlBinType.Cursor)
        {
            packet = default;
            return false;
        }

        var w = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(2, 2));
        var h = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(4, 2));
        var hx = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(6, 2));
        var hy = BinaryPrimitives.ReadUInt16BigEndian(data.Slice(8, 2));
        var serial = BinaryPrimitives.ReadUInt32BigEndian(data.Slice(10, 4));
        var expectedBytes = w * h * 4;
        if (expectedBytes > 0 && data.Length < HeaderSize + expectedBytes)
        {
            packet = default;
            return false;
        }

        var pixels = expectedBytes > 0
            ? data.Slice(HeaderSize, expectedBytes).ToArray()
            : [];
        packet = new CursorPacket(w, h, hx, hy, serial, pixels);
        return true;
    }
}

public readonly record struct StripeLayout(int Y, int Height);

public sealed class FilesConfig
{
    [JsonPropertyName("drop")]
    public bool? Drop { get; set; }

    [JsonPropertyName("upload")]
    public bool Upload { get; set; }

    [JsonPropertyName("download")]
    public bool Download { get; set; }

    [JsonPropertyName("dir")]
    public string Dir { get; set; } = "";
}

public sealed class ResizeConfig
{
    [JsonPropertyName("scale")]
    public double Scale { get; set; } = 1.0;
}

public sealed class DisplayInfo
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";
}

public sealed class DisplaysConfig
{
    [JsonPropertyName("selected")]
    public int Selected { get; set; }

    [JsonPropertyName("available")]
    public List<DisplayInfo> Available { get; set; } = [];
}

public sealed class ServerMessageDto
{
    [JsonPropertyName("t")]
    public string Type { get; set; } = "";

    [JsonPropertyName("w")]
    public int Width { get; set; }

    [JsonPropertyName("h")]
    public int Height { get; set; }

    [JsonPropertyName("os")]
    public string? Os { get; set; }

    [JsonPropertyName("audio")]
    public bool Audio { get; set; }

    [JsonPropertyName("mic")]
    public bool? Mic { get; set; }

    [JsonPropertyName("stripes")]
    public List<int[]>? Stripes { get; set; }

    [JsonPropertyName("files")]
    public FilesConfig? Files { get; set; }

    [JsonPropertyName("readOnly")]
    public bool? ReadOnly { get; set; }

    [JsonPropertyName("resize")]
    public ResizeConfig? Resize { get; set; }

    [JsonPropertyName("displays")]
    public DisplaysConfig? Displays { get; set; }

    [JsonPropertyName("s")]
    public long PingSent { get; set; }

    [JsonPropertyName("d")]
    public string? ClipboardText { get; set; }

    [JsonPropertyName("on")]
    public bool? MicOn { get; set; }

    public StripeLayout[] GetStripeLayouts()
    {
        if (Stripes is { Count: > 0 })
        {
            var result = new StripeLayout[Stripes.Count];
            for (var i = 0; i < Stripes.Count; i++)
            {
                var s = Stripes[i];
                result[i] = s.Length >= 2 ? new StripeLayout(s[0], s[1]) : new StripeLayout(0, Height);
            }
            return result;
        }

        return [new StripeLayout(0, Height)];
    }
}

public readonly record struct SessionStats(
    double Fps,
    double Kbps,
    double DecodeMs,
    double PipeMs,
    int Stripes,
    long DroppedFrames,
    string DecoderName);

public static class VoxlCommands
{
    public static string Ack(uint frameId) => $"a,{frameId}";
    public static string Move(int x, int y) => $"m,{x},{y}";
    public static string Button(int x11Button, bool down) => $"b,{x11Button},{(down ? 1 : 0)}";
    public static string Scroll(double dx, double dy) =>
        string.Create(CultureInfo.InvariantCulture, $"sp,{dx:0.0},{dy:0.0}");
    public static string Key(uint keysym, bool down) => $"k,{keysym},{(down ? 1 : 0)}";
    public static string ReleaseAll => "r";
    public static string Clipboard(string text) => $"c,{text}";
    public static string Video(bool on) => $"v,{(on ? 1 : 0)}";
    public static string Audio(bool on) => $"au,{(on ? 1 : 0)}";
    public static string Mic(bool on) => $"mi,{(on ? 1 : 0)}";
    public static string Resize(int width, int height) => $"sz,{width},{height}";
    public static string Display(int id) => $"ds,{id}";
    public static string Keyframe => "kf";
    public static string Pong(long sent) => $"po,{sent}";
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(ServerMessageDto))]
[JsonSerializable(typeof(List<Storage.HostProfile>))]
[JsonSerializable(typeof(Storage.HostProfile))]
internal partial class VoxlJsonContext : JsonSerializerContext
{
}
