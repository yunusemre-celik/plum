using System.Drawing;
using System.Windows.Forms;
using LiteWall.Core.Interfaces;
using LiteWall.Core.Models;
using LiteWall.Core.Services;

namespace LiteWall.App.UI;

internal sealed class LibraryForm : Form
{
    private readonly MonitorManager _monitorManager;
    private readonly ILibraryService _libraryService;
    private readonly IConfigService _configService;
    private readonly Icon? _ownedIcon;

    private readonly FlowLayoutPanel _monitorBar;
    private readonly Label _folderPathLabel;
    private readonly Button _selectFolderButton;
    private readonly Button _refreshButton;
    private readonly FlowLayoutPanel _cardsPanel;
    private readonly Label _emptyStateLabel;

    private readonly Button _pauseButton;
    private readonly Button _muteButton;
    private readonly TrackBar _volumeTrackBar;
    private readonly Label _volumeValueLabel;
    private readonly Button _scaleButton;
    private readonly Button _disableMonitorButton;

    private readonly List<VideoCardControl> _cards = new();
    private CancellationTokenSource? _thumbnailCts;
    private string? _selectedDeviceName;
    private bool _suppressControlEvents;

    public LibraryForm(
        MonitorManager monitorManager,
        ILibraryService libraryService,
        IConfigService configService,
        Icon? appIcon = null)
    {
        _monitorManager = monitorManager ?? throw new ArgumentNullException(nameof(monitorManager));
        _libraryService = libraryService ?? throw new ArgumentNullException(nameof(libraryService));
        _configService = configService ?? throw new ArgumentNullException(nameof(configService));
        _ownedIcon = appIcon;

        Text = "LiteWall — Kütüphane";
        Size = new Size(920, 620);
        MinimumSize = new Size(760, 500);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = DarkTheme.Background;
        ForeColor = DarkTheme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
        DoubleBuffered = true;

        if (_ownedIcon is not null)
        {
            Icon = _ownedIcon;
        }

        // 1. Top monitor selector bar
        var topContainer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 54,
            BackColor = DarkTheme.Surface,
            Padding = new Padding(12, 9, 12, 9)
        };
        topContainer.Paint += (_, e) =>
        {
            using var pen = new Pen(DarkTheme.Border);
            e.Graphics.DrawLine(pen, 0, topContainer.Height - 1, topContainer.Width, topContainer.Height - 1);
        };

        _monitorBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            AutoScroll = true,
            BackColor = DarkTheme.Surface,
            Margin = Padding.Empty
        };
        topContainer.Controls.Add(_monitorBar);

        // 2. Folder bar
        var folderBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 48,
            BackColor = DarkTheme.Background,
            Padding = new Padding(14, 8, 14, 8)
        };

        _refreshButton = new Button
        {
            Text = "Yenile",
            Width = 84,
            Height = 30,
            Dock = DockStyle.Right
        };
        DarkTheme.StyleButton(_refreshButton);
        _refreshButton.Click += (_, _) => LoadLibraryVideos();

        var folderButtonSpacer = new Panel
        {
            Width = 8,
            Dock = DockStyle.Right,
            BackColor = DarkTheme.Background
        };

        _selectFolderButton = new Button
        {
            Text = "Klasör Seç",
            Width = 104,
            Height = 30,
            Dock = DockStyle.Right
        };
        DarkTheme.StyleButton(_selectFolderButton, isAccent: true);
        _selectFolderButton.Click += OnSelectFolderClick;

        _folderPathLabel = new Label
        {
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = DarkTheme.TextSecondary,
            Padding = new Padding(0, 0, 12, 0)
        };

        folderBar.Controls.Add(_folderPathLabel);
        folderBar.Controls.Add(_selectFolderButton);
        folderBar.Controls.Add(folderButtonSpacer);
        folderBar.Controls.Add(_refreshButton);

        // 3. Bottom per-monitor control bar
        var bottomBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 62,
            BackColor = DarkTheme.Surface,
            Padding = new Padding(14, 13, 14, 13)
        };
        bottomBar.Paint += (_, e) =>
        {
            using var pen = new Pen(DarkTheme.Border);
            e.Graphics.DrawLine(pen, 0, 0, bottomBar.Width, 0);
        };

        var leftControls = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            BackColor = DarkTheme.Surface
        };

        _pauseButton = new Button
        {
            Text = "Duraklat",
            Width = 92,
            Height = 34,
            Margin = new Padding(0, 0, 8, 0)
        };
        DarkTheme.StyleButton(_pauseButton);
        _pauseButton.Click += OnPauseClick;

        _muteButton = new Button
        {
            Text = "Ses: Kapalı",
            Width = 104,
            Height = 34,
            Margin = new Padding(0, 0, 8, 0)
        };
        DarkTheme.StyleButton(_muteButton);
        _muteButton.Click += OnMuteClick;

        _volumeTrackBar = new TrackBar
        {
            Minimum = 0,
            Maximum = 100,
            Value = 50,
            Width = 115,
            Height = 34,
            AutoSize = false,
            TickStyle = TickStyle.None,
            BackColor = DarkTheme.Surface,
            Margin = new Padding(0, 4, 4, 0)
        };
        _volumeTrackBar.ValueChanged += OnVolumeValueChanged;

        _volumeValueLabel = new Label
        {
            Text = "50%",
            Width = 42,
            Height = 34,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = DarkTheme.TextSecondary,
            Margin = new Padding(0, 0, 12, 0)
        };

        _scaleButton = new Button
        {
            Text = "Ölçek: Doldur",
            Width = 122,
            Height = 34,
            Margin = new Padding(0, 0, 8, 0)
        };
        DarkTheme.StyleButton(_scaleButton);
        _scaleButton.Click += OnScaleClick;

        leftControls.Controls.Add(_pauseButton);
        leftControls.Controls.Add(_muteButton);
        leftControls.Controls.Add(_volumeTrackBar);
        leftControls.Controls.Add(_volumeValueLabel);
        leftControls.Controls.Add(_scaleButton);

        _disableMonitorButton = new Button
        {
            Text = "Bu Monitörü Kapat",
            Width = 150,
            Height = 34,
            Dock = DockStyle.Right
        };
        DarkTheme.StyleButton(_disableMonitorButton, isDanger: true);
        _disableMonitorButton.Click += OnDisableMonitorClick;

        bottomBar.Controls.Add(leftControls);
        bottomBar.Controls.Add(_disableMonitorButton);

        // 4. Center content area
        var contentHost = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.Background
        };

        _cardsPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = DarkTheme.Background,
            Padding = new Padding(10, 6, 10, 10)
        };

        _emptyStateLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            ForeColor = DarkTheme.TextSecondary,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Regular),
            Visible = false
        };

        contentHost.Controls.Add(_cardsPanel);
        contentHost.Controls.Add(_emptyStateLabel);

        // Add in Dock order: Fill first, then Bottom, then Top (reverse visual order for Top)
        Controls.Add(contentHost);
        Controls.Add(bottomBar);
        Controls.Add(folderBar);
        Controls.Add(topContainer);

        RefreshMonitors();
        UpdateFolderLabel();
        LoadLibraryVideos();
    }

    public void RefreshMonitors()
    {
        if (IsDisposed)
        {
            return;
        }

        var monitors = _monitorManager.GetMonitors();
        if (monitors.Count == 0)
        {
            _selectedDeviceName = null;
        }
        else if (_selectedDeviceName is null ||
                 !monitors.Any(m => string.Equals(m.DeviceName, _selectedDeviceName, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedDeviceName = (monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0]).DeviceName;
        }

        _monitorBar.SuspendLayout();
        try
        {
            while (_monitorBar.Controls.Count > 0)
            {
                var ctrl = _monitorBar.Controls[0];
                _monitorBar.Controls.RemoveAt(0);
                ctrl.Dispose();
            }

            for (int i = 0; i < monitors.Count; i++)
            {
                var monitor = monitors[i];
                bool isSelected = string.Equals(
                    monitor.DeviceName,
                    _selectedDeviceName,
                    StringComparison.OrdinalIgnoreCase);

                var btn = new Button
                {
                    Text = $"Monitör {i + 1} — {monitor.Width}x{monitor.Height}",
                    AutoSize = true,
                    MinimumSize = new Size(150, 34),
                    Height = 34,
                    Padding = new Padding(10, 0, 10, 0),
                    Margin = new Padding(0, 0, 8, 0),
                    Tag = monitor.DeviceName
                };
                DarkTheme.StyleButton(btn, isAccent: isSelected);
                btn.Click += OnMonitorButtonClick;
                _monitorBar.Controls.Add(btn);
            }
        }
        finally
        {
            _monitorBar.ResumeLayout();
        }

        UpdateActiveCardHighlight();
        UpdateBottomControls();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DarkTheme.ApplyImmersiveDarkTitleBar(Handle);
    }

    protected override void Dispose(bool disposing)
    {
        var formFont = Font;
        var emptyFont = _emptyStateLabel.Font;

        if (disposing)
        {
            CancelAndDisposeThumbnailLoader();
            ClearAndDisposeCards();
        }

        base.Dispose(disposing);

        if (disposing)
        {
            emptyFont.Dispose();
            formFont.Dispose();
            _ownedIcon?.Dispose();
        }
    }

    private void OnMonitorButtonClick(object? sender, EventArgs e)
    {
        if (sender is not Button clicked || clicked.Tag is not string deviceName)
        {
            return;
        }

        _selectedDeviceName = deviceName;

        foreach (Control ctrl in _monitorBar.Controls)
        {
            if (ctrl is Button btn && btn.Tag is string btnDevice)
            {
                bool isSelected = string.Equals(btnDevice, _selectedDeviceName, StringComparison.OrdinalIgnoreCase);
                DarkTheme.StyleButton(btn, isAccent: isSelected);
            }
        }

        UpdateActiveCardHighlight();
        UpdateBottomControls();
    }

    private void OnSelectFolderClick(object? sender, EventArgs e)
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "LiteWall video kütüphanesi klasörünü seçin",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = false
        };

        var currentFolder = _monitorManager.Config.LibraryFolder;
        if (!string.IsNullOrWhiteSpace(currentFolder) && Directory.Exists(currentFolder))
        {
            dialog.InitialDirectory = currentFolder;
        }

        if (dialog.ShowDialog(this) != DialogResult.OK || string.IsNullOrWhiteSpace(dialog.SelectedPath))
        {
            return;
        }

        _monitorManager.Config.LibraryFolder = dialog.SelectedPath;
        _configService.Save(_monitorManager.Config);

        UpdateFolderLabel();
        LoadLibraryVideos();
    }

    private void UpdateFolderLabel()
    {
        var folder = _monitorManager.Config.LibraryFolder;
        if (string.IsNullOrWhiteSpace(folder))
        {
            _folderPathLabel.Text = "Klasör seçilmedi — yerel video klasörünüzü seçin.";
            _folderPathLabel.ForeColor = DarkTheme.TextSecondary;
        }
        else
        {
            _folderPathLabel.Text = folder;
            _folderPathLabel.ForeColor = DarkTheme.TextPrimary;
        }
    }

    private void LoadLibraryVideos()
    {
        CancelAndDisposeThumbnailLoader();
        ClearAndDisposeCards();

        var folder = _monitorManager.Config.LibraryFolder;
        if (string.IsNullOrWhiteSpace(folder))
        {
            ShowEmptyState("Başlamak için yukarıdan \"Klasör Seç\" butonuna tıklayıp video klasörünüzü seçin.");
            return;
        }

        if (!Directory.Exists(folder))
        {
            ShowEmptyState($"Seçili klasör bulunamadı:\n{folder}");
            return;
        }

        var videos = _libraryService.ScanFolder(folder);
        if (videos.Count == 0)
        {
            ShowEmptyState("Bu klasörde desteklenen video dosyası bulunamadı.\n(.mp4, .mkv, .webm, .mov, .avi, .wmv, .m4v)");
            return;
        }

        _emptyStateLabel.Visible = false;
        _cardsPanel.Visible = true;

        var activeAssignment = _selectedDeviceName is not null
            ? _monitorManager.GetAssignment(_selectedDeviceName)
            : null;

        _cardsPanel.SuspendLayout();
        try
        {
            foreach (var video in videos)
            {
                var card = new VideoCardControl(video)
                {
                    IsActive = activeAssignment is not null &&
                               activeAssignment.Enabled &&
                               string.Equals(activeAssignment.VideoPath, video.FilePath, StringComparison.OrdinalIgnoreCase)
                };
                card.VideoSelected += OnVideoCardSelected;
                _cards.Add(card);
                _cardsPanel.Controls.Add(card);
            }
        }
        finally
        {
            _cardsPanel.ResumeLayout();
        }

        var cts = new CancellationTokenSource();
        _thumbnailCts = cts;
        var cardSnapshot = _cards.ToArray();

        _ = Task.Run(() => LoadThumbnailsAsync(cardSnapshot, cts.Token), cts.Token);
    }

    private void LoadThumbnailsAsync(VideoCardControl[] cards, CancellationToken token)
    {
        foreach (var card in cards)
        {
            if (token.IsCancellationRequested || IsDisposed)
            {
                return;
            }

            Bitmap? bmp = null;
            try
            {
                bmp = _libraryService.TryGetThumbnail(
                    card.Video.FilePath,
                    VideoCardControl.CardWidth,
                    VideoCardControl.ThumbnailHeight);
            }
            catch
            {
                bmp = null;
            }

            if (bmp is null)
            {
                continue;
            }

            if (token.IsCancellationRequested || IsDisposed || card.IsDisposed)
            {
                bmp.Dispose();
                return;
            }

            var capturedBitmap = bmp;
            try
            {
                BeginInvoke(() =>
                {
                    if (token.IsCancellationRequested || IsDisposed || card.IsDisposed)
                    {
                        capturedBitmap.Dispose();
                        return;
                    }

                    card.SetThumbnail(capturedBitmap);
                });
            }
            catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
            {
                capturedBitmap.Dispose();
                return;
            }
        }
    }

    private void OnVideoCardSelected(object? sender, VideoItem video)
    {
        if (string.IsNullOrWhiteSpace(_selectedDeviceName))
        {
            return;
        }

        try
        {
            _monitorManager.AssignVideo(_selectedDeviceName, video.FilePath);
            UpdateActiveCardHighlight();
            UpdateBottomControls();
        }
        catch (DllNotFoundException ex)
        {
            MessageBox.Show(
                this,
                $"Video oynatıcı kütüphanesi (libmpv-2.dll) yüklenemedi.\n\nAyrıntı: {ex.Message}",
                "LiteWall — Oynatıcı Hatası",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                this,
                $"Video bu monitörde başlatılamadı:\n{video.FileName}\n\nAyrıntı: {ex.Message}",
                "LiteWall — Oynatma Hatası",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error);
        }
    }

    private void OnPauseClick(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedDeviceName))
        {
            return;
        }

        var assignment = _monitorManager.GetAssignment(_selectedDeviceName);
        _monitorManager.SetManualPaused(_selectedDeviceName, !assignment.ManuallyPaused);
        UpdateBottomControls();
    }

    private void OnMuteClick(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedDeviceName))
        {
            return;
        }

        var assignment = _monitorManager.GetAssignment(_selectedDeviceName);
        _monitorManager.SetMuted(_selectedDeviceName, !assignment.Muted);
        UpdateBottomControls();
    }

    private void OnVolumeValueChanged(object? sender, EventArgs e)
    {
        if (_suppressControlEvents || string.IsNullOrWhiteSpace(_selectedDeviceName))
        {
            return;
        }

        int vol = _volumeTrackBar.Value;
        _volumeValueLabel.Text = $"{vol}%";
        _monitorManager.SetVolume(_selectedDeviceName, vol);
    }

    private void OnScaleClick(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedDeviceName))
        {
            return;
        }

        var assignment = _monitorManager.GetAssignment(_selectedDeviceName);
        var nextMode = assignment.ScaleMode == ScaleMode.Fill ? ScaleMode.Fit : ScaleMode.Fill;
        _monitorManager.SetScaleMode(_selectedDeviceName, nextMode);
        UpdateBottomControls();
    }

    private void OnDisableMonitorClick(object? sender, EventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_selectedDeviceName))
        {
            return;
        }

        _monitorManager.DisableMonitor(_selectedDeviceName);
        UpdateActiveCardHighlight();
        UpdateBottomControls();
    }

    private void UpdateActiveCardHighlight()
    {
        var assignment = _selectedDeviceName is not null
            ? _monitorManager.GetAssignment(_selectedDeviceName)
            : null;

        string? activePath = assignment is not null && assignment.Enabled
            ? assignment.VideoPath
            : null;

        foreach (var card in _cards)
        {
            card.IsActive = !string.IsNullOrEmpty(activePath) &&
                            string.Equals(card.Video.FilePath, activePath, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void UpdateBottomControls()
    {
        _suppressControlEvents = true;
        try
        {
            if (string.IsNullOrWhiteSpace(_selectedDeviceName))
            {
                _pauseButton.Enabled = false;
                _muteButton.Enabled = false;
                _volumeTrackBar.Enabled = false;
                _scaleButton.Enabled = false;
                _disableMonitorButton.Enabled = false;
                return;
            }

            var assignment = _monitorManager.GetAssignment(_selectedDeviceName);
            bool hasActiveVideo = assignment.Enabled && !string.IsNullOrWhiteSpace(assignment.VideoPath);

            _pauseButton.Enabled = hasActiveVideo;
            _muteButton.Enabled = hasActiveVideo;
            _volumeTrackBar.Enabled = hasActiveVideo && !assignment.Muted;
            _scaleButton.Enabled = hasActiveVideo;
            _disableMonitorButton.Enabled = hasActiveVideo;

            _pauseButton.Text = assignment.ManuallyPaused ? "Oynat" : "Duraklat";
            _muteButton.Text = assignment.Muted ? "Ses: Kapalı" : "Ses: Açık";

            int clampedVol = Math.Clamp(assignment.Volume, 0, 100);
            _volumeTrackBar.Value = clampedVol;
            _volumeValueLabel.Text = $"{clampedVol}%";

            _scaleButton.Text = assignment.ScaleMode == ScaleMode.Fill
                ? "Ölçek: Doldur"
                : "Ölçek: Sığdır";
        }
        finally
        {
            _suppressControlEvents = false;
        }
    }

    private void ShowEmptyState(string message)
    {
        _cardsPanel.Visible = false;
        _emptyStateLabel.Text = message;
        _emptyStateLabel.Visible = true;
    }

    private void CancelAndDisposeThumbnailLoader()
    {
        if (_thumbnailCts is null)
        {
            return;
        }

        try
        {
            _thumbnailCts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        _thumbnailCts.Dispose();
        _thumbnailCts = null;
    }

    private void ClearAndDisposeCards()
    {
        _cardsPanel.SuspendLayout();
        try
        {
            _cardsPanel.Controls.Clear();
            foreach (var card in _cards)
            {
                card.VideoSelected -= OnVideoCardSelected;
                card.Dispose();
            }

            _cards.Clear();
        }
        finally
        {
            _cardsPanel.ResumeLayout();
        }
    }
}
