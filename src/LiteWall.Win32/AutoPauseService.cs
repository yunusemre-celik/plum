using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using LiteWall.Core.Interfaces;
using LiteWall.Core.Models;
using LiteWall.Core.Services;
using Microsoft.Win32;

namespace LiteWall.Win32;

public sealed class AutoPauseService : IAutoPauseService
{
    private const int PollIntervalMs = 750;
    private const int DWMWA_CLOAKED = 14;
    private const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
    private const uint MONITORINFOF_PRIMARY = 0x00000001;
    private const uint DEVICE_NOTIFY_WINDOW_HANDLE = 0x00000000;
    private const int WM_POWERBROADCAST = 0x0218;
    private const int PBT_POWERSETTINGCHANGE = 0x8013;

    private static readonly Guid GUID_CONSOLE_DISPLAY_STATE = new("6fe69556-704a-47a0-8f24-c28d936fda47");

    private static readonly HashSet<string> IgnoredShellClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman",
        "WorkerW",
        "Shell_TrayWnd",
        "Shell_SecondaryTrayWnd"
    };

    private readonly uint _currentProcessId = (uint)Environment.ProcessId;
    private AutoPauseConfig _config;
    private System.Windows.Forms.Timer? _pollTimer;
    private PowerBroadcastWindow? _powerWindow;
    private IntPtr _powerNotifyHandle = IntPtr.Zero;

    private bool _running;
    private bool _disposed;

    private bool _isSessionLocked;
    private bool _isDisplayOff;
    private bool _isOnBattery;
    private HashSet<string> _coveredMonitors = new(StringComparer.OrdinalIgnoreCase);

    private bool _hasEmittedState;
    private bool _lastIsSessionLocked;
    private bool _lastIsDisplayOff;
    private bool _lastIsOnBattery;
    private HashSet<string> _lastCoveredMonitors = new(StringComparer.OrdinalIgnoreCase);

    public AutoPauseService(AutoPauseConfig? initialConfig = null)
    {
        _config = initialConfig ?? new AutoPauseConfig();
    }

    public event EventHandler<AutoPauseChangedEventArgs>? StateChanged;

    public void Start()
    {
        if (_disposed || _running)
        {
            return;
        }

        _running = true;
        _isOnBattery = CheckIsOnBattery();

        SystemEvents.SessionSwitch += OnSessionSwitch;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;

        _powerWindow = new PowerBroadcastWindow(OnDisplayStateChanged);
        Guid displayGuid = GUID_CONSOLE_DISPLAY_STATE;
        _powerNotifyHandle = RegisterPowerSettingNotification(
            _powerWindow.Handle,
            ref displayGuid,
            DEVICE_NOTIFY_WINDOW_HANDLE);

        _pollTimer = new System.Windows.Forms.Timer
        {
            Interval = PollIntervalMs
        };
        _pollTimer.Tick += OnPollTimerTick;
        _pollTimer.Start();

        PollAndNotify();
    }

    public void Stop()
    {
        if (!_running)
        {
            return;
        }

        _running = false;

        if (_pollTimer is not null)
        {
            _pollTimer.Stop();
            _pollTimer.Tick -= OnPollTimerTick;
            _pollTimer.Dispose();
            _pollTimer = null;
        }

        SystemEvents.SessionSwitch -= OnSessionSwitch;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;

        if (_powerNotifyHandle != IntPtr.Zero)
        {
            UnregisterPowerSettingNotification(_powerNotifyHandle);
            _powerNotifyHandle = IntPtr.Zero;
        }

        if (_powerWindow is not null)
        {
            _powerWindow.Dispose();
            _powerWindow = null;
        }
    }

    public void UpdateConfig(AutoPauseConfig config)
    {
        _config = config ?? new AutoPauseConfig();

        if (_running && !_disposed)
        {
            PollAndNotify();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }

    private void OnPollTimerTick(object? sender, EventArgs e)
    {
        if (!_running || _disposed)
        {
            return;
        }

        PollAndNotify();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (!_running || _disposed)
        {
            return;
        }

        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            _isSessionLocked = true;
            EmitIfChanged();
        }
        else if (e.Reason == SessionSwitchReason.SessionUnlock)
        {
            _isSessionLocked = false;
            EmitIfChanged();
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (!_running || _disposed)
        {
            return;
        }

        switch (e.Mode)
        {
            case PowerModes.Suspend:
                _isDisplayOff = true;
                EmitIfChanged();
                break;
            case PowerModes.Resume:
                _isDisplayOff = false;
                _isOnBattery = CheckIsOnBattery();
                EmitIfChanged();
                break;
            case PowerModes.StatusChange:
                _isOnBattery = CheckIsOnBattery();
                EmitIfChanged();
                break;
        }
    }

    private void OnDisplayStateChanged(int displayState)
    {
        if (!_running || _disposed)
        {
            return;
        }

        // 0 = Display Off, 1 = Display On, 2 = Dimmed
        _isDisplayOff = displayState == 0;
        EmitIfChanged();
    }

    private void PollAndNotify()
    {
        _isOnBattery = CheckIsOnBattery();

        if (_config.Enabled && _config.PauseOnFullscreenOrMaximized)
        {
            _coveredMonitors = ScanCoveredMonitors();
        }
        else
        {
            _coveredMonitors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        }

        EmitIfChanged();
    }

    private void EmitIfChanged()
    {
        bool changed = !_hasEmittedState ||
                       _isSessionLocked != _lastIsSessionLocked ||
                       _isDisplayOff != _lastIsDisplayOff ||
                       _isOnBattery != _lastIsOnBattery ||
                       !_coveredMonitors.SetEquals(_lastCoveredMonitors);

        if (!changed)
        {
            return;
        }

        _hasEmittedState = true;
        _lastIsSessionLocked = _isSessionLocked;
        _lastIsDisplayOff = _isDisplayOff;
        _lastIsOnBattery = _isOnBattery;
        _lastCoveredMonitors = new HashSet<string>(_coveredMonitors, StringComparer.OrdinalIgnoreCase);

        var snapshot = new HashSet<string>(_coveredMonitors, StringComparer.OrdinalIgnoreCase);
        StateChanged?.Invoke(this, new AutoPauseChangedEventArgs(
            _isSessionLocked,
            _isDisplayOff,
            _isOnBattery,
            snapshot));
    }

    private HashSet<string> ScanCoveredMonitors()
    {
        var covered = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var classNameBuffer = new StringBuilder(256);

        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || IsIconic(hwnd))
            {
                return true;
            }

            if (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            {
                return true;
            }

            GetWindowThreadProcessId(hwnd, out uint pid);
            if (pid == _currentProcessId)
            {
                return true;
            }

            classNameBuffer.Clear();
            int classLen = GetClassName(hwnd, classNameBuffer, classNameBuffer.Capacity);
            if (classLen > 0 && IgnoredShellClasses.Contains(classNameBuffer.ToString()))
            {
                return true;
            }

            if (!GetWindowRect(hwnd, out RECT winRect))
            {
                return true;
            }

            if (winRect.Right <= winRect.Left || winRect.Bottom <= winRect.Top)
            {
                return true;
            }

            IntPtr hMonitor = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (hMonitor == IntPtr.Zero)
            {
                return true;
            }

            var monInfo = new MONITORINFOEX
            {
                cbSize = Marshal.SizeOf<MONITORINFOEX>(),
                szDevice = string.Empty
            };

            if (!GetMonitorInfo(hMonitor, ref monInfo) || string.IsNullOrEmpty(monInfo.szDevice))
            {
                return true;
            }

            if (covered.Contains(monInfo.szDevice))
            {
                return true;
            }

            var monitor = new MonitorInfo(
                DeviceName: monInfo.szDevice,
                FriendlyName: monInfo.szDevice,
                X: monInfo.rcMonitor.Left,
                Y: monInfo.rcMonitor.Top,
                Width: monInfo.rcMonitor.Right - monInfo.rcMonitor.Left,
                Height: monInfo.rcMonitor.Bottom - monInfo.rcMonitor.Top,
                IsPrimary: (monInfo.dwFlags & MONITORINFOF_PRIMARY) != 0);

            bool isMaximized = IsZoomed(hwnd);
            if (AutoPauseEvaluator.IsMonitorCoveredByWindow(
                monitor,
                winRect.Left,
                winRect.Top,
                winRect.Right,
                winRect.Bottom,
                isMaximized))
            {
                covered.Add(monInfo.szDevice);
            }

            return true;
        }, IntPtr.Zero);

        return covered;
    }

    private static bool CheckIsOnBattery()
    {
        return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
    }

    private sealed class PowerBroadcastWindow : NativeWindow, IDisposable
    {
        private readonly Action<int> _onDisplayStateChanged;
        private bool _disposed;

        public PowerBroadcastWindow(Action<int> onDisplayStateChanged)
        {
            _onDisplayStateChanged = onDisplayStateChanged;
            CreateHandle(new CreateParams
            {
                Caption = "LiteWall_AutoPausePowerSink"
            });
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_POWERBROADCAST && m.WParam.ToInt64() == PBT_POWERSETTINGCHANGE && m.LParam != IntPtr.Zero)
            {
                var setting = Marshal.PtrToStructure<POWERBROADCAST_SETTING>(m.LParam);
                if (setting.PowerSetting == GUID_CONSOLE_DISPLAY_STATE && setting.DataLength >= 1)
                {
                    int displayState = setting.DataLength >= sizeof(int)
                        ? Marshal.ReadInt32(m.LParam, Marshal.OffsetOf<POWERBROADCAST_SETTING>(nameof(POWERBROADCAST_SETTING.Data)).ToInt32())
                        : setting.Data;
                    _onDisplayStateChanged(displayState);
                }
            }

            base.WndProc(ref m);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (Handle != IntPtr.Zero)
            {
                DestroyHandle();
            }
        }
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POWERBROADCAST_SETTING
    {
        public Guid PowerSetting;
        public int DataLength;
        public byte Data;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool IsZoomed(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetClassName(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint dwFlags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX lpmi);

    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int dwAttribute, out int pvAttribute, int cbAttribute);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr RegisterPowerSettingNotification(IntPtr hRecipient, ref Guid powerSettingGuid, uint flags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterPowerSettingNotification(IntPtr handle);
}
