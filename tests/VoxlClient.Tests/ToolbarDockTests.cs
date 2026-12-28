using VoxlClient.Views;

namespace VoxlClient.Tests;

public class ToolbarDockTests
{
    [Fact]
    public void FollowsFourEdgesWithoutFlippingAtCorners()
    {
        var edge = DockEdge.Top;
        DockEdge Move(float x, float y) => edge = ToolbarDock.Nearest(edge, x, y, 1000, 640);
        Assert.Equal(DockEdge.Top, Move(4, 15));
        Assert.Equal(DockEdge.Left, Move(4, 100));
        Assert.Equal(DockEdge.Left, Move(12, 636));
        Assert.Equal(DockEdge.Bottom, Move(500, 636));
        Assert.Equal(DockEdge.Right, Move(990, 320));
        Assert.Equal(DockEdge.Top, Move(500, 0));
    }

    [Fact]
    public void KeepsEntireToolbarInBounds()
    {
        Assert.Equal(-100f, ToolbarDock.Offset(-300, 1000, 800));
        Assert.Equal(120f, ToolbarDock.Offset(420, 640, 400));
        Assert.Equal(0f, ToolbarDock.Offset(100, 640, 800));
    }
}
