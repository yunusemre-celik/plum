using LiteWall.Core.Models;

namespace LiteWall.Win32;

public static class DesktopCoordinateMapper
{
    public static (int X, int Y, int Width, int Height) ToClientBounds(
        MonitorInfo monitor,
        int parentOriginX,
        int parentOriginY)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        return (
            X: monitor.X - parentOriginX,
            Y: monitor.Y - parentOriginY,
            Width: monitor.Width,
            Height: monitor.Height);
    }
}
