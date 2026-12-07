using LiteWall.Core.Interfaces;
using LiteWall.Core.Models;

namespace LiteWall.Core.Services;

public sealed class MonitorManager : IDisposable
{
    private sealed class ActiveMonitorSession : IDisposable
    {
        public ActiveMonitorSession(IMonitorHostWindow host, IVideoPlayer player)
        {
            Host = host;
            Player = player;
        }

        public IMonitorHostWindow Host { get; }
        public IVideoPlayer Player { get; }

        public void Dispose()
        {
            try
            {
                Player.Dispose();
            }
            finally
            {
                Host.Dispose();
            }
        }
    }

    private readonly IConfigService _configService;
    private readonly IDesktopHost _desktopHost;
    private readonly IVideoPlayerFactory _playerFactory;
    private readonly IAutoPauseService _autoPauseService;
    private readonly Func<IReadOnlyList<MonitorInfo>> _monitorProvider;
    private readonly Func<string, bool> _fileExists;
    private readonly object _sync = new();
    private readonly Dictionary<string, ActiveMonitorSession> _sessions = new(StringComparer.OrdinalIgnoreCase);

    private bool _isSessionLocked;
    private bool _isDisplayOff;
    private bool _isOnBattery;
    private IReadOnlySet<string> _coveredMonitors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    public MonitorManager(
        IConfigService configService,
        IDesktopHost desktopHost,
        IVideoPlayerFactory playerFactory,
        IAutoPauseService autoPauseService,
        Func<IReadOnlyList<MonitorInfo>> monitorProvider,
        Func<string, bool>? fileExists = null)
    {
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
        _desktopHost = desktopHost ?? throw new ArgumentNullException(nameof(desktopHost));
        _playerFactory = playerFactory ?? throw new ArgumentNullException(nameof(playerFactory));
        _autoPauseService = autoPauseService ?? throw new ArgumentNullException(nameof(autoPauseService));
        _monitorProvider = monitorProvider ?? throw new ArgumentNullException(nameof(monitorProvider));
        _fileExists = fileExists ?? File.Exists;

        Config = _configService.Load() ?? new AppConfig();
        Config.AutoPause ??= new AutoPauseConfig();
        Config.Monitors ??= new Dictionary<string, MonitorAssignment>();

        _autoPauseService.UpdateConfig(Config.AutoPause);

        _desktopHost.ExplorerRestarted += OnExplorerRestarted;
        _autoPauseService.StateChanged += OnAutoPauseStateChanged;
    }

    public AppConfig Config { get; }

    public IReadOnlyList<MonitorInfo> GetMonitors()
    {
        return _monitorProvider() ?? Array.Empty<MonitorInfo>();
    }

    public MonitorAssignment GetAssignment(string deviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);

        lock (_sync)
        {
            if (TryGetAssignment(deviceName, out var assignment))
            {
                return assignment;
            }

            return new MonitorAssignment { DeviceName = deviceName };
        }
    }

    public void ApplySavedAssignments()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            var monitors = GetMonitors();
            var connectedNames = new HashSet<string>(
                monitors.Select(m => m.DeviceName),
                StringComparer.OrdinalIgnoreCase);

            // Tear down any sessions for disconnected monitors.
            var disconnected = _sessions.Keys
                .Where(k => !connectedNames.Contains(k))
                .ToList();
            foreach (var deviceName in disconnected)
            {
                TearDownSession(deviceName);
            }

            foreach (var monitor in monitors)
            {
                if (!TryGetAssignment(monitor.DeviceName, out var assignment) ||
                    !assignment.Enabled ||
                    string.IsNullOrWhiteSpace(assignment.VideoPath) ||
                    !_fileExists(assignment.VideoPath))
                {
                    TearDownSession(monitor.DeviceName);
                    continue;
                }

                StartOrUpdateSession(monitor, assignment);
            }
        }
    }

    public void AssignVideo(string deviceName, string videoPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);
        ArgumentException.ThrowIfNullOrWhiteSpace(videoPath);

        lock (_sync)
        {
            if (_disposed || !_fileExists(videoPath))
            {
                return;
            }

            var assignment = GetOrCreateAssignment(deviceName);
            assignment.DeviceName = deviceName;
            assignment.VideoPath = videoPath;
            assignment.Enabled = true;

            var monitor = GetMonitors().FirstOrDefault(
                m => string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));

            if (monitor is not null)
            {
                StartOrUpdateSession(monitor, assignment);
            }

            _configService.Save(Config);
        }
    }

    public void DisableMonitor(string deviceName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            var assignment = GetOrCreateAssignment(deviceName);
            assignment.Enabled = false;

            TearDownSession(deviceName);
            _desktopHost.RefreshDesktopWallpaper();
            _configService.Save(Config);
        }
    }

    public void SetManualPaused(string deviceName, bool paused)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            var assignment = GetOrCreateAssignment(deviceName);
            assignment.ManuallyPaused = paused;

            if (_sessions.TryGetValue(deviceName, out var session))
            {
                session.Player.SetPaused(ShouldPause(deviceName, assignment.ManuallyPaused));
            }

            _configService.Save(Config);
        }
    }

    public void SetMuted(string deviceName, bool muted)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            var assignment = GetOrCreateAssignment(deviceName);
            assignment.Muted = muted;

            if (_sessions.TryGetValue(deviceName, out var session))
            {
                session.Player.SetMuted(muted);
            }

            _configService.Save(Config);
        }
    }

    public void SetVolume(string deviceName, int volume)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);

        var clamped = Math.Clamp(volume, 0, 100);

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            var assignment = GetOrCreateAssignment(deviceName);
            assignment.Volume = clamped;

            if (_sessions.TryGetValue(deviceName, out var session))
            {
                session.Player.SetVolume(clamped);
            }

            _configService.Save(Config);
        }
    }

    public void SetScaleMode(string deviceName, ScaleMode mode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(deviceName);

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            var assignment = GetOrCreateAssignment(deviceName);
            assignment.ScaleMode = mode;

            if (_sessions.TryGetValue(deviceName, out var session))
            {
                session.Player.SetScaleMode(mode);
            }

            _configService.Save(Config);
        }
    }

    public void SetAllManualPaused(bool paused)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            var allDeviceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var monitor in GetMonitors())
            {
                allDeviceNames.Add(monitor.DeviceName);
            }
            foreach (var key in Config.Monitors.Keys)
            {
                allDeviceNames.Add(key);
            }
            foreach (var key in _sessions.Keys)
            {
                allDeviceNames.Add(key);
            }

            foreach (var deviceName in allDeviceNames)
            {
                var assignment = GetOrCreateAssignment(deviceName);
                assignment.ManuallyPaused = paused;

                if (_sessions.TryGetValue(deviceName, out var session))
                {
                    session.Player.SetPaused(ShouldPause(deviceName, paused));
                }
            }

            _configService.Save(Config);
        }
    }

    public void UpdateAutoPauseConfig(AutoPauseConfig autoPauseConfig)
    {
        ArgumentNullException.ThrowIfNull(autoPauseConfig);

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            Config.AutoPause = autoPauseConfig;
            _autoPauseService.UpdateConfig(autoPauseConfig);
            ReevaluateAllPauseStates();
            _configService.Save(Config);
        }
    }

    public void HandleDisplaySettingsChanged()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            var monitors = GetMonitors();
            var monitorMap = new Dictionary<string, MonitorInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var monitor in monitors)
            {
                monitorMap[monitor.DeviceName] = monitor;
            }

            var removedAny = false;
            var disconnected = _sessions.Keys
                .Where(k => !monitorMap.ContainsKey(k))
                .ToList();
            foreach (var deviceName in disconnected)
            {
                if (TearDownSession(deviceName))
                {
                    removedAny = true;
                }
            }

            foreach (var monitor in monitors)
            {
                if (_sessions.TryGetValue(monitor.DeviceName, out var session))
                {
                    session.Host.UpdateBounds(monitor.X, monitor.Y, monitor.Width, monitor.Height);
                }
                else if (TryGetAssignment(monitor.DeviceName, out var assignment) &&
                         assignment.Enabled &&
                         !string.IsNullOrWhiteSpace(assignment.VideoPath) &&
                         _fileExists(assignment.VideoPath))
                {
                    StartOrUpdateSession(monitor, assignment);
                }
            }

            if (removedAny)
            {
                _desktopHost.RefreshDesktopWallpaper();
            }
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            _desktopHost.ExplorerRestarted -= OnExplorerRestarted;
            _autoPauseService.StateChanged -= OnAutoPauseStateChanged;

            TearDownAllSessions();
            _desktopHost.RefreshDesktopWallpaper();
        }
    }

    private void OnExplorerRestarted(object? sender, EventArgs e)
    {
        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            TearDownAllSessions();
            ApplySavedAssignments();
        }
    }

    private void OnAutoPauseStateChanged(object? sender, AutoPauseChangedEventArgs e)
    {
        if (e is null)
        {
            return;
        }

        lock (_sync)
        {
            if (_disposed)
            {
                return;
            }

            _isSessionLocked = e.IsSessionLocked;
            _isDisplayOff = e.IsDisplayOff;
            _isOnBattery = e.IsOnBattery;
            _coveredMonitors = e.CoveredMonitors ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            ReevaluateAllPauseStates();
        }
    }

    private void ReevaluateAllPauseStates()
    {
        foreach (var (deviceName, session) in _sessions)
        {
            var manuallyPaused = TryGetAssignment(deviceName, out var assignment) && assignment.ManuallyPaused;
            session.Player.SetPaused(ShouldPause(deviceName, manuallyPaused));
        }
    }

    private bool ShouldPause(string deviceName, bool manuallyPaused)
    {
        // Manual pause always takes precedence over auto-pause resume.
        if (manuallyPaused)
        {
            return true;
        }

        var autoPause = Config.AutoPause;
        if (autoPause is null || !autoPause.Enabled)
        {
            return false;
        }

        if (autoPause.PauseOnLockOrDisplayOff && (_isSessionLocked || _isDisplayOff))
        {
            return true;
        }

        if (autoPause.PauseOnBattery && _isOnBattery)
        {
            return true;
        }

        if (autoPause.PauseOnFullscreenOrMaximized && IsMonitorCovered(deviceName))
        {
            return true;
        }

        return false;
    }

    private bool IsMonitorCovered(string deviceName)
    {
        if (_coveredMonitors.Count == 0)
        {
            return false;
        }

        if (_coveredMonitors.Contains(deviceName))
        {
            return true;
        }

        foreach (var covered in _coveredMonitors)
        {
            if (string.Equals(covered, deviceName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private void StartOrUpdateSession(MonitorInfo monitor, MonitorAssignment assignment)
    {
        var videoPath = assignment.VideoPath!;

        if (_sessions.TryGetValue(monitor.DeviceName, out var existing))
        {
            existing.Host.UpdateBounds(monitor.X, monitor.Y, monitor.Width, monitor.Height);
            ConfigureAndLoadPlayer(existing.Player, monitor.DeviceName, videoPath, assignment);
            return;
        }

        var host = _desktopHost.CreateMonitorHost(monitor);
        IVideoPlayer player;
        try
        {
            player = _playerFactory.Create(host.Handle);
        }
        catch
        {
            host.Dispose();
            throw;
        }

        try
        {
            ConfigureAndLoadPlayer(player, monitor.DeviceName, videoPath, assignment);
        }
        catch
        {
            player.Dispose();
            host.Dispose();
            throw;
        }

        _sessions[monitor.DeviceName] = new ActiveMonitorSession(host, player);
    }

    private void ConfigureAndLoadPlayer(
        IVideoPlayer player,
        string deviceName,
        string videoPath,
        MonitorAssignment assignment)
    {
        player.SetMuted(assignment.Muted);
        player.SetVolume(Math.Clamp(assignment.Volume, 0, 100));
        player.SetScaleMode(assignment.ScaleMode);
        player.Load(videoPath);
        player.SetPaused(ShouldPause(deviceName, assignment.ManuallyPaused));
    }

    private bool TearDownSession(string deviceName)
    {
        if (!_sessions.Remove(deviceName, out var session))
        {
            return false;
        }

        session.Dispose();
        return true;
    }

    private void TearDownAllSessions()
    {
        foreach (var session in _sessions.Values)
        {
            session.Dispose();
        }

        _sessions.Clear();
    }

    private bool TryGetAssignment(string deviceName, out MonitorAssignment assignment)
    {
        if (Config.Monitors.TryGetValue(deviceName, out assignment!))
        {
            return true;
        }

        foreach (var (key, value) in Config.Monitors)
        {
            if (string.Equals(key, deviceName, StringComparison.OrdinalIgnoreCase))
            {
                assignment = value;
                return true;
            }
        }

        assignment = null!;
        return false;
    }

    private MonitorAssignment GetOrCreateAssignment(string deviceName)
    {
        if (TryGetAssignment(deviceName, out var existing))
        {
            return existing;
        }

        var created = new MonitorAssignment { DeviceName = deviceName };
        Config.Monitors[deviceName] = created;
        return created;
    }
}
