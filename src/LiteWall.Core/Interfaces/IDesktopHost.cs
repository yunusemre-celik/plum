using LiteWall.Core.Models;

namespace LiteWall.Core.Interfaces;

public interface IMonitorHostWindow : IDisposable
{
    IntPtr Handle { get; }
    void UpdateBounds(int x, int y, int width, int height);
}

public interface IDesktopHost : IDisposable
{
    event EventHandler? ExplorerRestarted;
    IMonitorHostWindow CreateMonitorHost(MonitorInfo monitor);
    void RefreshDesktopWallpaper();
}
