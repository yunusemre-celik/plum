namespace LiteWall.Core.Models;

public enum ScaleMode
{
    Fill,
    Fit
}

public class MonitorAssignment
{
    public string DeviceName { get; set; } = string.Empty;
    public string? VideoPath { get; set; }
    public bool Enabled { get; set; } = true;
    public bool Muted { get; set; } = true;
    public int Volume { get; set; } = 50;
    public ScaleMode ScaleMode { get; set; } = ScaleMode.Fill;
    public bool ManuallyPaused { get; set; }
}

public class AutoPauseConfig
{
    public bool Enabled { get; set; } = true;
    public bool PauseOnFullscreenOrMaximized { get; set; } = true;
    public bool PauseOnBattery { get; set; } = true;
    public bool PauseOnLockOrDisplayOff { get; set; } = true;
}

public class AppConfig
{
    public string? LibraryFolder { get; set; }
    public bool StartWithWindows { get; set; }
    public AutoPauseConfig AutoPause { get; set; } = new();
    public Dictionary<string, MonitorAssignment> Monitors { get; set; } = new();
}
