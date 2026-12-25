using System.Runtime.InteropServices;

namespace VoxlClient.Core.Video;

/// <summary>
/// Dynamic FFmpeg (libavcodec + libavutil) H.264 decoder using NativeLibrary + unmanaged function pointers.
/// Primary decoder on Linux (zero bundled bloat, uses system libavcodec) and universal fallback elsewhere.
/// 100% NativeAOT compatible.
/// </summary>
public sealed unsafe class FFmpegH264Decoder : IVideoDecoder
{
    private const int AV_CODEC_ID_H264 = 27;
    private const int AV_PIX_FMT_YUV420P = 0;
    private const int AV_PIX_FMT_YUVJ420P = 12;
    private const int AV_PIX_FMT_NV12 = 23;

    private static readonly FFmpegApi? Api = FFmpegApi.TryLoad();

    private IntPtr _codecCtx;
    private IntPtr _packet;
    private IntPtr _frame;
    private byte[] _bgraScratch = [];
    private bool _disposed;

    public static bool IsAvailable => Api is not null;

    public string Name => Api is not null
        ? $"FFmpeg libavcodec ({Api.LibraryName})"
        : "FFmpeg libavcodec (Unavailable)";

    public FFmpegH264Decoder()
    {
        if (Api is null)
            throw new PlatformNotSupportedException("System libavcodec / libavutil was not found.");

        InitializeContext();
    }

    private void InitializeContext()
    {
        var api = Api!;
        var codec = api.AvcodecFindDecoder(AV_CODEC_ID_H264);
        if (codec == IntPtr.Zero)
            throw new InvalidOperationException("FFmpeg H.264 decoder (AV_CODEC_ID_H264) not available.");

        _codecCtx = api.AvcodecAllocContext3(codec);
        if (_codecCtx == IntPtr.Zero)
            throw new OutOfMemoryException("avcodec_alloc_context3 failed.");

        if (api.AvcodecOpen2(_codecCtx, codec, IntPtr.Zero) < 0)
        {
            DestroyContext();
            throw new InvalidOperationException("avcodec_open2 failed for H.264.");
        }

        _packet = api.AvPacketAlloc();
        _frame = api.AvFrameAlloc();
        if (_packet == IntPtr.Zero || _frame == IntPtr.Zero)
        {
            DestroyContext();
            throw new OutOfMemoryException("Failed to allocate AVPacket or AVFrame.");
        }
    }

    public bool TryDecode(ReadOnlySpan<byte> annexBPayload, bool isKeyFrame, Action<DecodedStripe> onDecoded)
    {
        if (_disposed || Api is null || _codecCtx == IntPtr.Zero || annexBPayload.IsEmpty)
            return false;

        var api = Api;
        var pkt = (AvPacketPrefix*)_packet;

        // Allocate padded packet buffer via av_new_packet so libavcodec has AV_INPUT_BUFFER_PADDING_SIZE
        if (api.AvNewPacket(_packet, annexBPayload.Length) < 0)
            return false;

        try
        {
            annexBPayload.CopyTo(new Span<byte>(pkt->Data, annexBPayload.Length));
            var sendRet = api.AvcodecSendPacket(_codecCtx, _packet);
            if (sendRet < 0)
                return false;
        }
        finally
        {
            api.AvPacketUnref(_packet);
        }

        var decodedAny = false;
        while (true)
        {
            var recvRet = api.AvcodecReceiveFrame(_codecCtx, _frame);
            if (recvRet < 0)
                break;

            try
            {
                var frame = (AvFramePrefix*)_frame;
                var width = frame->Width;
                var height = frame->Height;
                var format = frame->Format;

                if (width > 0 && height > 0)
                {
                    var dstStride = width * 4;
                    var required = dstStride * height;
                    if (_bgraScratch.Length < required)
                        _bgraScratch = new byte[required];

                    fixed (byte* dstPtr = _bgraScratch)
                    {
                        if (format == AV_PIX_FMT_YUV420P || format == AV_PIX_FMT_YUVJ420P)
                        {
                            ColorConverter.Yuv420pToBgra32(
                                (byte*)frame->Data0, frame->LineSize0,
                                (byte*)frame->Data1, frame->LineSize1,
                                (byte*)frame->Data2, frame->LineSize2,
                                dstPtr, dstStride,
                                width, height);
                            decodedAny = true;
                        }
                        else if (format == AV_PIX_FMT_NV12)
                        {
                            ColorConverter.Nv12ToBgra32(
                                (byte*)frame->Data0, frame->LineSize0,
                                (byte*)frame->Data1, frame->LineSize1,
                                dstPtr, dstStride,
                                width, height);
                            decodedAny = true;
                        }
                    }

                    if (decodedAny)
                    {
                        onDecoded(new DecodedStripe
                        {
                            Width = width,
                            Height = height,
                            Stride = dstStride,
                            BgraPixels = _bgraScratch.AsSpan(0, required)
                        });
                    }
                }
            }
            finally
            {
                api.AvFrameUnref(_frame);
            }
        }

        return decodedAny;
    }

    public void Reset()
    {
        if (_disposed || Api is null || _codecCtx == IntPtr.Zero)
            return;
        Api.AvcodecFlushBuffers(_codecCtx);
    }

    private void DestroyContext()
    {
        var api = Api;
        if (api is null)
            return;

        if (_frame != IntPtr.Zero)
        {
            var f = _frame;
            api.AvFrameFree(&f);
            _frame = IntPtr.Zero;
        }

        if (_packet != IntPtr.Zero)
        {
            var p = _packet;
            api.AvPacketFree(&p);
            _packet = IntPtr.Zero;
        }

        if (_codecCtx != IntPtr.Zero)
        {
            var c = _codecCtx;
            api.AvcodecFreeContext(&c);
            _codecCtx = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        DestroyContext();
    }

    // ABI-stable prefix of AVPacket across FFmpeg 4/5/6/7 (64-bit)
    [StructLayout(LayoutKind.Sequential)]
    private struct AvPacketPrefix
    {
        public IntPtr Buf;
        public long Pts;
        public long Dts;
        public byte* Data;
        public int Size;
    }

    // ABI-stable prefix of AVFrame across FFmpeg 4/5/6/7 (64-bit)
    [StructLayout(LayoutKind.Sequential)]
    private struct AvFramePrefix
    {
        public IntPtr Data0, Data1, Data2, Data3, Data4, Data5, Data6, Data7;
        public int LineSize0, LineSize1, LineSize2, LineSize3, LineSize4, LineSize5, LineSize6, LineSize7;
        public IntPtr ExtendedData;
        public int Width;
        public int Height;
        public int NbSamples;
        public int Format;
    }

    private sealed class FFmpegApi
    {
        public string LibraryName { get; init; } = "";
        public delegate* unmanaged[Cdecl]<int, IntPtr> AvcodecFindDecoder;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr> AvcodecAllocContext3;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int> AvcodecOpen2;
        public delegate* unmanaged[Cdecl]<IntPtr*, void> AvcodecFreeContext;
        public delegate* unmanaged[Cdecl]<IntPtr, void> AvcodecFlushBuffers;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int> AvcodecSendPacket;
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int> AvcodecReceiveFrame;
        public delegate* unmanaged[Cdecl]<IntPtr> AvPacketAlloc;
        public delegate* unmanaged[Cdecl]<IntPtr, int, int> AvNewPacket;
        public delegate* unmanaged[Cdecl]<IntPtr, void> AvPacketUnref;
        public delegate* unmanaged[Cdecl]<IntPtr*, void> AvPacketFree;
        public delegate* unmanaged[Cdecl]<IntPtr> AvFrameAlloc;
        public delegate* unmanaged[Cdecl]<IntPtr, void> AvFrameUnref;
        public delegate* unmanaged[Cdecl]<IntPtr*, void> AvFrameFree;

        public static FFmpegApi? TryLoad()
        {
            string[] codecCandidates;
            string[] utilCandidates;

            if (OperatingSystem.IsLinux())
            {
                codecCandidates = ["libavcodec.so.61", "libavcodec.so.60", "libavcodec.so.59", "libavcodec.so.58", "libavcodec.so"];
                utilCandidates = ["libavutil.so.59", "libavutil.so.58", "libavutil.so.57", "libavutil.so.56", "libavutil.so"];
            }
            else if (OperatingSystem.IsMacOS())
            {
                codecCandidates =
                [
                    "libavcodec.dylib",
                    "/opt/homebrew/lib/libavcodec.dylib",
                    "/usr/local/lib/libavcodec.dylib"
                ];
                utilCandidates =
                [
                    "libavutil.dylib",
                    "/opt/homebrew/lib/libavutil.dylib",
                    "/usr/local/lib/libavutil.dylib"
                ];
            }
            else
            {
                codecCandidates = ["avcodec-61.dll", "avcodec-60.dll", "avcodec-59.dll", "avcodec-58.dll"];
                utilCandidates = ["avutil-59.dll", "avutil-58.dll", "avutil-57.dll", "avutil-56.dll"];
            }

            IntPtr codecLib = IntPtr.Zero;
            var loadedCodecName = "";
            foreach (var name in codecCandidates)
            {
                if (NativeLibrary.TryLoad(name, out codecLib))
                {
                    loadedCodecName = name;
                    break;
                }
            }

            if (codecLib == IntPtr.Zero)
                return null;

            IntPtr utilLib = IntPtr.Zero;
            foreach (var name in utilCandidates)
            {
                if (NativeLibrary.TryLoad(name, out utilLib))
                    break;
            }

            if (utilLib == IntPtr.Zero)
                utilLib = codecLib;

            if (!NativeLibrary.TryGetExport(codecLib, "avcodec_find_decoder", out var pFind) ||
                !NativeLibrary.TryGetExport(codecLib, "avcodec_alloc_context3", out var pAllocCtx) ||
                !NativeLibrary.TryGetExport(codecLib, "avcodec_open2", out var pOpen2) ||
                !NativeLibrary.TryGetExport(codecLib, "avcodec_free_context", out var pFreeCtx) ||
                !NativeLibrary.TryGetExport(codecLib, "avcodec_flush_buffers", out var pFlush) ||
                !NativeLibrary.TryGetExport(codecLib, "avcodec_send_packet", out var pSend) ||
                !NativeLibrary.TryGetExport(codecLib, "avcodec_receive_frame", out var pRecv) ||
                !NativeLibrary.TryGetExport(codecLib, "av_packet_alloc", out var pPktAlloc) ||
                !NativeLibrary.TryGetExport(codecLib, "av_new_packet", out var pNewPkt) ||
                !NativeLibrary.TryGetExport(codecLib, "av_packet_unref", out var pPktUnref) ||
                !NativeLibrary.TryGetExport(codecLib, "av_packet_free", out var pPktFree) ||
                !NativeLibrary.TryGetExport(utilLib, "av_frame_alloc", out var pFrameAlloc) ||
                !NativeLibrary.TryGetExport(utilLib, "av_frame_unref", out var pFrameUnref) ||
                !NativeLibrary.TryGetExport(utilLib, "av_frame_free", out var pFrameFree))
            {
                return null;
            }

            return new FFmpegApi
            {
                LibraryName = loadedCodecName,
                AvcodecFindDecoder = (delegate* unmanaged[Cdecl]<int, IntPtr>)pFind,
                AvcodecAllocContext3 = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr>)pAllocCtx,
                AvcodecOpen2 = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, IntPtr, int>)pOpen2,
                AvcodecFreeContext = (delegate* unmanaged[Cdecl]<IntPtr*, void>)pFreeCtx,
                AvcodecFlushBuffers = (delegate* unmanaged[Cdecl]<IntPtr, void>)pFlush,
                AvcodecSendPacket = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int>)pSend,
                AvcodecReceiveFrame = (delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int>)pRecv,
                AvPacketAlloc = (delegate* unmanaged[Cdecl]<IntPtr>)pPktAlloc,
                AvNewPacket = (delegate* unmanaged[Cdecl]<IntPtr, int, int>)pNewPkt,
                AvPacketUnref = (delegate* unmanaged[Cdecl]<IntPtr, void>)pPktUnref,
                AvPacketFree = (delegate* unmanaged[Cdecl]<IntPtr*, void>)pPktFree,
                AvFrameAlloc = (delegate* unmanaged[Cdecl]<IntPtr>)pFrameAlloc,
                AvFrameUnref = (delegate* unmanaged[Cdecl]<IntPtr, void>)pFrameUnref,
                AvFrameFree = (delegate* unmanaged[Cdecl]<IntPtr*, void>)pFrameFree
            };
        }
    }
}
