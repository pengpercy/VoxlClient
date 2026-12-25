using System.Diagnostics;
using VoxlClient.Core.Protocol;

namespace VoxlClient.Core.Video;

/// <summary>
/// Manages one native H.264 decoder per Voxl horizontal stripe, composites decoded BGRA32
/// stripes into a shared framebuffer, and notifies the UI when each complete frame is ready.
/// </summary>
public sealed class StripeDecoderManager : IDisposable
{
    private readonly object _frameLock = new();
    private readonly List<StripeSlot> _slots = [];
    private readonly Dictionary<uint, PendingFrame> _pending = [];

    private StripeLayout[] _layout = [];
    private byte[] _framebuffer = [];
    private int _width;
    private int _height;
    private bool _disposed;

    public string DecoderName { get; private set; } = NativeH264DecoderFactory.DescribeBackend();
    public int Width => _width;
    public int Height => _height;
    public int StripeCount => _layout.Length;

    public event Action<uint, double>? FrameCompleted;
    public event Action? KeyframeNeeded;

    public void Configure(int width, int height, StripeLayout[] layout)
    {
        lock (_frameLock)
        {
            ResetDecodersLocked();
            _width = width;
            _height = height;
            _layout = layout.Length > 0 ? layout : [new StripeLayout(0, height)];
            var needed = Math.Max(0, width * height * 4);
            if (_framebuffer.Length != needed)
                _framebuffer = new byte[needed];
            else
                Array.Clear(_framebuffer);
        }
    }

    public bool DecodeStripe(VideoHeader header, ReadOnlySpan<byte> annexBPayload, out bool dropped)
    {
        dropped = false;
        if (_disposed || _width <= 0 || _height <= 0)
            return false;

        var stripeIndex = header.StripeIndex;
        var slot = GetOrCreateSlot(stripeIndex);

        if (!_pending.TryGetValue(header.FrameId, out var pending))
        {
            pending = new PendingFrame
            {
                Need = Math.Max(1, (int)header.PartsCount),
                StartTicks = Stopwatch.GetTimestamp()
            };
            _pending[header.FrameId] = pending;

            // Prune stale incomplete frames if any accumulated
            if (_pending.Count > 16)
            {
                var oldest = _pending.Keys.Min();
                _pending.Remove(oldest);
            }
        }

        if (slot.WaitingForKey && !header.IsKeyFrame)
        {
            dropped = true;
            pending.Need--;
            KeyframeNeeded?.Invoke();
            TryCompleteFrame(header.FrameId, pending);
            return false;
        }

        if (header.IsKeyFrame)
            slot.WaitingForKey = false;

        var stripeY = stripeIndex < _layout.Length ? _layout[stripeIndex].Y : 0;
        var decoded = false;

        try
        {
            decoded = slot.Decoder.TryDecode(annexBPayload, header.IsKeyFrame, stripe =>
            {
                BlitStripe(stripe, stripeY);
            });
        }
        catch
        {
            slot.WaitingForKey = true;
            slot.Decoder.Reset();
            KeyframeNeeded?.Invoke();
            dropped = true;
        }

        pending.Got++;
        TryCompleteFrame(header.FrameId, pending);
        return decoded;
    }

    private void BlitStripe(DecodedStripe stripe, int destY)
    {
        lock (_frameLock)
        {
            if (_framebuffer.Length == 0 || _width <= 0 || _height <= 0)
                return;

            var copyWidth = Math.Min(stripe.Width, _width);
            var copyRows = Math.Min(stripe.Height, _height - destY);
            if (copyWidth <= 0 || copyRows <= 0 || destY < 0)
                return;

            var dstStride = _width * 4;
            var rowBytes = copyWidth * 4;

            for (var row = 0; row < copyRows; row++)
            {
                var srcRow = stripe.BgraPixels.Slice(row * stripe.Stride, rowBytes);
                var dstOffset = (destY + row) * dstStride;
                srcRow.CopyTo(_framebuffer.AsSpan(dstOffset, rowBytes));
            }
        }
    }

    private void TryCompleteFrame(uint frameId, PendingFrame pending)
    {
        if (pending.Got < pending.Need)
            return;

        _pending.Remove(frameId);
        var elapsedMs = Stopwatch.GetElapsedTime(pending.StartTicks).TotalMilliseconds;
        FrameCompleted?.Invoke(frameId, elapsedMs);
    }

    /// <summary>
    /// Copies the current BGRA32 framebuffer into the caller's destination buffer (e.g., Avalonia WriteableBitmap).
    /// </summary>
    public bool CopyFramebufferTo(IntPtr destAddress, int destStride, int destWidth, int destHeight)
    {
        lock (_frameLock)
        {
            if (_framebuffer.Length == 0 || _width <= 0 || _height <= 0)
                return false;

            var copyW = Math.Min(_width, destWidth);
            var copyH = Math.Min(_height, destHeight);
            var srcStride = _width * 4;
            var rowBytes = copyW * 4;

            unsafe
            {
                var dstBase = (byte*)destAddress;
                fixed (byte* srcBase = _framebuffer)
                {
                    if (srcStride == destStride && copyW == _width)
                    {
                        Buffer.MemoryCopy(srcBase, dstBase, (long)destStride * copyH, (long)srcStride * copyH);
                    }
                    else
                    {
                        for (var y = 0; y < copyH; y++)
                        {
                            Buffer.MemoryCopy(
                                srcBase + y * srcStride,
                                dstBase + y * destStride,
                                destStride,
                                rowBytes);
                        }
                    }
                }
            }

            return true;
        }
    }

    public void Reset()
    {
        lock (_frameLock)
        {
            ResetDecodersLocked();
        }
    }

    private StripeSlot GetOrCreateSlot(int index)
    {
        while (_slots.Count <= index)
        {
            var decoder = NativeH264DecoderFactory.Create();
            DecoderName = decoder.Name;
            _slots.Add(new StripeSlot(decoder));
        }

        return _slots[index];
    }

    private void ResetDecodersLocked()
    {
        foreach (var slot in _slots)
            slot.Decoder.Dispose();
        _slots.Clear();
        _pending.Clear();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Reset();
    }

    private sealed class StripeSlot(IVideoDecoder decoder)
    {
        public IVideoDecoder Decoder { get; } = decoder;
        public bool WaitingForKey { get; set; } = true;
    }

    private sealed class PendingFrame
    {
        public int Need;
        public int Got;
        public long StartTicks;
    }
}
