namespace VoxlClient.Views;

internal enum DockEdge { Top, Bottom, Left, Right }

internal static class ToolbarDock
{
    public static bool Vertical(this DockEdge edge) => edge is DockEdge.Left or DockEdge.Right;

    public static float Distance(this DockEdge edge, float x, float y, float width, float height) => edge switch
    {
        DockEdge.Left => x,
        DockEdge.Right => width - x,
        DockEdge.Bottom => height - y,
        _ => y
    };

    public static DockEdge Nearest(DockEdge current, float x, float y, float width, float height)
    {
        // Keep the current edge near a diagonal so a shaky hand cannot flip the layout repeatedly.
        var horizontal = y < height / 2 ? DockEdge.Top : DockEdge.Bottom;
        var vertical = x < width / 2 ? DockEdge.Left : DockEdge.Right;
        float DistanceTo(DockEdge edge) => edge.Distance(x, y, width, height);
        var nearest = DistanceTo(horizontal) <= DistanceTo(vertical) ? horizontal : vertical;
        return DistanceTo(nearest) + 22 < DistanceTo(current) ? nearest : current;
    }

    public static float Offset(float requested, float span, float length)
    {
        var limit = Math.Max(0, (span - length) / 2);
        return Math.Clamp(requested, -limit, limit);
    }
}
