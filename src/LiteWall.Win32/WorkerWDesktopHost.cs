using System.Windows.Forms;
using LiteWall.Core.Interfaces;
using LiteWall.Core.Models;

namespace LiteWall.Win32;

public sealed class WorkerWDesktopHost : IDesktopHost
{
    private readonly object _syncRoot = new();
    private readonly List<MonitorHostWindow> _hostWindows = new();
    private readonly TaskbarCreatedListenerWindow _taskbarListener;
    private bool _disposed;

    public WorkerWDesktopHost()
    {
        _taskbarListener = new TaskbarCreatedListenerWindow(OnTaskbarCreated);
    }

    public event EventHandler? ExplorerRestarted;

    public IMonitorHostWindow CreateMonitorHost(MonitorInfo monitor)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(monitor);

        var (parentHandle, insertAfterHandle) = ResolveDesktopTarget();

        int parentOriginX = 0;
        int parentOriginY = 0;
        if (NativeMethods.GetWindowRect(parentHandle, out var parentRect))
        {
            parentOriginX = parentRect.Left;
            parentOriginY = parentRect.Top;
        }

        var (x, y, width, height) = DesktopCoordinateMapper.ToClientBounds(monitor, parentOriginX, parentOriginY);

        var hostWindow = new MonitorHostWindow(
            parentHandle,
            insertAfterHandle,
            x,
            y,
            width,
            height,
            UntrackHostWindow);

        lock (_syncRoot)
        {
            if (_disposed)
            {
                hostWindow.Dispose();
                throw new ObjectDisposedException(nameof(WorkerWDesktopHost));
            }

            _hostWindows.Add(hostWindow);
        }

        return hostWindow;
    }

    public void RefreshDesktopWallpaper()
    {
        NativeMethods.SystemParametersInfo(
            NativeMethods.SPI_SETDESKWALLPAPER,
            0,
            null,
            NativeMethods.SPIF_SENDCHANGE);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _taskbarListener.Dispose();
        DestroyAllHostWindows();
        RefreshDesktopWallpaper();
    }

    private static (IntPtr ParentHandle, IntPtr InsertAfterHandle) ResolveDesktopTarget()
    {
        IntPtr progman = NativeMethods.FindWindow("Progman", null);
        if (progman == IntPtr.Zero)
        {
            throw new InvalidOperationException("Unable to locate the Windows desktop Progman window.");
        }

        // Ask Explorer to spawn/ensure the WorkerW desktop layer.
        NativeMethods.SendMessageTimeout(
            progman,
            NativeMethods.WM_SPAWN_WORKER,
            new UIntPtr(0x000D),
            new IntPtr(0x0001),
            NativeMethods.SMTO_NORMAL,
            1000,
            out _);

        // Windows 11 24H2/25H2+ (Build 26300 raised desktop):
        // SHELLDLL_DefView is a direct child of Progman, with a sibling WorkerW under Progman.
        // Parenting directly under Progman and positioning immediately behind SHELLDLL_DefView
        // keeps desktop icons visible and clickable while avoiding layered WorkerW clipping.
        IntPtr progmanDefView = NativeMethods.FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null);
        if (progmanDefView != IntPtr.Zero)
        {
            return (progman, progmanDefView);
        }

        // Classic Windows 10 / Windows 11 (23H2 and earlier):
        // Find the top-level WorkerW hosting SHELLDLL_DefView, then locate the sibling WorkerW behind it.
        IntPtr classicWorkerW = IntPtr.Zero;
        NativeMethods.EnumWindows((topHandle, _) =>
        {
            IntPtr defView = NativeMethods.FindWindowEx(topHandle, IntPtr.Zero, "SHELLDLL_DefView", null);
            if (defView != IntPtr.Zero)
            {
                classicWorkerW = NativeMethods.FindWindowEx(IntPtr.Zero, topHandle, "WorkerW", null);
                return false;
            }

            return true;
        }, IntPtr.Zero);

        if (classicWorkerW != IntPtr.Zero)
        {
            return (classicWorkerW, IntPtr.Zero);
        }

        return (progman, IntPtr.Zero);
    }

    private void DestroyAllHostWindows()
    {
        MonitorHostWindow[] windows;
        lock (_syncRoot)
        {
            if (_hostWindows.Count == 0)
            {
                return;
            }

            windows = _hostWindows.ToArray();
            _hostWindows.Clear();
        }

        foreach (var window in windows)
        {
            window.Dispose();
        }
    }

    private void UntrackHostWindow(MonitorHostWindow window)
    {
        lock (_syncRoot)
        {
            _hostWindows.Remove(window);
        }
    }

    private void OnTaskbarCreated()
    {
        if (!_disposed)
        {
            ExplorerRestarted?.Invoke(this, EventArgs.Empty);
        }
    }

    private sealed class TaskbarCreatedListenerWindow : NativeWindow, IDisposable
    {
        private readonly uint _taskbarCreatedMessage;
        private readonly Action _onTaskbarCreated;
        private bool _disposed;

        public TaskbarCreatedListenerWindow(Action onTaskbarCreated)
        {
            _onTaskbarCreated = onTaskbarCreated;
            _taskbarCreatedMessage = NativeMethods.RegisterWindowMessage("TaskbarCreated");

            // Must be a hidden top-level window (not HWND_MESSAGE) to receive TaskbarCreated broadcasts.
            var createParams = new CreateParams
            {
                Caption = "LiteWall_TaskbarListener",
                X = 0,
                Y = 0,
                Width = 0,
                Height = 0,
                Style = NativeMethods.WS_POPUP,
                ExStyle = NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE,
            };

            CreateHandle(createParams);
        }

        protected override void WndProc(ref Message m)
        {
            if (_taskbarCreatedMessage != 0 && (uint)m.Msg == _taskbarCreatedMessage)
            {
                _onTaskbarCreated();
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
}
