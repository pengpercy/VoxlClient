using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace VoxlClient.Core.Video;

/// <summary>
/// Hardware-accelerated H.264 decoder on macOS using Apple VideoToolbox + CoreMedia + CoreVideo.
/// Outputs 32BGRA directly from VideoToolbox with synchronous zero-latency decoding and
/// UnmanagedCallersOnly callbacks (100% NativeAOT compatible).
/// </summary>
[SupportedOSPlatform("macos")]
public sealed unsafe class VideoToolboxH264Decoder : IVideoDecoder
{
    private const uint kCVPixelFormatType_32BGRA = 0x42475241; // 'BGRA'
    private const uint kCVPixelBufferLock_ReadOnly = 0x00000001;
    private const int kCFNumberSInt32Type = 3;

    private readonly List<NalUnit> _nalUnits = new(16);
    private byte[] _avccBuffer = new byte[65536];
    private byte[]? _sps;
    private byte[]? _pps;
    private IntPtr _formatDescription;
    private IntPtr _session;
    private bool _disposed;

    // Active callback for synchronous VTDecompressionSessionDecodeFrame invocation
    private Action<DecodedStripe>? _currentCallback;
    private GCHandle _selfHandle;

    public string Name => "macOS VideoToolbox (Hardware H.264)";

    public VideoToolboxH264Decoder()
    {
        _selfHandle = GCHandle.Alloc(this);
    }

    public bool TryDecode(ReadOnlySpan<byte> annexBPayload, bool isKeyFrame, Action<DecodedStripe> onDecoded)
    {
        if (_disposed || annexBPayload.IsEmpty)
            return false;

        AnnexBParser.ParseNalUnits(annexBPayload, _nalUnits);
        if (_nalUnits.Count == 0)
            return false;

        byte[]? newSps = null;
        byte[]? newPps = null;
        foreach (var u in _nalUnits)
        {
            if (u.NalType == 7 && newSps is null)
                newSps = annexBPayload.Slice(u.Offset, u.Length).ToArray();
            else if (u.NalType == 8 && newPps is null)
                newPps = annexBPayload.Slice(u.Offset, u.Length).ToArray();
        }

        if (newSps is not null && newPps is not null)
        {
            var changed = _session == IntPtr.Zero
                || _sps is null || _pps is null
                || !newSps.AsSpan().SequenceEqual(_sps)
                || !newPps.AsSpan().SequenceEqual(_pps);

            if (changed)
            {
                if (!ConfigureSession(newSps, newPps))
                    return false;
            }
        }

        if (_session == IntPtr.Zero || _formatDescription == IntPtr.Zero)
            return false;

        var avccLen = AnnexBParser.ConvertToAvcc(annexBPayload, _nalUnits, ref _avccBuffer);
        if (avccLen <= 0)
            return false;

        IntPtr blockBuffer = IntPtr.Zero;
        IntPtr sampleBuffer = IntPtr.Zero;
        try
        {
            fixed (byte* avccPtr = _avccBuffer)
            {
                // Allocate CMBlockBuffer backed by a copy so VideoToolbox owns its memory cleanly
                var status = CMBlockBufferCreateWithMemoryBlock(
                    IntPtr.Zero,
                    IntPtr.Zero,
                    (nuint)avccLen,
                    IntPtr.Zero,
                    IntPtr.Zero,
                    0,
                    (nuint)avccLen,
                    0,
                    out blockBuffer);
                if (status != 0 || blockBuffer == IntPtr.Zero)
                    return false;

                status = CMBlockBufferReplaceDataBytes(avccPtr, blockBuffer, 0, (nuint)avccLen);
                if (status != 0)
                    return false;
            }

            nuint sampleSize = (nuint)avccLen;
            var sbStatus = CMSampleBufferCreateReady(
                IntPtr.Zero,
                blockBuffer,
                _formatDescription,
                1,
                0,
                IntPtr.Zero,
                1,
                &sampleSize,
                out sampleBuffer);
            if (sbStatus != 0 || sampleBuffer == IntPtr.Zero)
                return false;

            _currentCallback = onDecoded;
            try
            {
                uint infoFlags = 0;
                // decodeFlags = 0 => synchronous decode: callback runs before this call returns
                var decodeStatus = VTDecompressionSessionDecodeFrame(
                    _session,
                    sampleBuffer,
                    0,
                    GCHandle.ToIntPtr(_selfHandle),
                    out infoFlags);
                return decodeStatus == 0;
            }
            finally
            {
                _currentCallback = null;
            }
        }
        finally
        {
            if (sampleBuffer != IntPtr.Zero)
                CFRelease(sampleBuffer);
            if (blockBuffer != IntPtr.Zero)
                CFRelease(blockBuffer);
        }
    }

    public void Reset()
    {
        DestroySession();
        _sps = null;
        _pps = null;
    }

    private bool ConfigureSession(byte[] sps, byte[] pps)
    {
        DestroySession();

        IntPtr fmtDesc = IntPtr.Zero;
        fixed (byte* spsPtr = sps)
        fixed (byte* ppsPtr = pps)
        {
            byte** paramPtrs = stackalloc byte*[2];
            paramPtrs[0] = spsPtr;
            paramPtrs[1] = ppsPtr;

            nuint* paramSizes = stackalloc nuint[2];
            paramSizes[0] = (nuint)sps.Length;
            paramSizes[1] = (nuint)pps.Length;

            var status = CMVideoFormatDescriptionCreateFromH264ParameterSets(
                IntPtr.Zero,
                2,
                paramPtrs,
                paramSizes,
                4,
                out fmtDesc);
            if (status != 0 || fmtDesc == IntPtr.Zero)
                return false;
        }

        // Request 32BGRA output directly from VideoToolbox
        IntPtr destAttrs = IntPtr.Zero;
        IntPtr pixelFormatNumber = IntPtr.Zero;
        try
        {
            var pixelFormatKey = GetPixelFormatTypeKey();
            var bgra = unchecked((int)kCVPixelFormatType_32BGRA);
            pixelFormatNumber = CFNumberCreate(IntPtr.Zero, kCFNumberSInt32Type, &bgra);

            if (pixelFormatKey != IntPtr.Zero && pixelFormatNumber != IntPtr.Zero)
            {
                IntPtr* keys = stackalloc IntPtr[1];
                IntPtr* values = stackalloc IntPtr[1];
                keys[0] = pixelFormatKey;
                values[0] = pixelFormatNumber;

                destAttrs = CFDictionaryCreate(
                    IntPtr.Zero,
                    keys,
                    values,
                    1,
                    IntPtr.Zero,
                    IntPtr.Zero);
            }

            var callbackRecord = new VTDecompressionOutputCallbackRecord
            {
                DecompressionOutputCallback = &OnFrameDecoded,
                DecompressionOutputRefCon = GCHandle.ToIntPtr(_selfHandle)
            };

            var vtStatus = VTDecompressionSessionCreate(
                IntPtr.Zero,
                fmtDesc,
                IntPtr.Zero,
                destAttrs,
                &callbackRecord,
                out var session);

            if (vtStatus != 0 || session == IntPtr.Zero)
            {
                CFRelease(fmtDesc);
                return false;
            }

            _formatDescription = fmtDesc;
            _session = session;
            _sps = sps;
            _pps = pps;
            return true;
        }
        finally
        {
            if (destAttrs != IntPtr.Zero)
                CFRelease(destAttrs);
            if (pixelFormatNumber != IntPtr.Zero)
                CFRelease(pixelFormatNumber);
        }
    }

    private static IntPtr _cachedPixelFormatKey;

    private static IntPtr GetPixelFormatTypeKey()
    {
        if (_cachedPixelFormatKey != IntPtr.Zero)
            return _cachedPixelFormatKey;

        if (NativeLibrary.TryLoad("/System/Library/Frameworks/CoreVideo.framework/CoreVideo", out var cvLib) &&
            NativeLibrary.TryGetExport(cvLib, "kCVPixelBufferPixelFormatTypeKey", out var symbolPtr))
        {
            _cachedPixelFormatKey = Marshal.ReadIntPtr(symbolPtr);
        }

        return _cachedPixelFormatKey;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static void OnFrameDecoded(
        IntPtr decompressionOutputRefCon,
        IntPtr sourceFrameRefCon,
        int status,
        uint infoFlags,
        IntPtr imageBuffer,
        CMTime presentationTimeStamp,
        CMTime presentationDuration)
    {
        if (status != 0 || imageBuffer == IntPtr.Zero || decompressionOutputRefCon == IntPtr.Zero)
            return;

        var handle = GCHandle.FromIntPtr(decompressionOutputRefCon);
        if (handle.Target is not VideoToolboxH264Decoder decoder)
            return;

        var callback = decoder._currentCallback;
        if (callback is null)
            return;

        if (CVPixelBufferLockBaseAddress(imageBuffer, kCVPixelBufferLock_ReadOnly) != 0)
            return;

        try
        {
            var baseAddress = CVPixelBufferGetBaseAddress(imageBuffer);
            var width = (int)CVPixelBufferGetWidth(imageBuffer);
            var height = (int)CVPixelBufferGetHeight(imageBuffer);
            var stride = (int)CVPixelBufferGetBytesPerRow(imageBuffer);
            if (baseAddress == IntPtr.Zero || width <= 0 || height <= 0 || stride < width * 4)
                return;

            var span = new ReadOnlySpan<byte>((void*)baseAddress, stride * height);
            callback(new DecodedStripe
            {
                Width = width,
                Height = height,
                Stride = stride,
                BgraPixels = span
            });
        }
        finally
        {
            CVPixelBufferUnlockBaseAddress(imageBuffer, kCVPixelBufferLock_ReadOnly);
        }
    }

    private void DestroySession()
    {
        if (_session != IntPtr.Zero)
        {
            VTDecompressionSessionInvalidate(_session);
            CFRelease(_session);
            _session = IntPtr.Zero;
        }

        if (_formatDescription != IntPtr.Zero)
        {
            CFRelease(_formatDescription);
            _formatDescription = IntPtr.Zero;
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        DestroySession();
        if (_selfHandle.IsAllocated)
            _selfHandle.Free();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CMTime
    {
        public long Value;
        public int Timescale;
        public uint Flags;
        public long Epoch;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct VTDecompressionOutputCallbackRecord
    {
        public delegate* unmanaged[Cdecl]<IntPtr, IntPtr, int, uint, IntPtr, CMTime, CMTime, void> DecompressionOutputCallback;
        public IntPtr DecompressionOutputRefCon;
    }

    private const string CoreFoundationLib = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    private const string CoreMediaLib = "/System/Library/Frameworks/CoreMedia.framework/CoreMedia";
    private const string CoreVideoLib = "/System/Library/Frameworks/CoreVideo.framework/CoreVideo";
    private const string VideoToolboxLib = "/System/Library/Frameworks/VideoToolbox.framework/VideoToolbox";

    [DllImport(CoreFoundationLib)]
    private static extern void CFRelease(IntPtr cf);

    [DllImport(CoreFoundationLib)]
    private static extern IntPtr CFNumberCreate(IntPtr allocator, int theType, int* valuePtr);

    [DllImport(CoreFoundationLib)]
    private static extern IntPtr CFDictionaryCreate(
        IntPtr allocator,
        IntPtr* keys,
        IntPtr* values,
        nint numValues,
        IntPtr keyCallBacks,
        IntPtr valueCallBacks);

    [DllImport(CoreMediaLib)]
    private static extern int CMVideoFormatDescriptionCreateFromH264ParameterSets(
        IntPtr allocator,
        nuint parameterSetCount,
        byte** parameterSetPointers,
        nuint* parameterSetSizes,
        int nalUnitHeaderLength,
        out IntPtr formatDescriptionOut);

    [DllImport(CoreMediaLib)]
    private static extern int CMBlockBufferCreateWithMemoryBlock(
        IntPtr structureAllocator,
        IntPtr memoryBlock,
        nuint blockLength,
        IntPtr blockAllocator,
        IntPtr customBlockSource,
        nuint offsetToData,
        nuint dataLength,
        uint flags,
        out IntPtr blockBufferOut);

    [DllImport(CoreMediaLib)]
    private static extern int CMBlockBufferReplaceDataBytes(
        void* sourceBytes,
        IntPtr destinationBuffer,
        nuint offsetIntoDestination,
        nuint dataLength);

    [DllImport(CoreMediaLib)]
    private static extern int CMSampleBufferCreateReady(
        IntPtr allocator,
        IntPtr dataBuffer,
        IntPtr formatDescription,
        nint numSamples,
        nint numSampleTimingEntries,
        IntPtr sampleTimingArray,
        nint numSampleSizeEntries,
        nuint* sampleSizeArray,
        out IntPtr sampleBufferOut);

    [DllImport(VideoToolboxLib)]
    private static extern int VTDecompressionSessionCreate(
        IntPtr allocator,
        IntPtr videoFormatDescription,
        IntPtr videoDecoderSpecification,
        IntPtr destinationImageBufferAttributes,
        VTDecompressionOutputCallbackRecord* outputCallback,
        out IntPtr decompressionSessionOut);

    [DllImport(VideoToolboxLib)]
    private static extern int VTDecompressionSessionDecodeFrame(
        IntPtr session,
        IntPtr sampleBuffer,
        uint decodeFlags,
        IntPtr sourceFrameRefCon,
        out uint infoFlagsOut);

    [DllImport(VideoToolboxLib)]
    private static extern void VTDecompressionSessionInvalidate(IntPtr session);

    [DllImport(CoreVideoLib)]
    private static extern int CVPixelBufferLockBaseAddress(IntPtr pixelBuffer, uint lockFlags);

    [DllImport(CoreVideoLib)]
    private static extern int CVPixelBufferUnlockBaseAddress(IntPtr pixelBuffer, uint unlockFlags);

    [DllImport(CoreVideoLib)]
    private static extern IntPtr CVPixelBufferGetBaseAddress(IntPtr pixelBuffer);

    [DllImport(CoreVideoLib)]
    private static extern nuint CVPixelBufferGetWidth(IntPtr pixelBuffer);

    [DllImport(CoreVideoLib)]
    private static extern nuint CVPixelBufferGetHeight(IntPtr pixelBuffer);

    [DllImport(CoreVideoLib)]
    private static extern nuint CVPixelBufferGetBytesPerRow(IntPtr pixelBuffer);
}
