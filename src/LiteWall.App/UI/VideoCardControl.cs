using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using LiteWall.Core.Models;

namespace LiteWall.App.UI;

internal sealed class VideoCardControl : Control
{
    public const int CardWidth = 240;
    public const int CardHeight = 175;
    public const int ThumbnailHeight = 135;

    private readonly Font _titleFont;
    private readonly Font _badgeFont;
    private Bitmap? _thumbnail;
    private bool _isActive;
    private bool _isHovered;

    public VideoCardControl(VideoItem video)
    {
        Video = video ?? throw new ArgumentNullException(nameof(video));

        _titleFont = new Font("Segoe UI", 9f, FontStyle.Regular);
        _badgeFont = new Font("Segoe UI", 7.5f, FontStyle.Bold);

        Size = new Size(CardWidth, CardHeight);
        Margin = new Padding(8);
        Cursor = Cursors.Hand;
        DoubleBuffered = true;

        SetStyle(
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.UserPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
    }

    public VideoItem Video { get; }

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive == value)
            {
                return;
            }

            _isActive = value;
            Invalidate();
        }
    }

    public event EventHandler<VideoItem>? VideoSelected;

    public void SetThumbnail(Bitmap? bitmap)
    {
        if (IsDisposed)
        {
            bitmap?.Dispose();
            return;
        }

        var previous = _thumbnail;
        _thumbnail = bitmap;
        previous?.Dispose();
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        base.OnMouseEnter(e);
        _isHovered = true;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _isHovered = false;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left)
        {
            VideoSelected?.Invoke(this, Video);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;

        var cardRect = new Rectangle(0, 0, Width, Height);
        var thumbRect = new Rectangle(1, 1, Width - 2, ThumbnailHeight - 1);

        using (var bgBrush = new SolidBrush(_isHovered ? DarkTheme.Hover : DarkTheme.Surface))
        {
            g.FillRectangle(bgBrush, cardRect);
        }

        if (_thumbnail is not null)
        {
            DrawThumbnailCover(g, _thumbnail, thumbRect);
        }
        else
        {
            DrawPlaceholder(g, thumbRect);
        }

        DrawExtensionBadge(g, thumbRect);

        var textRect = new Rectangle(10, ThumbnailHeight + 2, Width - 20, Height - ThumbnailHeight - 4);
        TextRenderer.DrawText(
            g,
            Video.FileName,
            _titleFont,
            textRect,
            _isActive ? Color.White : DarkTheme.TextPrimary,
            TextFormatFlags.EndEllipsis |
            TextFormatFlags.VerticalCenter |
            TextFormatFlags.SingleLine |
            TextFormatFlags.NoPrefix);

        if (_isActive)
        {
            using var accentPen = new Pen(DarkTheme.Accent, 2f);
            g.DrawRectangle(accentPen, 1, 1, Width - 2, Height - 2);
        }
        else
        {
            var borderColor = _isHovered ? Color.FromArgb(0x45, 0x45, 0x56) : DarkTheme.Border;
            using var borderPen = new Pen(borderColor, 1f);
            g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _thumbnail?.Dispose();
            _thumbnail = null;
            _titleFont.Dispose();
            _badgeFont.Dispose();
        }

        base.Dispose(disposing);
    }

    private static void DrawThumbnailCover(Graphics g, Bitmap bitmap, Rectangle targetRect)
    {
        if (bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            return;
        }

        float targetAspect = (float)targetRect.Width / targetRect.Height;
        float sourceAspect = (float)bitmap.Width / bitmap.Height;

        RectangleF sourceRect;
        if (sourceAspect > targetAspect)
        {
            float cropWidth = bitmap.Height * targetAspect;
            float offsetX = (bitmap.Width - cropWidth) / 2f;
            sourceRect = new RectangleF(offsetX, 0, cropWidth, bitmap.Height);
        }
        else
        {
            float cropHeight = bitmap.Width / targetAspect;
            float offsetY = (bitmap.Height - cropHeight) / 2f;
            sourceRect = new RectangleF(0, offsetY, bitmap.Width, cropHeight);
        }

        g.DrawImage(bitmap, targetRect, sourceRect, GraphicsUnit.Pixel);
    }

    private static void DrawPlaceholder(Graphics g, Rectangle thumbRect)
    {
        using (var fill = new SolidBrush(DarkTheme.ThumbnailPlaceholder))
        {
            g.FillRectangle(fill, thumbRect);
        }

        int cx = thumbRect.Left + thumbRect.Width / 2;
        int cy = thumbRect.Top + thumbRect.Height / 2;

        // Subtle circular backdrop behind play icon
        const int circleRadius = 22;
        var circleRect = new Rectangle(cx - circleRadius, cy - circleRadius, circleRadius * 2, circleRadius * 2);
        using (var circleBrush = new SolidBrush(Color.FromArgb(0x22, 0x22, 0x2B)))
        {
            g.FillEllipse(circleBrush, circleRect);
        }

        using (var circlePen = new Pen(DarkTheme.Border, 1.5f))
        {
            g.DrawEllipse(circlePen, circleRect);
        }

        // Play triangle
        var triangle = new[]
        {
            new PointF(cx - 6f, cy - 10f),
            new PointF(cx - 6f, cy + 10f),
            new PointF(cx + 11f, cy)
        };
        using var triBrush = new SolidBrush(DarkTheme.TextSecondary);
        g.FillPolygon(triBrush, triangle);
    }

    private void DrawExtensionBadge(Graphics g, Rectangle thumbRect)
    {
        var ext = Video.Extension.TrimStart('.').ToUpperInvariant();
        if (string.IsNullOrEmpty(ext))
        {
            return;
        }

        var textSize = TextRenderer.MeasureText(ext, _badgeFont);
        int badgeW = Math.Max(34, textSize.Width + 6);
        int badgeH = 18;
        var badgeRect = new Rectangle(thumbRect.Right - badgeW - 8, thumbRect.Top + 8, badgeW, badgeH);

        using var badgeBrush = new SolidBrush(Color.FromArgb(190, 18, 18, 22));
        g.FillRectangle(badgeBrush, badgeRect);

        TextRenderer.DrawText(
            g,
            ext,
            _badgeFont,
            badgeRect,
            DarkTheme.TextPrimary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }
}
