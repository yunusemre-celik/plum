namespace LiteWall.Core.Models;

public sealed record MonitorInfo(
    string DeviceName,
    string FriendlyName,
    int X,
    int Y,
    int Width,
    int Height,
    bool IsPrimary);
