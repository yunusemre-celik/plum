using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Plum.App.UI;
using Plum.Core.Models;
using Plum.Core.Services;
using Plum.Win32;
using Microsoft.Win32;

namespace Plum.App;

internal sealed class TrayApplicationContext : ApplicationContext
{
    private readonly EventWaitHandle _showLibraryEvent;
    private readonly ManualResetEvent _exitWaitHandle = new(false);
    private readonly SynchronizationContext _uiSyncContext;

    private readonly ConfigService _configService;
    private readonly LibraryService _libraryService;
    private readonly WorkerWDesktopHost _desktopHost;
    private readonly LibMpvPlayerFactory _playerFactory;
    private readonly AutoPauseService _autoPauseService;
    private readonly MonitorManager _monitorManager;

    private readonly Icon _trayIcon;
    private readonly ContextMenuStrip _contextMenu;
    private readonly ToolStripMenuItem _openLibraryItem;
    private readonly ToolStripMenuItem _pauseAllItem;
    private readonly ToolStripMenuItem _autoPauseItem;
    private readonly ToolStripMenuItem _startWithWindowsItem;
    private readonly ToolStripMenuItem _exitItem;
    private readonly NotifyIcon _notifyIcon;

    private readonly Thread _signalListenerThread;

    private LibraryForm? _libraryForm;
    private bool _allManuallyPaused;
    private bool _disposed;

    public TrayApplicationContext(EventWaitHandle showLibraryEvent)
    {
        _showLibraryEvent = showLibraryEvent ?? throw new ArgumentNullException(nameof(showLibraryEvent));

        _uiSyncContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(_uiSyncContext);

        _configService = new ConfigService();
        _libraryService = new LibraryService();
        _desktopHost = new WorkerWDesktopHost();
        _playerFactory = new LibMpvPlayerFactory();
        _autoPauseService = new AutoPauseService();
        _monitorManager = new MonitorManager(
            _configService,
            _desktopHost,
            _playerFactory,
            _autoPauseService,
            GetConnectedMonitors);

        _trayIcon = CreateAppIcon();

        _contextMenu = new ContextMenuStrip
        {
            Renderer = DarkTheme.CreateMenuRenderer(),
            ShowImageMargin = true
        };
        _contextMenu.Opening += OnContextMenuOpening;

        _openLibraryItem = new ToolStripMenuItem("Kütüphaneyi Aç")
        {
            Font = new Font("Segoe UI", 9f, FontStyle.Bold)
        };
        _openLibraryItem.Click += (_, _) => OpenLibrary();

        _pauseAllItem = new ToolStripMenuItem("Tümünü Duraklat");
        _pauseAllItem.Click += OnTogglePauseAllClick;

        _autoPauseItem = new ToolStripMenuItem("Akıllı Duraklatma")
        {
            CheckOnClick = true,
            Checked = _monitorManager.Config.AutoPause.Enabled
        };
        _autoPauseItem.Click += OnToggleAutoPauseClick;

        _startWithWindowsItem = new ToolStripMenuItem("Windows ile Başlat")
        {
            CheckOnClick = true,
            Checked = _configService.GetStartWithWindows()
        };
        _startWithWindowsItem.Click += OnToggleStartWithWindowsClick;

        var createShortcutItem = new ToolStripMenuItem("Masaüstüne Kısayol Oluştur");
        createShortcutItem.Click += (_, _) =>
        {
            if (DesktopShortcutHelper.TryCreateDesktopShortcut())
            {
                _notifyIcon.ShowBalloonTip(2500, "Plum", "Masaüstüne Plum kısayolu oluşturuldu.", ToolTipIcon.Info);
            }
        };

        _exitItem = new ToolStripMenuItem("Çıkış");
        _exitItem.Click += (_, _) => ExitApplication();

        _contextMenu.Items.AddRange(new ToolStripItem[]
        {
            _openLibraryItem,
            new ToolStripSeparator(),
            _pauseAllItem,
            _autoPauseItem,
            _startWithWindowsItem,
            createShortcutItem,
            new ToolStripSeparator(),
            _exitItem
        });

        _notifyIcon = new NotifyIcon
        {
            Icon = _trayIcon,
            Text = "Plum",
            ContextMenuStrip = _contextMenu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => OpenLibrary();

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        _signalListenerThread = new Thread(ListenForShowLibrarySignal)
        {
            IsBackground = true,
            Name = "Plum_ShowLibraryListener"
        };
        _signalListenerThread.Start();

        try
        {
            _monitorManager.ApplySavedAssignments();
        }
        catch (Exception ex)
        {
            _notifyIcon.ShowBalloonTip(
                4000,
                "Plum",
                $"Kayıtlı duvar kağıdı başlatılamadı: {ex.Message}",
                ToolTipIcon.Warning);
        }

        _autoPauseService.Start();

        // On first launch (before config exists), create a Desktop shortcut with the Plum icon automatically.
        if (!File.Exists(ConfigService.GetDefaultConfigPath()) && !File.Exists(DesktopShortcutHelper.GetDesktopShortcutPath()))
        {
            DesktopShortcutHelper.TryCreateDesktopShortcut();
        }
    }

    public static Icon CreateAppIcon()
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
            {
                Icon? associated = Icon.ExtractAssociatedIcon(exePath);
                if (associated is not null)
                {
                    return associated;
                }
            }
        }
        catch
        {
            // Fall back to vector icon below.
        }

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            // Rounded dark tile
            using (var bgPath = CreateRoundedRectPath(new Rectangle(2, 2, 28, 28), 7))
            using (var bgBrush = new SolidBrush(DarkTheme.Surface))
            using (var borderPen = new Pen(DarkTheme.Accent, 2f))
            {
                g.FillPath(bgBrush, bgPath);
                g.DrawPath(borderPen, bgPath);
            }

            // Crisp accent play symbol
            var playTriangle = new[]
            {
                new PointF(12.5f, 9.5f),
                new PointF(12.5f, 22.5f),
                new PointF(23.0f, 16.0f)
            };
            using var playBrush = new SolidBrush(DarkTheme.Accent);
            g.FillPolygon(playBrush, playTriangle);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static IReadOnlyList<MonitorInfo> GetConnectedMonitors()
    {
        var screens = Screen.AllScreens;
        var result = new List<MonitorInfo>(screens.Length);

        for (int i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            result.Add(new MonitorInfo(
                DeviceName: s.DeviceName,
                FriendlyName: $"Monitör {i + 1}",
                X: s.Bounds.X,
                Y: s.Bounds.Y,
                Width: s.Bounds.Width,
                Height: s.Bounds.Height,
                IsPrimary: s.Primary));
        }

        return result;
    }

    private void OpenLibrary()
    {
        if (_disposed)
        {
            return;
        }

        if (_libraryForm is not null && !_libraryForm.IsDisposed)
        {
            if (_libraryForm.WindowState == FormWindowState.Minimized)
            {
                _libraryForm.WindowState = FormWindowState.Normal;
            }

            _libraryForm.BringToFront();
            _libraryForm.Activate();
            return;
        }

        _libraryForm = new LibraryForm(_monitorManager, _libraryService, _configService, CreateAppIcon());
        _libraryForm.FormClosed += OnLibraryFormClosed;
        _libraryForm.Show();
        _libraryForm.Activate();
    }

    private void OnLibraryFormClosed(object? sender, FormClosedEventArgs e)
    {
        var form = _libraryForm;
        _libraryForm = null;

        if (form is not null)
        {
            form.FormClosed -= OnLibraryFormClosed;
            form.Dispose();
        }

        GC.Collect(2, GCCollectionMode.Optimized);
    }

    private void OnContextMenuOpening(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        var monitors = GetConnectedMonitors();
        var activeAssignments = monitors
            .Select(m => _monitorManager.GetAssignment(m.DeviceName))
            .Where(a => a.Enabled && !string.IsNullOrWhiteSpace(a.VideoPath))
            .ToList();

        if (activeAssignments.Count > 0)
        {
            _allManuallyPaused = activeAssignments.All(a => a.ManuallyPaused);
        }

        _pauseAllItem.Text = _allManuallyPaused ? "Tümünü Devam Ettir" : "Tümünü Duraklat";
        _autoPauseItem.Checked = _monitorManager.Config.AutoPause.Enabled;
        _startWithWindowsItem.Checked = _configService.GetStartWithWindows();
    }

    private void OnTogglePauseAllClick(object? sender, EventArgs e)
    {
        _allManuallyPaused = !_allManuallyPaused;
        _monitorManager.SetAllManualPaused(_allManuallyPaused);
        _pauseAllItem.Text = _allManuallyPaused ? "Tümünü Devam Ettir" : "Tümünü Duraklat";
    }

    private void OnToggleAutoPauseClick(object? sender, EventArgs e)
    {
        var autoPause = _monitorManager.Config.AutoPause;
        autoPause.Enabled = _autoPauseItem.Checked;
        _monitorManager.UpdateAutoPauseConfig(autoPause);
    }

    private void OnToggleStartWithWindowsClick(object? sender, EventArgs e)
    {
        bool enable = _startWithWindowsItem.Checked;
        string exePath = Environment.ProcessPath ?? Application.ExecutablePath;

        try
        {
            _configService.SetStartWithWindows(enable, exePath);
            _monitorManager.Config.StartWithWindows = enable;
            _configService.Save(_monitorManager.Config);
        }
        catch (Exception ex)
        {
            _startWithWindowsItem.Checked = _configService.GetStartWithWindows();
            _notifyIcon.ShowBalloonTip(
                3000,
                "Plum",
                $"Windows başlangıç ayarı güncellenemedi: {ex.Message}",
                ToolTipIcon.Error);
        }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        _uiSyncContext.Post(_ =>
        {
            if (_disposed)
            {
                return;
            }

            _monitorManager.HandleDisplaySettingsChanged();
            if (_libraryForm is not null && !_libraryForm.IsDisposed)
            {
                _libraryForm.RefreshMonitors();
            }
        }, null);
    }

    private void ListenForShowLibrarySignal()
    {
        WaitHandle[] handles = { _showLibraryEvent, _exitWaitHandle };

        while (!_disposed)
        {
            int signaled;
            try
            {
                signaled = WaitHandle.WaitAny(handles);
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            if (signaled != 0 || _disposed)
            {
                return;
            }

            _uiSyncContext.Post(_ => OpenLibrary(), null);
        }
    }

    private void ExitApplication()
    {
        Dispose();
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (!_disposed && disposing)
        {
            _disposed = true;

            SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

            try
            {
                _exitWaitHandle.Set();
            }
            catch (ObjectDisposedException)
            {
            }

            if (_libraryForm is not null)
            {
                var form = _libraryForm;
                _libraryForm = null;
                form.FormClosed -= OnLibraryFormClosed;
                if (!form.IsDisposed)
                {
                    form.Close();
                    form.Dispose();
                }
            }

            _autoPauseService.Stop();
            _autoPauseService.Dispose();
            _monitorManager.Dispose();
            _desktopHost.Dispose();

            var openLibraryFont = _openLibraryItem.Font;
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _contextMenu.Dispose();
            openLibraryFont.Dispose();
            _trayIcon.Dispose();
            _exitWaitHandle.Dispose();
        }

        base.Dispose(disposing);
    }

    private static GraphicsPath CreateRoundedRectPath(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(IntPtr hIcon);
}
