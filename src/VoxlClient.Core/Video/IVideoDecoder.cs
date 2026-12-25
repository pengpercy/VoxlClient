namespace VoxlClient.Core.Video;

public readonly ref struct DecodedStripe
{
    public int Width { get; init; }
    public int Height { get; init; }
    public int Stride { get; init; }
    public ReadOnlySpan<byte> BgraPixels { get; init; }
}

public interface IVideoDecoder : IDisposable
{
    string Name { get; }
    bool TryDecode(ReadOnlySpan<byte> annexBPayload, bool isKeyFrame, Action<DecodedStripe> onDecoded);
    void Reset();
}
