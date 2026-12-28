using VoxlClient.Core.Protocol;

namespace VoxlClient.Tests;

public class DesktopInputTests
{
    [Theory]
    [InlineData("KeyA", "a", "A")]
    [InlineData("Digit7", "&", "D7")]
    [InlineData("MetaLeft", "Meta", "LeftMeta")]
    [InlineData("ArrowLeft", "ArrowLeft", "Left")]
    [InlineData("BracketRight", "]", "OemCloseBrackets")]
    [InlineData("NumpadEnter", "Enter", "Enter")]
    [InlineData("Unknown", "Control", "LeftCtrl")]
    [InlineData("Unknown", "3", "D3")]
    public void MapsDesktopKeyNames(string code, string key, string expected)
    {
        var name = X11KeysymMapper.NormalizePhysicalKey(code, key);
        Assert.Equal(expected, name);
        Assert.NotEqual(0u, X11KeysymMapper.FromKeyName(name, false, true, false));
    }

    [Fact]
    public void RejectsClicksOutsideVideoButClampsCapturedDrags()
    {
        static (int, int)? Hit(int x, int y) => DesktopViewport.Map(x, y, 800, 600, 800, 400, 400, 200, false);
        Assert.Null(Hit(400, 99));
        Assert.Null(Hit(400, 500));
        Assert.Null(Hit(-1, 150));
        Assert.Null(Hit(800, 150));
        Assert.Equal((0, 0), Hit(0, 100));
        Assert.Equal((399, 199), Hit(799, 499));
        Assert.Null(DesktopViewport.Map(99, 300, 800, 600, 600, 600, 600, 600, false));
        Assert.Equal((200, 0), DesktopViewport.Map(400, 99, 800, 600, 800, 400, 400, 200));
    }

    [Fact]
    public void MapsLetterboxAndPillarboxWithDifferentRemoteScale()
    {
        Assert.Equal((320, 180), DesktopViewport.Map(500, 500, 1000, 1000, 1280, 720, 640, 360));
        Assert.Equal((0, 0), DesktopViewport.Map(0, 20, 1000, 1000, 1280, 720, 640, 360));
        Assert.Equal((639, 359), DesktopViewport.Map(1500, 500, 1500, 500, 1280, 720, 640, 360));
        Assert.Equal((0, 180), DesktopViewport.Map(100, 250, 1500, 500, 1280, 720, 640, 360));
        Assert.Null(DesktopViewport.Map(0, 0, 0, 0, 1280, 720, 640, 360));
    }
}
