using LiteWall.Core.Models;
using LiteWall.Win32;
using Xunit;

namespace LiteWall.Tests;

public sealed class DesktopCoordinateTests
{
    [Fact]
    public void ToClientBounds_PrimaryMonitorAtZero_ReturnsSameCoordinates()
    {
        var primary = new MonitorInfo(
            DeviceName: @"\\.\DISPLAY1",
            FriendlyName: "Monitor 1",
            X: 0,
            Y: 0,
            Width: 1920,
            Height: 1080,
            IsPrimary: true);

        var bounds = DesktopCoordinateMapper.ToClientBounds(primary, parentOriginX: 0, parentOriginY: 0);

        Assert.Equal((0, 0, 1920, 1080), bounds);
    }

    [Fact]
    public void ToClientBounds_LeftMonitorWithNegativeX_TranslatesToNonNegativeClientX()
    {
        var leftMonitor = new MonitorInfo(
            DeviceName: @"\\.\DISPLAY2",
            FriendlyName: "Monitor 2",
            X: -1920,
            Y: 0,
            Width: 1920,
            Height: 1080,
            IsPrimary: false);

        var primaryMonitor = new MonitorInfo(
            DeviceName: @"\\.\DISPLAY1",
            FriendlyName: "Monitor 1",
            X: 0,
            Y: 0,
            Width: 2560,
            Height: 1440,
            IsPrimary: true);

        var leftBounds = DesktopCoordinateMapper.ToClientBounds(leftMonitor, parentOriginX: -1920, parentOriginY: 0);
        var primaryBounds = DesktopCoordinateMapper.ToClientBounds(primaryMonitor, parentOriginX: -1920, parentOriginY: 0);

        Assert.Equal((0, 0, 1920, 1080), leftBounds);
        Assert.Equal((1920, 0, 2560, 1440), primaryBounds);
    }

    [Fact]
    public void ToClientBounds_TopMonitorWithNegativeY_TranslatesCorrectly()
    {
        var topMonitor = new MonitorInfo(
            DeviceName: @"\\.\DISPLAY2",
            FriendlyName: "Monitor 2",
            X: 0,
            Y: -1080,
            Width: 1920,
            Height: 1080,
            IsPrimary: false);

        var primaryMonitor = new MonitorInfo(
            DeviceName: @"\\.\DISPLAY1",
            FriendlyName: "Monitor 1",
            X: 0,
            Y: 0,
            Width: 1920,
            Height: 1080,
            IsPrimary: true);

        var topBounds = DesktopCoordinateMapper.ToClientBounds(topMonitor, parentOriginX: 0, parentOriginY: -1080);
        var primaryBounds = DesktopCoordinateMapper.ToClientBounds(primaryMonitor, parentOriginX: 0, parentOriginY: -1080);

        Assert.Equal((0, 0, 1920, 1080), topBounds);
        Assert.Equal((0, 1080, 1920, 1080), primaryBounds);
    }
}
