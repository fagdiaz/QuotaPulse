using System.Runtime.InteropServices;

namespace AgyPulse.App.Forms;

public static class DarkTheme
{
    public static readonly Color BgWindow = Color.FromArgb(15, 23, 42);
    public static readonly Color BgCard = Color.FromArgb(30, 41, 59);
    public static readonly Color BgInput = Color.FromArgb(17, 24, 39);
    public static readonly Color BorderSubtle = Color.FromArgb(51, 65, 85);
    public static readonly Color TextPrimary = Color.FromArgb(248, 250, 252);
    public static readonly Color TextMuted = Color.FromArgb(148, 163, 184);
    public static readonly Color AccentGreen = Color.FromArgb(16, 185, 129);
    public static readonly Color AccentBlue = Color.FromArgb(59, 130, 246);
    public static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);
    public static readonly Color AccentRed = Color.FromArgb(239, 68, 68);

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
            // Ignorar en versiones de Windows sin soporte DWM dark title bar.
        }
    }

    // Botón WinForms -> aplica estilo plano oscuro con borde y acento -> botón consistente DPI-aware
    public static Button CreateActionButton(string text, Color accentColor, int width = 170)
    {
        var btn = new Button
        {
            Text = text,
            Width = width,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = accentColor,
            ForeColor = TextPrimary,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 10, 8)
        };
        btn.FlatAppearance.BorderSize = 0;
        return btn;
    }
}
