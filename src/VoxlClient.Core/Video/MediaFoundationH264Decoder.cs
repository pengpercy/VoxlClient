using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace VoxlClient.Core.Video;

/// <summary>
/// Native Windows Media Foundation H.264 decoder (CLSID_CMSH264DecoderMFT) using direct COM vtable
/// calls — zero external DLLs required on Windows 7/10/11 and 100% NativeAOT compatible.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed unsafe class MediaFoundationH264Decoder : IVideoDecoder
{
    private const uint MF_VERSION = 0x00020070;
    private const uint MFSTARTUP_LITE = 1;
    private const uint CLSCTX_INPROC_SERVER = 1;
    private const int MF_E_TRANSFORM_NEED_MORE_INPUT = unchecked((int)0xC00D6D72);
    private const int MF_E_TRANSFORM_STREAM_CHANGE = unchecked((int)0xC00D6D61);

    private const uint MFT_MESSAGE_COMMAND_FLUSH = 0x00000000;
    private const uint MFT_MESSAGE_NOTIFY_BEGIN_STREAMING = 0x10000000;
    private const uint MFT_MESSAGE_NOTIFY_START_OF_STREAM = 0x10000003;

    private static readonly Guid CLSID_CMSH264DecoderMFT = new("62CE7E72-4C71-4D20-B15D-452831A87D9D");
    private static readonly Guid IID_IMFTransform = new("BF94C121-5B05-4E6F-8000-BA598961414D");
    private static readonly Guid MF_MT_MAJOR_TYPE = new("48EBA18E-F8C9-4687-BF11-0A74C9F96A8F");
    private static readonly Guid MF_MT_SUBTYPE = new("F7E34C9A-42E8-4714-B74B-CB29D72C35E5");
    private static readonly Guid MF_MT_FRAME_SIZE = new("1652C33D-D6B2-4012-B834-72030849A37D");
    private static readonly Guid MF_MT_DEFAULT_STRIDE = new("644B4E48-1E02-4516-B0EB-C01CA9D49AC6");
    private static readonly Guid MFMediaType_Video = new("73646976-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFVideoFormat_H264 = new("34363248-0000-0010-8000-00AA00389B71");
    private static readonly Guid MFVideoFormat_NV12 = new("3231564E-0000-0010-8000-00AA00389B71");
    private static readonly Guid MF_LOW_LATENCY = new("9C27891A-ED7A-40E1-88E8-B22727A024EE");

    private IntPtr _transform;
    private int _width;
    private int _height;
    private int _stride;
    private uint _outputBufferSize;
    private byte[] _bgraScratch = [];
    private long _sampleTime;
    private bool _mfStarted;
    private bool _disposed;

    public string Name => "Windows Media Foundation (H.264 MFT)";

    public MediaFoundationH264Decoder()
    {
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException("Media Foundation is only available on Windows.");

        CoInitializeEx(IntPtr.Zero, 0); // COINIT_MULTITHREADED
        var hr = MFStartup(MF_VERSION, MFSTARTUP_LITE);
        if (hr < 0)
            throw new InvalidOperationException($"MFStartup failed: 0x{hr:X8}");
        _mfStarted = true;

        var clsid = CLSID_CMSH264DecoderMFT;
        var iid = IID_IMFTransform;
        hr = CoCreateInstance(&clsid, IntPtr.Zero, CLSCTX_INPROC_SERVER, &iid, out _transform);
        if (hr < 0 || _transform == IntPtr.Zero)
        {
            Dispose();
            throw new InvalidOperationException($"Failed to create H.264 MFT: 0x{hr:X8}");
        }

        // Enable low-latency mode if supported on the MFT attributes
        if (MftGetAttributes(_transform, out var attrs) == 0 && attrs != IntPtr.Zero)
        {
            var key = MF_LOW_LATENCY;
            AttributesSetUInt32(attrs, &key, 1);
            ComRelease(attrs);
        }

        ConfigureTypes();
    }

    private void ConfigureTypes()
    {
        if (MFCreateMediaType(out var inputType) < 0)
            throw new InvalidOperationException("MFCreateMediaType failed.");
        try
        {
            var majorKey = MF_MT_MAJOR_TYPE;
            var majorVal = MFMediaType_Video;
            var subKey = MF_MT_SUBTYPE;
            var subVal = MFVideoFormat_H264;
            AttributesSetGuid(inputType, &majorKey, &majorVal);
            AttributesSetGuid(inputType, &subKey, &subVal);

            var hr = MftSetInputType(_transform, 0, inputType, 0);
            if (hr < 0)
                throw new InvalidOperationException($"IMFTransform::SetInputType failed: 0x{hr:X8}");
        }
        finally
        {
            ComRelease(inputType);
        }

        SelectNv12OutputType();
        MftProcessMessage(_transform, MFT_MESSAGE_NOTIFY_BEGIN_STREAMING, IntPtr.Zero);
        MftProcessMessage(_transform, MFT_MESSAGE_NOTIFY_START_OF_STREAM, IntPtr.Zero);
    }

    private bool SelectNv12OutputType()
    {
        for (uint idx = 0; idx < 32; idx++)
        {
            if (MftGetOutputAvailableType(_transform, 0, idx, out var outType) < 0 || outType == IntPtr.Zero)
                break;

            try
            {
                var subKey = MF_MT_SUBTYPE;
                if (AttributesGetGuid(outType, &subKey, out var subGuid) == 0 && subGuid == MFVideoFormat_NV12)
                {
                    if (MftSetOutputType(_transform, 0, outType, 0) == 0)
                    {
                        ReadOutputGeometry(outType);
                        return true;
                    }
                }
            }
            finally
            {
                ComRelease(outType);
            }
        }

        return false;
    }

    private void ReadOutputGeometry(IntPtr mediaType)
    {
        var sizeKey = MF_MT_FRAME_SIZE;
        if (AttributesGetUInt64(mediaType, &sizeKey, out var packed) == 0)
        {
            _width = (int)(packed >> 32);
            _height = (int)(packed & 0xFFFFFFFF);
        }

        var strideKey = MF_MT_DEFAULT_STRIDE;
        if (AttributesGetUInt32(mediaType, &strideKey, out var strideVal) == 0 && (int)strideVal > 0)
            _stride = (int)strideVal;
        else
            _stride = _width;

        if (MftGetOutputStreamInfo(_transform, 0, out var info) == 0 && info.CbSize > 0)
            _outputBufferSize = info.CbSize;
        else if (_stride > 0 && _height > 0)
            _outputBufferSize = (uint)(_stride * _height * 3 / 2);
    }

    public bool TryDecode(ReadOnlySpan<byte> annexBPayload, bool isKeyFrame, Action<DecodedStripe> onDecoded)
    {
        if (_disposed || _transform == IntPtr.Zero || annexBPayload.IsEmpty)
            return false;

        if (MFCreateSample(out var inSample) < 0 || inSample == IntPtr.Zero)
            return false;

        IntPtr inBuffer = IntPtr.Zero;
        try
        {
            if (MFCreateMemoryBuffer((uint)annexBPayload.Length, out inBuffer) < 0 || inBuffer == IntPtr.Zero)
                return false;

            if (MediaBufferLock(inBuffer, out var dstPtr, out _, out _) == 0)
            {
                try
                {
                    annexBPayload.CopyTo(new Span<byte>(dstPtr, annexBPayload.Length));
                }
                finally
                {
                    MediaBufferUnlock(inBuffer);
                }
            }

            MediaBufferSetCurrentLength(inBuffer, (uint)annexBPayload.Length);
            SampleAddBuffer(inSample, inBuffer);
            SampleSetSampleTime(inSample, _sampleTime);
            SampleSetSampleDuration(inSample, 166666);
            _sampleTime += 166666;

            var hr = MftProcessInput(_transform, 0, inSample, 0);
            if (hr < 0)
                return false;
        }
        finally
        {
            if (inBuffer != IntPtr.Zero) ComRelease(inBuffer);
            ComRelease(inSample);
        }

        return DrainOutput(onDecoded);
    }

    private bool DrainOutput(Action<DecodedStripe> onDecoded)
    {
        var decodedAny = false;
        while (true)
        {
            var bufSize = _outputBufferSize > 0 ? _outputBufferSize : 1920u * 1080u * 2u;
            if (MFCreateSample(out var outSample) < 0 || outSample == IntPtr.Zero)
                break;
            if (MFCreateMemoryBuffer(bufSize, out var outBuffer) < 0 || outBuffer == IntPtr.Zero)
            {
                ComRelease(outSample);
                break;
            }

            SampleAddBuffer(outSample, outBuffer);

            var dataBuffer = new MftOutputDataBuffer
            {
                StreamId = 0,
                Sample = outSample,
                Status = 0,
                Events = IntPtr.Zero
            };

            var hr = MftProcessOutput(_transform, 0, 1, &dataBuffer, out _);

            if (dataBuffer.Events != IntPtr.Zero)
                ComRelease(dataBuffer.Events);

            if (hr == MF_E_TRANSFORM_STREAM_CHANGE)
            {
                ComRelease(outBuffer);
                ComRelease(outSample);
                if (!SelectNv12OutputType())
                    break;
                continue;
            }

            if (hr == MF_E_TRANSFORM_NEED_MORE_INPUT || hr < 0)
            {
                ComRelease(outBuffer);
                ComRelease(outSample);
                break;
            }

            try
            {
                if (_width > 0 && _height > 0 && MediaBufferLock(outBuffer, out var nv12Ptr, out _, out var curLen) == 0)
                {
                    try
                    {
                        var yStride = _stride > 0 ? _stride : _width;
                        var ySize = yStride * _height;
                        if (curLen >= ySize + yStride * (_height / 2))
                        {
                            var dstStride = _width * 4;
                            var needed = dstStride * _height;
                            if (_bgraScratch.Length < needed)
                                _bgraScratch = new byte[needed];

                            fixed (byte* dstPtr = _bgraScratch)
                            {
                                ColorConverter.Nv12ToBgra32(
                                    nv12Ptr, yStride,
                                    nv12Ptr + ySize, yStride,
                                    dstPtr, dstStride,
                                    _width, _height);
                            }

                            decodedAny = true;
                            onDecoded(new DecodedStripe
                            {
                                Width = _width,
                                Height = _height,
                                Stride = dstStride,
                                BgraPixels = _bgraScratch.AsSpan(0, needed)
                            });
                        }
                    }
                    finally
                    {
                        MediaBufferUnlock(outBuffer);
                    }
                }
            }
            finally
            {
                ComRelease(outBuffer);
                ComRelease(outSample);
            }
        }

        return decodedAny;
    }

    public void Reset()
    {
        if (_disposed || _transform == IntPtr.Zero)
            return;
        MftProcessMessage(_transform, MFT_MESSAGE_COMMAND_FLUSH, IntPtr.Zero);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (_transform != IntPtr.Zero)
        {
            ComRelease(_transform);
            _transform = IntPtr.Zero;
        }
        if (_mfStarted)
        {
            MFShutdown();
            _mfStarted = false;
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MftOutputStreamInfo
    {
        public uint Flags;
        public uint CbSize;
        public uint CbAlignment;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MftOutputDataBuffer
    {
        public uint StreamId;
        public IntPtr Sample;
        public uint Status;
        public IntPtr Events;
    }

    // COM vtable helpers (IUnknown = 0..2)
    private static void ComRelease(IntPtr comPtr)
    {
        var vtbl = *(IntPtr**)comPtr;
        ((delegate* unmanaged[Stdcall]<IntPtr, uint>)vtbl[2])(comPtr);
    }

    // IMFAttributes vtable offsets: GetUINT32=4, GetUINT64=5, GetGUID=7, SetUINT32=21, SetGUID=24
    private static int AttributesGetUInt32(IntPtr attrs, Guid* key, out uint val)
    {
        uint v = 0;
        var vtbl = *(IntPtr**)attrs;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint*, int>)vtbl[4])(attrs, key, &v);
        val = v;
        return hr;
    }

    private static int AttributesGetUInt64(IntPtr attrs, Guid* key, out ulong val)
    {
        ulong v = 0;
        var vtbl = *(IntPtr**)attrs;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, ulong*, int>)vtbl[5])(attrs, key, &v);
        val = v;
        return hr;
    }

    private static int AttributesGetGuid(IntPtr attrs, Guid* key, out Guid val)
    {
        Guid g = default;
        var vtbl = *(IntPtr**)attrs;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)vtbl[7])(attrs, key, &g);
        val = g;
        return hr;
    }

    private static int AttributesSetUInt32(IntPtr attrs, Guid* key, uint val)
    {
        var vtbl = *(IntPtr**)attrs;
        return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, uint, int>)vtbl[21])(attrs, key, val);
    }

    private static int AttributesSetGuid(IntPtr attrs, Guid* key, Guid* val)
    {
        var vtbl = *(IntPtr**)attrs;
        return ((delegate* unmanaged[Stdcall]<IntPtr, Guid*, Guid*, int>)vtbl[24])(attrs, key, val);
    }

    // IMFTransform vtable offsets:
    // 8=GetOutputStreamInfo, 9=GetAttributes, 14=GetOutputAvailableType, 15=SetInputType,
    // 16=SetOutputType, 23=ProcessMessage, 24=ProcessInput, 25=ProcessOutput
    private static int MftGetOutputStreamInfo(IntPtr mft, uint streamId, out MftOutputStreamInfo info)
    {
        MftOutputStreamInfo i = default;
        var vtbl = *(IntPtr**)mft;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, MftOutputStreamInfo*, int>)vtbl[8])(mft, streamId, &i);
        info = i;
        return hr;
    }

    private static int MftGetAttributes(IntPtr mft, out IntPtr attrs)
    {
        IntPtr a = IntPtr.Zero;
        var vtbl = *(IntPtr**)mft;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)vtbl[9])(mft, &a);
        attrs = a;
        return hr;
    }

    private static int MftGetOutputAvailableType(IntPtr mft, uint streamId, uint index, out IntPtr type)
    {
        IntPtr t = IntPtr.Zero;
        var vtbl = *(IntPtr**)mft;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, int>)vtbl[14])(mft, streamId, index, &t);
        type = t;
        return hr;
    }

    private static int MftSetInputType(IntPtr mft, uint streamId, IntPtr type, uint flags)
    {
        var vtbl = *(IntPtr**)mft;
        return ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)vtbl[15])(mft, streamId, type, flags);
    }

    private static int MftSetOutputType(IntPtr mft, uint streamId, IntPtr type, uint flags)
    {
        var vtbl = *(IntPtr**)mft;
        return ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)vtbl[16])(mft, streamId, type, flags);
    }

    private static int MftProcessMessage(IntPtr mft, uint msg, IntPtr param)
    {
        var vtbl = *(IntPtr**)mft;
        return ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, int>)vtbl[23])(mft, msg, param);
    }

    private static int MftProcessInput(IntPtr mft, uint streamId, IntPtr sample, uint flags)
    {
        var vtbl = *(IntPtr**)mft;
        return ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr, uint, int>)vtbl[24])(mft, streamId, sample, flags);
    }

    private static int MftProcessOutput(IntPtr mft, uint flags, uint count, MftOutputDataBuffer* buffers, out uint status)
    {
        uint s = 0;
        var vtbl = *(IntPtr**)mft;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, MftOutputDataBuffer*, uint*, int>)vtbl[25])(mft, flags, count, buffers, &s);
        status = s;
        return hr;
    }

    // IMFMediaBuffer vtable: 3=Lock, 4=Unlock, 6=SetCurrentLength
    private static int MediaBufferLock(IntPtr buf, out byte* data, out uint maxLen, out uint curLen)
    {
        byte* d = null;
        uint m = 0, c = 0;
        var vtbl = *(IntPtr**)buf;
        var hr = ((delegate* unmanaged[Stdcall]<IntPtr, byte**, uint*, uint*, int>)vtbl[3])(buf, &d, &m, &c);
        data = d;
        maxLen = m;
        curLen = c;
        return hr;
    }

    private static int MediaBufferUnlock(IntPtr buf)
    {
        var vtbl = *(IntPtr**)buf;
        return ((delegate* unmanaged[Stdcall]<IntPtr, int>)vtbl[4])(buf);
    }

    private static int MediaBufferSetCurrentLength(IntPtr buf, uint len)
    {
        var vtbl = *(IntPtr**)buf;
        return ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)vtbl[6])(buf, len);
    }

    // IMFSample vtable (inherits IMFAttributes: 0..32): 36=SetSampleTime, 38=SetSampleDuration, 42=AddBuffer
    private static int SampleSetSampleTime(IntPtr sample, long time)
    {
        var vtbl = *(IntPtr**)sample;
        return ((delegate* unmanaged[Stdcall]<IntPtr, long, int>)vtbl[36])(sample, time);
    }

    private static int SampleSetSampleDuration(IntPtr sample, long duration)
    {
        var vtbl = *(IntPtr**)sample;
        return ((delegate* unmanaged[Stdcall]<IntPtr, long, int>)vtbl[38])(sample, duration);
    }

    private static int SampleAddBuffer(IntPtr sample, IntPtr buffer)
    {
        var vtbl = *(IntPtr**)sample;
        return ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)vtbl[42])(sample, buffer);
    }

    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr reserved, uint coInit);

    [DllImport("ole32.dll")]
    private static extern int CoCreateInstance(
        Guid* rclsid,
        IntPtr pUnkOuter,
        uint dwClsContext,
        Guid* riid,
        out IntPtr ppv);

    [DllImport("mfplat.dll")]
    private static extern int MFStartup(uint version, uint flags);

    [DllImport("mfplat.dll")]
    private static extern int MFShutdown();

    [DllImport("mfplat.dll")]
    private static extern int MFCreateMediaType(out IntPtr mediaType);

    [DllImport("mfplat.dll")]
    private static extern int MFCreateMemoryBuffer(uint maxLength, out IntPtr buffer);

    [DllImport("mfplat.dll")]
    private static extern int MFCreateSample(out IntPtr sample);
}
