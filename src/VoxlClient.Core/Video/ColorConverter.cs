using System.Runtime.CompilerServices;

namespace VoxlClient.Core.Video;

/// <summary>
/// Fast integer YUV420P / NV12 to BGRA32 color space conversion (BT.709 limited range).
/// </summary>
public static unsafe class ColorConverter
{
    public static void Yuv420pToBgra32(
        byte* yPlane, int yStride,
        byte* uPlane, int uStride,
        byte* vPlane, int vStride,
        byte* dstBgra, int dstStride,
        int width, int height)
    {
        for (var y = 0; y < height; y++)
        {
            var yRow = yPlane + y * yStride;
            var uRow = uPlane + (y >> 1) * uStride;
            var vRow = vPlane + (y >> 1) * vStride;
            var dstRow = dstBgra + y * dstStride;

            for (var x = 0; x < width; x++)
            {
                var uvIndex = x >> 1;
                WritePixelBgra(yRow[x], uRow[uvIndex], vRow[uvIndex], dstRow + (x << 2));
            }
        }
    }

    public static void Nv12ToBgra32(
        byte* yPlane, int yStride,
        byte* uvPlane, int uvStride,
        byte* dstBgra, int dstStride,
        int width, int height)
    {
        for (var y = 0; y < height; y++)
        {
            var yRow = yPlane + y * yStride;
            var uvRow = uvPlane + (y >> 1) * uvStride;
            var dstRow = dstBgra + y * dstStride;

            for (var x = 0; x < width; x++)
            {
                var uvIndex = (x >> 1) << 1;
                WritePixelBgra(yRow[x], uvRow[uvIndex], uvRow[uvIndex + 1], dstRow + (x << 2));
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void WritePixelBgra(int yVal, int uVal, int vVal, byte* dst)
    {
        var c = yVal - 16;
        if (c < 0) c = 0;
        var d = uVal - 128;
        var e = vVal - 128;

        // BT.709 limited-range fixed-point coefficients (scaled by 256)
        var yScaled = 298 * c + 128;
        var r = (yScaled + 459 * e) >> 8;
        var g = (yScaled - 55 * d - 136 * e) >> 8;
        var b = (yScaled + 541 * d) >> 8;

        dst[0] = ClampByte(b);
        dst[1] = ClampByte(g);
        dst[2] = ClampByte(r);
        dst[3] = 255;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ClampByte(int value)
    {
        if ((uint)value <= 255u)
            return (byte)value;
        return value < 0 ? (byte)0 : (byte)255;
    }
}
