using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace LiteWall.App.UI;

internal static class DarkTheme
{
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int DwmwaUseImmersiveDarkModeBefore20H1 = 19;

    public static readonly Color Background = Color.FromArgb(0x12, 0x12, 0x16);
    public static readonly Color Surface = Color.FromArgb(0x1C, 0x1C, 0x22);
    public static readonly Color Hover = Color.FromArgb(0x26, 0x26, 0x2F);
    public static readonly Color Border = Color.FromArgb(0x2E, 0x2E, 0x3A);
    public static readonly Color Accent = Color.FromArgb(0x3B, 0x82, 0xF6);
    public static readonly Color AccentHover = Color.FromArgb(0x25, 0x63, 0xEB);
    public static readonly Color Danger = Color.FromArgb(0xDC, 0x26, 0x26);
    public static readonly Color DangerHover = Color.FromArgb(0xB9, 0x1C, 0x1C);
    public static readonly Color TextPrimary = Color.FromArgb(0xE5, 0xE7, 0xEB);
    public static readonly Color TextSecondary = Color.FromArgb(0x9C, 0xA3, 0xAF);
    public static readonly Color ThumbnailPlaceholder = Color.FromArgb(0x16, 0x16, 0x1C);

    public static void ApplyImmersiveDarkTitleBar(IntPtr handle)
    {
        if (handle == IntPtr.Zero)
        {
            return;
        }

        int useDarkMode = 1;
        if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref useDarkMode, sizeof(int)) != 0)
        {
            DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeBefore20H1, ref useDarkMode, sizeof(int));
        }
    }

    public static void StyleButton(Button button, bool isAccent = false, bool isDanger = false)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.Cursor = Cursors.Hand;
        button.UseVisualStyleBackColor = false;

        if (isDanger)
        {
            button.BackColor = Danger;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = DangerHover;
            button.FlatAppearance.MouseDownBackColor = DangerHover;
        }
        else if (isAccent)
        {
            button.BackColor = Accent;
            button.ForeColor = Color.White;
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = AccentHover;
            button.FlatAppearance.MouseDownBackColor = AccentHover;
        }
        else
        {
            button.BackColor = Hover;
            button.ForeColor = TextPrimary;
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.BorderColor = Border;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(0x32, 0x32, 0x3E);
            button.FlatAppearance.MouseDownBackColor = Surface;
        }
    }

    public static ToolStripRenderer CreateMenuRenderer() => new DarkMenuRenderer();

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(
        IntPtr hwnd,
        int dwAttribute,
        ref int pvAttribute,
        int cbAttribute);

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        public DarkMenuRenderer()
            : base(new DarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? TextPrimary : TextSecondary;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.ContentRectangle.Height / 2;
            using var pen = new Pen(Border);
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var rect = new Rectangle(e.ImageRectangle.X + 2, e.ImageRectangle.Y + 2, 14, 14);
            using var fillBrush = new SolidBrush(Accent);
            e.Graphics.FillRectangle(fillBrush, rect);

            using var checkPen = new Pen(Color.White, 1.8f);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.DrawLines(checkPen, new[]
            {
                new Point(rect.Left + 3, rect.Top + 7),
                new Point(rect.Left + 6, rect.Top + 10),
                new Point(rect.Left + 11, rect.Top + 4)
            });
        }
    }

    private sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Color.Transparent;
        public override Color MenuItemSelected => Hover;
        public override Color MenuItemSelectedGradientBegin => Hover;
        public override Color MenuItemSelectedGradientEnd => Hover;
        public override Color MenuItemPressedGradientBegin => Hover;
        public override Color MenuItemPressedGradientEnd => Hover;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Border;
    }
}
