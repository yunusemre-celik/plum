using LiteWall.Core.Models;
using LiteWall.Core.Services;
using Xunit;

namespace LiteWall.Tests;

public class AutoPauseEvaluatorTests
{
    private const string Monitor1 = @"\\.\DISPLAY1";
    private const string Monitor2 = @"\\.\DISPLAY2";

    [Fact]
    public void ShouldPauseMonitor_WhenManuallyPaused_AlwaysTrueEvenWhenNoAutoTriggers()
    {
        var config = new AutoPauseConfig
        {
            Enabled = true,
            PauseOnFullscreenOrMaximized = true,
            PauseOnBattery = true,
            PauseOnLockOrDisplayOff = true
        };
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool result = AutoPauseEvaluator.ShouldPauseMonitor(
            deviceName: Monitor1,
            manuallyPaused: true,
            config: config,
            isSessionLocked: false,
            isDisplayOff: false,
            isOnBattery: false,
            coveredMonitors: covered);

        Assert.True(result);
    }

    [Fact]
    public void ShouldPauseMonitor_WhenCoveredOnMonitor1_PausesOnlyMonitor1NotMonitor2()
    {
        var config = new AutoPauseConfig
        {
            Enabled = true,
            PauseOnFullscreenOrMaximized = true,
            PauseOnBattery = false,
            PauseOnLockOrDisplayOff = false
        };
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Monitor1 };

        bool pauseMonitor1 = AutoPauseEvaluator.ShouldPauseMonitor(
            deviceName: Monitor1,
            manuallyPaused: false,
            config: config,
            isSessionLocked: false,
            isDisplayOff: false,
            isOnBattery: false,
            coveredMonitors: covered);

        bool pauseMonitor2 = AutoPauseEvaluator.ShouldPauseMonitor(
            deviceName: Monitor2,
            manuallyPaused: false,
            config: config,
            isSessionLocked: false,
            isDisplayOff: false,
            isOnBattery: false,
            coveredMonitors: covered);

        Assert.True(pauseMonitor1);
        Assert.False(pauseMonitor2);
    }

    [Fact]
    public void ShouldPauseMonitor_WhenSessionLockedOrDisplayOff_PausesAllMonitors()
    {
        var config = new AutoPauseConfig
        {
            Enabled = true,
            PauseOnFullscreenOrMaximized = false,
            PauseOnBattery = false,
            PauseOnLockOrDisplayOff = true
        };
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        Assert.True(AutoPauseEvaluator.ShouldPauseMonitor(
            Monitor1, false, config, isSessionLocked: true, isDisplayOff: false, isOnBattery: false, covered));
        Assert.True(AutoPauseEvaluator.ShouldPauseMonitor(
            Monitor2, false, config, isSessionLocked: true, isDisplayOff: false, isOnBattery: false, covered));

        Assert.True(AutoPauseEvaluator.ShouldPauseMonitor(
            Monitor1, false, config, isSessionLocked: false, isDisplayOff: true, isOnBattery: false, covered));
        Assert.True(AutoPauseEvaluator.ShouldPauseMonitor(
            Monitor2, false, config, isSessionLocked: false, isDisplayOff: true, isOnBattery: false, covered));

        Assert.False(AutoPauseEvaluator.ShouldPauseMonitor(
            Monitor1, false, config, isSessionLocked: false, isDisplayOff: false, isOnBattery: false, covered));
    }

    [Fact]
    public void ShouldPauseMonitor_WhenOnBattery_RespectsPauseOnBatteryFlag()
    {
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var pauseOnBatteryConfig = new AutoPauseConfig
        {
            Enabled = true,
            PauseOnFullscreenOrMaximized = false,
            PauseOnBattery = true,
            PauseOnLockOrDisplayOff = false
        };

        var ignoreBatteryConfig = new AutoPauseConfig
        {
            Enabled = true,
            PauseOnFullscreenOrMaximized = false,
            PauseOnBattery = false,
            PauseOnLockOrDisplayOff = false
        };

        Assert.True(AutoPauseEvaluator.ShouldPauseMonitor(
            Monitor1, false, pauseOnBatteryConfig, false, false, isOnBattery: true, covered));
        Assert.False(AutoPauseEvaluator.ShouldPauseMonitor(
            Monitor1, false, pauseOnBatteryConfig, false, false, isOnBattery: false, covered));
        Assert.False(AutoPauseEvaluator.ShouldPauseMonitor(
            Monitor1, false, ignoreBatteryConfig, false, false, isOnBattery: true, covered));
    }

    [Fact]
    public void ShouldPauseMonitor_WhenAutoPauseDisabled_IgnoresAllAutoTriggersButRespectsManualPause()
    {
        var disabledConfig = new AutoPauseConfig
        {
            Enabled = false,
            PauseOnFullscreenOrMaximized = true,
            PauseOnBattery = true,
            PauseOnLockOrDisplayOff = true
        };
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Monitor1 };

        bool autoResult = AutoPauseEvaluator.ShouldPauseMonitor(
            deviceName: Monitor1,
            manuallyPaused: false,
            config: disabledConfig,
            isSessionLocked: true,
            isDisplayOff: true,
            isOnBattery: true,
            coveredMonitors: covered);

        bool manualResult = AutoPauseEvaluator.ShouldPauseMonitor(
            deviceName: Monitor1,
            manuallyPaused: true,
            config: disabledConfig,
            isSessionLocked: true,
            isDisplayOff: true,
            isOnBattery: true,
            coveredMonitors: covered);

        Assert.False(autoResult);
        Assert.True(manualResult);
    }

    [Fact]
    public void IsMonitorCoveredByWindow_MatchesFullscreenAndMaximizedWithinTolerance()
    {
        var primary = new MonitorInfo(Monitor1, "Primary", 0, 0, 1920, 1080, IsPrimary: true);
        var leftMonitor = new MonitorInfo(Monitor2, "Left", -1920, 0, 1920, 1080, IsPrimary: false);

        // Exact fullscreen window
        Assert.True(AutoPauseEvaluator.IsMonitorCoveredByWindow(primary, 0, 0, 1920, 1080, isMaximized: false));

        // Fullscreen window within small tolerance (e.g., 4px inset)
        Assert.True(AutoPauseEvaluator.IsMonitorCoveredByWindow(primary, 4, 4, 1916, 1076, isMaximized: false));

        // Maximized window with DWM invisible border overhang and taskbar at bottom (40px)
        Assert.True(AutoPauseEvaluator.IsMonitorCoveredByWindow(primary, -8, -8, 1928, 1040, isMaximized: true));

        // Fullscreen window on negative-coordinate left monitor
        Assert.True(AutoPauseEvaluator.IsMonitorCoveredByWindow(leftMonitor, -1920, 0, 0, 1080, isMaximized: false));

        // Normal non-fullscreen window should not cover monitor
        Assert.False(AutoPauseEvaluator.IsMonitorCoveredByWindow(primary, 100, 100, 1400, 900, isMaximized: false));

        // Maximized window on left monitor (with 8px DWM border spilling onto primary) must not cover primary
        Assert.False(AutoPauseEvaluator.IsMonitorCoveredByWindow(primary, -1928, -8, 8, 1040, isMaximized: true));
    }
}
