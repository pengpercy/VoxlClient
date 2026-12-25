namespace VoxlClient.Core.Video;

public static class NativeH264DecoderFactory
{
    public static IVideoDecoder Create()
    {
        if (OperatingSystem.IsMacOS())
        {
            return new VideoToolboxH264Decoder();
        }

        if (OperatingSystem.IsWindows())
        {
            try
            {
                return new MediaFoundationH264Decoder();
            }
            catch when (FFmpegH264Decoder.IsAvailable)
            {
                return new FFmpegH264Decoder();
            }
        }

        if (FFmpegH264Decoder.IsAvailable)
        {
            return new FFmpegH264Decoder();
        }

        throw new PlatformNotSupportedException(
            "未找到可用的原生 H.264 解码器。在 Linux 上请安装系统 ffmpeg/libavcodec（例如 libavcodec-dev 或 ffmpeg）。");
    }

    public static string DescribeBackend()
    {
        if (OperatingSystem.IsMacOS())
            return "macOS VideoToolbox (Hardware H.264)";
        if (OperatingSystem.IsWindows())
            return "Windows Media Foundation (H.264 MFT)";
        if (FFmpegH264Decoder.IsAvailable)
            return "Linux FFmpeg libavcodec (H.264)";
        return "无可用解码器（请安装 libavcodec）";
    }
}
