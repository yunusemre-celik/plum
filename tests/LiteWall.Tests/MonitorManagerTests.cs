using LiteWall.Core.Interfaces;
using LiteWall.Core.Models;
using LiteWall.Core.Services;
using Xunit;

namespace LiteWall.Tests;

public class MonitorManagerTests
{
    private static readonly MonitorInfo Monitor1 = new(
        @"\\.\DISPLAY1", "Monitor 1", 0, 0, 1920, 1080, IsPrimary: true);

    private static readonly MonitorInfo Monitor2 = new(
        @"\\.\DISPLAY2", "Monitor 2", 1920, 0, 2560, 1440, IsPrimary: false);

    [Fact]
    public void AssignVideo_CreatesHostAndPlayerOnlyForTargetMonitor()
    {
        var configService = new FakeConfigService();
        var desktopHost = new FakeDesktopHost();
        var playerFactory = new FakeVideoPlayerFactory();
        var autoPause = new FakeAutoPauseService();
        IReadOnlyList<MonitorInfo> monitors = new[] { Monitor1, Monitor2 };

        using var manager = new MonitorManager(
            configService,
            desktopHost,
            playerFactory,
            autoPause,
            () => monitors,
            _ => true);

        manager.AssignVideo(Monitor1.DeviceName, @"C:\Videos\ocean.mp4");

        Assert.Single(desktopHost.CreatedHosts);
        Assert.Equal(Monitor1.DeviceName, desktopHost.CreatedHosts[0].Monitor.DeviceName);
        Assert.Single(playerFactory.CreatedPlayers);
        Assert.Equal(@"C:\Videos\ocean.mp4", playerFactory.CreatedPlayers[0].LoadedPath);
        Assert.False(playerFactory.CreatedPlayers[0].IsPaused);
        Assert.True(configService.SaveCount >= 1);

        var assignment1 = manager.GetAssignment(Monitor1.DeviceName);
        Assert.True(assignment1.Enabled);
        Assert.Equal(@"C:\Videos\ocean.mp4", assignment1.VideoPath);

        // Monitor 2 should remain untouched (no host or player created)
        Assert.DoesNotContain(desktopHost.CreatedHosts, h => h.Monitor.DeviceName == Monitor2.DeviceName);
    }

    [Fact]
    public void DisableMonitor_DisposesPlayerAndHostAndRefreshesDesktop()
    {
        var configService = new FakeConfigService();
        var desktopHost = new FakeDesktopHost();
        var playerFactory = new FakeVideoPlayerFactory();
        var autoPause = new FakeAutoPauseService();
        IReadOnlyList<MonitorInfo> monitors = new[] { Monitor1, Monitor2 };

        using var manager = new MonitorManager(
            configService,
            desktopHost,
            playerFactory,
            autoPause,
            () => monitors,
            _ => true);

        manager.AssignVideo(Monitor1.DeviceName, @"C:\Videos\forest.mp4");
        var host = desktopHost.CreatedHosts[0];
        var player = playerFactory.CreatedPlayers[0];

        manager.DisableMonitor(Monitor1.DeviceName);

        Assert.True(player.Disposed);
        Assert.True(host.Disposed);
        Assert.Equal(1, desktopHost.RefreshCount);
        Assert.False(manager.GetAssignment(Monitor1.DeviceName).Enabled);
    }

    [Fact]
    public void ApplySavedAssignments_SkipsMissingVideoFileWithoutThrowing()
    {
        var initialConfig = new AppConfig
        {
            Monitors =
            {
                [Monitor1.DeviceName] = new MonitorAssignment
                {
                    DeviceName = Monitor1.DeviceName,
                    VideoPath = @"C:\Videos\deleted.mp4",
                    Enabled = true
                },
                [Monitor2.DeviceName] = new MonitorAssignment
                {
                    DeviceName = Monitor2.DeviceName,
                    VideoPath = @"C:\Videos\existing.mp4",
                    Enabled = true
                }
            }
        };

        var configService = new FakeConfigService(initialConfig);
        var desktopHost = new FakeDesktopHost();
        var playerFactory = new FakeVideoPlayerFactory();
        var autoPause = new FakeAutoPauseService();
        IReadOnlyList<MonitorInfo> monitors = new[] { Monitor1, Monitor2 };

        using var manager = new MonitorManager(
            configService,
            desktopHost,
            playerFactory,
            autoPause,
            () => monitors,
            path => string.Equals(path, @"C:\Videos\existing.mp4", StringComparison.OrdinalIgnoreCase));

        var ex = Record.Exception(() => manager.ApplySavedAssignments());

        Assert.Null(ex);
        Assert.Single(desktopHost.CreatedHosts);
        Assert.Equal(Monitor2.DeviceName, desktopHost.CreatedHosts[0].Monitor.DeviceName);
        Assert.Single(playerFactory.CreatedPlayers);
        Assert.Equal(@"C:\Videos\existing.mp4", playerFactory.CreatedPlayers[0].LoadedPath);
    }

    [Fact]
    public void AutoPauseStateChanged_PausesOnlyCoveredMonitor_NeverUnpausesManuallyPausedMonitor()
    {
        var configService = new FakeConfigService();
        var desktopHost = new FakeDesktopHost();
        var playerFactory = new FakeVideoPlayerFactory();
        var autoPause = new FakeAutoPauseService();
        IReadOnlyList<MonitorInfo> monitors = new[] { Monitor1, Monitor2 };

        using var manager = new MonitorManager(
            configService,
            desktopHost,
            playerFactory,
            autoPause,
            () => monitors,
            _ => true);

        manager.AssignVideo(Monitor1.DeviceName, @"C:\Videos\one.mp4");
        manager.AssignVideo(Monitor2.DeviceName, @"C:\Videos\two.mp4");

        var player1 = playerFactory.CreatedPlayers[0];
        var player2 = playerFactory.CreatedPlayers[1];

        // Fullscreen app covers only Monitor 1
        autoPause.RaiseStateChanged(
            isSessionLocked: false,
            isDisplayOff: false,
            isOnBattery: false,
            coveredMonitors: new HashSet<string> { Monitor1.DeviceName });

        Assert.True(player1.IsPaused);
        Assert.False(player2.IsPaused);

        // User manually pauses Monitor 2
        manager.SetManualPaused(Monitor2.DeviceName, true);
        Assert.True(player2.IsPaused);

        // Fullscreen app closes (no monitors covered, no global auto-pause triggers)
        autoPause.RaiseStateChanged(
            isSessionLocked: false,
            isDisplayOff: false,
            isOnBattery: false,
            coveredMonitors: new HashSet<string>());

        // Monitor 1 resumes, but manually paused Monitor 2 MUST stay paused
        Assert.False(player1.IsPaused);
        Assert.True(player2.IsPaused);
    }

    [Fact]
    public void ExplorerRestarted_RecreatesActiveHostsAndReloadsVideos()
    {
        var configService = new FakeConfigService();
        var desktopHost = new FakeDesktopHost();
        var playerFactory = new FakeVideoPlayerFactory();
        var autoPause = new FakeAutoPauseService();
        IReadOnlyList<MonitorInfo> monitors = new[] { Monitor1, Monitor2 };

        using var manager = new MonitorManager(
            configService,
            desktopHost,
            playerFactory,
            autoPause,
            () => monitors,
            _ => true);

        manager.AssignVideo(Monitor1.DeviceName, @"C:\Videos\loop.mp4");

        var originalHost = desktopHost.CreatedHosts[0];
        var originalPlayer = playerFactory.CreatedPlayers[0];

        desktopHost.RaiseExplorerRestarted();

        Assert.True(originalPlayer.Disposed);
        Assert.True(originalHost.Disposed);
        Assert.Equal(2, desktopHost.CreatedHosts.Count);
        Assert.Equal(2, playerFactory.CreatedPlayers.Count);
        Assert.False(desktopHost.CreatedHosts[1].Disposed);
        Assert.False(playerFactory.CreatedPlayers[1].Disposed);
        Assert.Equal(@"C:\Videos\loop.mp4", playerFactory.CreatedPlayers[1].LoadedPath);
    }

    private sealed class FakeConfigService : IConfigService
    {
        private AppConfig _config;
        public int SaveCount { get; private set; }

        public FakeConfigService(AppConfig? initial = null)
        {
            _config = initial ?? new AppConfig();
        }

        public AppConfig Load() => _config;

        public void Save(AppConfig config)
        {
            _config = config;
            SaveCount++;
        }

        public bool GetStartWithWindows() => _config.StartWithWindows;

        public void SetStartWithWindows(bool enabled, string exePath)
        {
            _config.StartWithWindows = enabled;
        }
    }

    private sealed class FakeMonitorHostWindow : IMonitorHostWindow
    {
        public FakeMonitorHostWindow(IntPtr handle, MonitorInfo monitor)
        {
            Handle = handle;
            Monitor = monitor;
            Bounds = (monitor.X, monitor.Y, monitor.Width, monitor.Height);
        }

        public IntPtr Handle { get; }
        public MonitorInfo Monitor { get; }
        public (int X, int Y, int Width, int Height) Bounds { get; private set; }
        public bool Disposed { get; private set; }

        public void UpdateBounds(int x, int y, int width, int height)
        {
            Bounds = (x, y, width, height);
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    private sealed class FakeDesktopHost : IDesktopHost
    {
        private nint _nextHandle = 100;
        public List<FakeMonitorHostWindow> CreatedHosts { get; } = new();
        public int RefreshCount { get; private set; }

        public event EventHandler? ExplorerRestarted;

        public IMonitorHostWindow CreateMonitorHost(MonitorInfo monitor)
        {
            var host = new FakeMonitorHostWindow(_nextHandle++, monitor);
            CreatedHosts.Add(host);
            return host;
        }

        public void RefreshDesktopWallpaper()
        {
            RefreshCount++;
        }

        public void RaiseExplorerRestarted()
        {
            ExplorerRestarted?.Invoke(this, EventArgs.Empty);
        }

        public void Dispose()
        {
        }
    }

    private sealed class FakeVideoPlayer : IVideoPlayer
    {
        public FakeVideoPlayer(IntPtr windowHandle)
        {
            WindowHandle = windowHandle;
        }

        public IntPtr WindowHandle { get; }
        public string? LoadedPath { get; private set; }
        public bool IsPaused { get; private set; }
        public bool IsMuted { get; private set; } = true;
        public int Volume { get; private set; } = 50;
        public ScaleMode ScaleMode { get; private set; } = ScaleMode.Fill;
        public bool Disposed { get; private set; }

        public void Load(string filePath) => LoadedPath = filePath;
        public void SetPaused(bool paused) => IsPaused = paused;
        public void SetMuted(bool muted) => IsMuted = muted;
        public void SetVolume(int volume) => Volume = volume;
        public void SetScaleMode(ScaleMode mode) => ScaleMode = mode;
        public void Dispose() => Disposed = true;
    }

    private sealed class FakeVideoPlayerFactory : IVideoPlayerFactory
    {
        public List<FakeVideoPlayer> CreatedPlayers { get; } = new();

        public IVideoPlayer Create(IntPtr windowHandle)
        {
            var player = new FakeVideoPlayer(windowHandle);
            CreatedPlayers.Add(player);
            return player;
        }
    }

    private sealed class FakeAutoPauseService : IAutoPauseService
    {
        public AutoPauseConfig? LastConfig { get; private set; }
        public event EventHandler<AutoPauseChangedEventArgs>? StateChanged;

        public void Start() { }
        public void Stop() { }
        public void UpdateConfig(AutoPauseConfig config) => LastConfig = config;

        public void RaiseStateChanged(
            bool isSessionLocked,
            bool isDisplayOff,
            bool isOnBattery,
            IReadOnlySet<string> coveredMonitors)
        {
            StateChanged?.Invoke(
                this,
                new AutoPauseChangedEventArgs(isSessionLocked, isDisplayOff, isOnBattery, coveredMonitors));
        }

        public void Dispose() { }
    }
}
