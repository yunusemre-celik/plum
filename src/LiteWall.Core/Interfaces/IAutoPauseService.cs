using LiteWall.Core.Models;

namespace LiteWall.Core.Interfaces;

public sealed class AutoPauseChangedEventArgs : EventArgs
{
    public AutoPauseChangedEventArgs(
        bool isSessionLocked,
        bool isDisplayOff,
        bool isOnBattery,
        IReadOnlySet<string> coveredMonitors)
    {
        IsSessionLocked = isSessionLocked;
        IsDisplayOff = isDisplayOff;
        IsOnBattery = isOnBattery;
        CoveredMonitors = coveredMonitors;
    }

    public bool IsSessionLocked { get; }
    public bool IsDisplayOff { get; }
    public bool IsOnBattery { get; }
    public IReadOnlySet<string> CoveredMonitors { get; }
}

public interface IAutoPauseService : IDisposable
{
    event EventHandler<AutoPauseChangedEventArgs>? StateChanged;
    void Start();
    void Stop();
    void UpdateConfig(AutoPauseConfig config);
}
