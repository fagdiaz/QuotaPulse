using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;

namespace QuotaPulse.App.Forms;

public static class DarkTheme
{
    public static readonly Color BgSidebar = Color.FromArgb(11, 17, 32);
    public static readonly Color BgWindow = Color.FromArgb(15, 23, 42);
    public static readonly Color BgCard = Color.FromArgb(26, 36, 56);
    public static readonly Color BgCardElevated = Color.FromArgb(30, 41, 59);
    public static readonly Color BgInput = Color.FromArgb(15, 23, 38);
    public static readonly Color BorderSubtle = Color.FromArgb(51, 65, 85);
    public static readonly Color TextPrimary = Color.FromArgb(248, 250, 252);
    public static readonly Color TextMuted = Color.FromArgb(148, 163, 184);
    public static readonly Color AccentGreen = Color.FromArgb(16, 185, 129);
    public static readonly Color AccentBlue = Color.FromArgb(59, 130, 246);
    public static readonly Color AccentCyan = Color.FromArgb(56, 189, 248);
    public static readonly Color AccentViolet = Color.FromArgb(168, 85, 247);
    public static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);
    public static readonly Color AccentRed = Color.FromArgb(239, 68, 68);

    public static readonly Font FontBrand = new("Segoe UI", 13.5f, FontStyle.Bold);
    public static readonly Font FontHeading = new("Segoe UI", 11.5f, FontStyle.Bold);
    public static readonly Font FontSubheading = new("Segoe UI", 9.8f, FontStyle.Bold);
    public static readonly Font FontBody = new("Segoe UI", 9.3f, FontStyle.Regular);
    public static readonly Font FontSmall = new("Segoe UI", 8.5f, FontStyle.Regular);
    public static readonly Font FontClockBig = new("Cascadia Mono", 22f, FontStyle.Bold);
    public static readonly Font FontClockMedium = new("Cascadia Mono", 13.5f, FontStyle.Bold);
    public static readonly Font FontMono = new("Consolas", 9.3f, FontStyle.Regular);

    private const int DwmwaUseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);

    // Handle de ventana WinForms -> activa barra de título oscura nativa de Windows 11 -> coherencia visual
    public static void ApplyDarkTitleBar(Form form)
    {
        try
        {
            if (!form.IsHandleCreated)
            {
                return;
            }

            var useDark = 1;
            _ = DwmSetWindowAttribute(form.Handle, DwmwaUseImmersiveDarkMode, ref useDark, sizeof(int));
        }
        catch
        {
            // Ignorar en versiones sin soporte DWM dark mode.
        }
    }

    // DataGridView WinForms -> activa DoubleBuffered por reflexión segura -> elimina parpadeo en actualizaciones
    public static void EnableDoubleBuffer(DataGridView grid)
    {
        try
        {
            typeof(DataGridView)
                .GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.SetValue(grid, true, null);
        }
        catch
        {
            // Opcional si la plataforma restringe reflexión.
        }
    }

    // Botón WinForms -> aplica estilo plano oscuro con borde sutil y fuente cacheada -> botón DPI-aware
    public static Button CreateActionButton(string text, Color accentColor, int width = 168)
    {
        var btn = new Button
        {
            Text = text,
            Width = width,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = accentColor,
            ForeColor = TextPrimary,
            Font = FontSubheading,
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 8, 8)
        };
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(accentColor, 0.08f);
        btn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(accentColor, 0.08f);
        return btn;
    }

    // Rectángulo y radio -> genera GraphicsPath redondeado para paneles y barras -> bordes suaves sin serrucho
    public static GraphicsPath CreateRoundedPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        var d = Math.Max(2, radius * 2);
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

public class RoundedCardPanel : Panel
{
    public Color FillColor { get; set; } = DarkTheme.BgCard;
    public Color BorderColor { get; set; } = DarkTheme.BorderSubtle;
    public int CornerRadius { get; set; } = 10;

    public RoundedCardPanel()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        BackColor = DarkTheme.BgWindow;
    }

    // Pintado GDI+ DoubleBuffered -> dibuja tarjeta oscura con borde redondeado 1px -> estética moderna nativa
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var rect = new Rectangle(1, 1, Math.Max(4, Width - 3), Math.Max(4, Height - 3));
        using var path = DarkTheme.CreateRoundedPath(rect, CornerRadius);
        using var fill = new SolidBrush(FillColor);
        using var pen = new Pen(BorderColor, 1f);
        e.Graphics.FillPath(fill, path);
        e.Graphics.DrawPath(pen, path);
    }
}

public sealed class DarkProgressBar : Control
{
    private double _fraction;
    private Color _fillColor = DarkTheme.AccentGreen;

    public DarkProgressBar()
    {
        SetStyle(
            ControlStyles.UserPaint |
            ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw,
            true);
        Height = 10;
        BackColor = DarkTheme.BgCard;
    }

    public void SetValue(double fraction, Color fillColor)
    {
        var clamped = Math.Clamp(fraction, 0.0, 1.0);
        if (Math.Abs(_fraction - clamped) < 0.0001 && _fillColor == fillColor)
        {
            return;
        }

        _fraction = clamped;
        _fillColor = fillColor;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        var trackRect = new Rectangle(0, 0, Math.Max(4, Width - 1), Math.Max(4, Height - 1));
        var radius = Math.Max(2, (Height - 1) / 2);
        using var trackPath = DarkTheme.CreateRoundedPath(trackRect, radius);
        using var trackBrush = new SolidBrush(DarkTheme.BgInput);
        e.Graphics.FillPath(trackBrush, trackPath);

        var fillW = (int)Math.Round(trackRect.Width * _fraction);
        if (fillW >= 4)
        {
            var fillRect = new Rectangle(0, 0, fillW, trackRect.Height);
            using var fillPath = DarkTheme.CreateRoundedPath(fillRect, Math.Min(radius, fillW / 2));
            using var fillBrush = new SolidBrush(_fillColor);
            e.Graphics.FillPath(fillBrush, fillPath);
        }
    }
}

public sealed class DarkToolStripRenderer : ToolStripProfessionalRenderer
{
    public DarkToolStripRenderer() : base(new DarkMenuColorTable()) { }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? DarkTheme.TextPrimary : DarkTheme.TextMuted;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        var y = e.Item.Height / 2;
        using var pen = new Pen(DarkTheme.BorderSubtle);
        e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
    }

    private sealed class DarkMenuColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => DarkTheme.BgSidebar;
        public override Color ImageMarginGradientBegin => DarkTheme.BgSidebar;
        public override Color ImageMarginGradientMiddle => DarkTheme.BgSidebar;
        public override Color ImageMarginGradientEnd => DarkTheme.BgSidebar;
        public override Color MenuBorder => DarkTheme.BorderSubtle;
        public override Color MenuItemBorder => DarkTheme.AccentBlue;
        public override Color MenuItemSelected => DarkTheme.BgCardElevated;
        public override Color MenuItemSelectedGradientBegin => DarkTheme.BgCardElevated;
        public override Color MenuItemSelectedGradientEnd => DarkTheme.BgCardElevated;
        public override Color CheckBackground => Color.FromArgb(16, 185, 129);
        public override Color CheckSelectedBackground => Color.FromArgb(16, 185, 129);
    }
}
