using LiteWall.Core.Models;

namespace LiteWall.Core.Services;

public static class AutoPauseEvaluator
{
    private const int FullscreenTolerancePx = 8;
    private const double MaximizedCoverageRatio = 0.85;

    public static bool ShouldPauseMonitor(
        string deviceName,
        bool manuallyPaused,
        AutoPauseConfig config,
        bool isSessionLocked,
        bool isDisplayOff,
        bool isOnBattery,
        IReadOnlySet<string> coveredMonitors)
    {
        if (manuallyPaused)
        {
            return true;
        }

        if (config is null || !config.Enabled)
        {
            return false;
        }

        if (config.PauseOnLockOrDisplayOff && (isSessionLocked || isDisplayOff))
        {
            return true;
        }

        if (config.PauseOnBattery && isOnBattery)
        {
            return true;
        }

        if (config.PauseOnFullscreenOrMaximized &&
            coveredMonitors is not null &&
            !string.IsNullOrEmpty(deviceName) &&
            coveredMonitors.Contains(deviceName))
        {
            return true;
        }

        return false;
    }

    public static bool IsMonitorCoveredByWindow(
        MonitorInfo monitor,
        int winLeft,
        int winTop,
        int winRight,
        int winBottom,
        bool isMaximized)
    {
        if (monitor is null || monitor.Width <= 0 || monitor.Height <= 0)
        {
            return false;
        }

        if (winRight <= winLeft || winBottom <= winTop)
        {
            return false;
        }

        int monLeft = monitor.X;
        int monTop = monitor.Y;
        int monRight = monitor.X + monitor.Width;
        int monBottom = monitor.Y + monitor.Height;

        if (isMaximized)
        {
            int interLeft = Math.Max(monLeft, winLeft);
            int interTop = Math.Max(monTop, winTop);
            int interRight = Math.Min(monRight, winRight);
            int interBottom = Math.Min(monBottom, winBottom);

            int interWidth = interRight - interLeft;
            int interHeight = interBottom - interTop;

            if (interWidth <= 0 || interHeight <= 0)
            {
                return false;
            }

            return interWidth >= monitor.Width * MaximizedCoverageRatio &&
                   interHeight >= monitor.Height * MaximizedCoverageRatio;
        }

        return winLeft <= monLeft + FullscreenTolerancePx &&
               winTop <= monTop + FullscreenTolerancePx &&
               winRight >= monRight - FullscreenTolerancePx &&
               winBottom >= monBottom - FullscreenTolerancePx;
    }
}
