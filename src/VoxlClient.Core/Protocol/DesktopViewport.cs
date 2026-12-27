namespace VoxlClient.Core.Protocol;

/// <summary>Maps a centered, aspect-fitted video frame to the server's logical desktop.</summary>
public static class DesktopViewport
{
    public static (int X, int Y)? Map(double x, double y, double width, double height,
        int frameWidth, int frameHeight, int desktopWidth, int desktopHeight)
    {
        if (width <= 0 || height <= 0 || frameWidth <= 0 || frameHeight <= 0 ||
            desktopWidth <= 0 || desktopHeight <= 0) return null;

        var scale = Math.Min(width / frameWidth, height / frameHeight);
        var drawWidth = frameWidth * scale;
        var drawHeight = frameHeight * scale;
        var remoteX = (x - (width - drawWidth) / 2) * desktopWidth / drawWidth;
        var remoteY = (y - (height - drawHeight) / 2) * desktopHeight / drawHeight;
        return (Math.Clamp((int)Math.Round(remoteX), 0, desktopWidth - 1),
            Math.Clamp((int)Math.Round(remoteY), 0, desktopHeight - 1));
    }
}
