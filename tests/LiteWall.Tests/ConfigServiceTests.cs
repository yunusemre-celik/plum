using LiteWall.Core.Interfaces;
using LiteWall.Core.Models;
using LiteWall.Core.Services;
using Xunit;

namespace LiteWall.Tests;

public sealed class ConfigServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _configPath;

    public ConfigServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "LiteWall_ConfigTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _configPath = Path.Combine(_tempDir, "config.json");
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup failures in temp folder
        }
    }

    [Fact]
    public void Load_WhenFileMissing_ReturnsDefaultConfig()
    {
        var service = new ConfigService(_configPath, new FakeStartupRegistry());

        var config = service.Load();

        Assert.NotNull(config);
        Assert.NotNull(config.AutoPause);
        Assert.True(config.AutoPause.Enabled);
        Assert.NotNull(config.Monitors);
        Assert.Empty(config.Monitors);
        Assert.False(config.StartWithWindows);
    }

    [Fact]
    public void SaveAndLoad_RoundTripsMonitorAssignmentsAtomically()
    {
        var service = new ConfigService(_configPath, new FakeStartupRegistry());
        var original = new AppConfig
        {
            LibraryFolder = @"C:\Videos\Wallpapers",
            StartWithWindows = true,
            AutoPause = new AutoPauseConfig
            {
                Enabled = true,
                PauseOnFullscreenOrMaximized = true,
                PauseOnBattery = false,
                PauseOnLockOrDisplayOff = true
            },
            Monitors = new Dictionary<string, MonitorAssignment>
            {
                [@"\\.\DISPLAY1"] = new MonitorAssignment
                {
                    DeviceName = @"\\.\DISPLAY1",
                    VideoPath = @"C:\Videos\Wallpapers\space.mp4",
                    Enabled = true,
                    Muted = false,
                    Volume = 75,
                    ScaleMode = ScaleMode.Fill,
                    ManuallyPaused = false
                },
                [@"\\.\DISPLAY2"] = new MonitorAssignment
                {
                    DeviceName = @"\\.\DISPLAY2",
                    VideoPath = @"C:\Videos\Wallpapers\ocean.mkv",
                    Enabled = true,
                    Muted = true,
                    Volume = 30,
                    ScaleMode = ScaleMode.Fit,
                    ManuallyPaused = true
                }
            }
        };

        service.Save(original);

        Assert.True(File.Exists(_configPath));
        Assert.False(File.Exists(_configPath + ".tmp"));

        var loaded = service.Load();

        Assert.Equal(original.LibraryFolder, loaded.LibraryFolder);
        Assert.Equal(original.StartWithWindows, loaded.StartWithWindows);
        Assert.Equal(original.AutoPause.Enabled, loaded.AutoPause.Enabled);
        Assert.Equal(original.AutoPause.PauseOnFullscreenOrMaximized, loaded.AutoPause.PauseOnFullscreenOrMaximized);
        Assert.Equal(original.AutoPause.PauseOnBattery, loaded.AutoPause.PauseOnBattery);
        Assert.Equal(original.AutoPause.PauseOnLockOrDisplayOff, loaded.AutoPause.PauseOnLockOrDisplayOff);
        Assert.Equal(2, loaded.Monitors.Count);

        var m1 = loaded.Monitors[@"\\.\DISPLAY1"];
        Assert.Equal(@"\\.\DISPLAY1", m1.DeviceName);
        Assert.Equal(@"C:\Videos\Wallpapers\space.mp4", m1.VideoPath);
        Assert.True(m1.Enabled);
        Assert.False(m1.Muted);
        Assert.Equal(75, m1.Volume);
        Assert.Equal(ScaleMode.Fill, m1.ScaleMode);
        Assert.False(m1.ManuallyPaused);

        var m2 = loaded.Monitors[@"\\.\DISPLAY2"];
        Assert.Equal(@"\\.\DISPLAY2", m2.DeviceName);
        Assert.Equal(@"C:\Videos\Wallpapers\ocean.mkv", m2.VideoPath);
        Assert.True(m2.Enabled);
        Assert.True(m2.Muted);
        Assert.Equal(30, m2.Volume);
        Assert.Equal(ScaleMode.Fit, m2.ScaleMode);
        Assert.True(m2.ManuallyPaused);
    }

    [Fact]
    public void Load_WhenJsonCorrupted_ReturnsDefaultConfigWithoutThrowing()
    {
        File.WriteAllText(_configPath, "{ broken json");
        var service = new ConfigService(_configPath, new FakeStartupRegistry());

        var config = service.Load();

        Assert.NotNull(config);
        Assert.NotNull(config.AutoPause);
        Assert.True(config.AutoPause.Enabled);
        Assert.NotNull(config.Monitors);
        Assert.Empty(config.Monitors);
        Assert.False(config.StartWithWindows);
    }

    [Fact]
    public void SetStartWithWindows_DelegatesToRegistryAbstraction()
    {
        var registry = new FakeStartupRegistry();
        var service = new ConfigService(_configPath, registry);

        Assert.False(service.GetStartWithWindows());

        service.SetStartWithWindows(true, @"C:\Program Files\LiteWall\LiteWall.App.exe");

        Assert.True(service.GetStartWithWindows());
        Assert.True(registry.Entries.ContainsKey("LiteWall"));
        Assert.Equal(@"C:\Program Files\LiteWall\LiteWall.App.exe", registry.Entries["LiteWall"]);

        service.SetStartWithWindows(false, @"C:\Program Files\LiteWall\LiteWall.App.exe");

        Assert.False(service.GetStartWithWindows());
        Assert.False(registry.Entries.ContainsKey("LiteWall"));
    }

    private sealed class FakeStartupRegistry : IStartupRegistry
    {
        public Dictionary<string, string> Entries { get; } = new(StringComparer.OrdinalIgnoreCase);

        public bool IsEnabled(string appName) => Entries.ContainsKey(appName);

        public void SetEnabled(string appName, bool enabled, string exePath)
        {
            if (enabled)
            {
                Entries[appName] = exePath;
            }
            else
            {
                Entries.Remove(appName);
            }
        }
    }
}
