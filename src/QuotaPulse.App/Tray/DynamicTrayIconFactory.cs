using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using QuotaPulse.Core.Storage;

namespace QuotaPulse.App.Tray;

public static class DynamicTrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    // Recurso incrustado QuotaPulse.ico -> carga ícono multi-resolución para ventana y barra de tareas -> Icon clonado
    public static Icon LoadBrandedAppIcon()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("QuotaPulse.App.Assets.QuotaPulse.ico");
            if (stream is not null)
            {
                return new Icon(stream);
            }
        }
        catch
        {
            // Fallback seguro al generador vectorial si el recurso no estuviera disponible.
        }

        return CreateTriPoolIcon(PulseEngineStatus.WaitingForReset, false, PulseEngineStatus.WaitingForReset, false, PulseEngineStatus.WaitingForReset, false);
    }

    // Compatibilidad v1.0 -> delega al generador tri-arco manteniendo liberación segura de HICON -> Icon 32x32
    public static Icon CreateStatusIcon(PulseEngineStatus status, bool isSweetSpot) =>
        CreateTriPoolIcon(status, isSweetSpot, status, isSweetSpot, status, isSweetSpot);

    // Compatibilidad v1.1 -> delega al generador tri-arco -> Icon 32x32 sin fugas GDI
    public static Icon CreateDualPoolIcon(
        PulseEngineStatus geminiStatus,
        bool geminiSweetSpot,
        PulseEngineStatus claudeStatus,
        bool claudeSweetSpot) =>
        CreateTriPoolIcon(geminiStatus, geminiSweetSpot, claudeStatus, claudeSweetSpot, PulseEngineStatus.WaitingForReset, false);

    // Estados de Gemini, Claude y Codex -> dibuja emblema tri-arco 32x32 con pulso central -> Icon sin fugas
    public static Icon CreateTriPoolIcon(
        PulseEngineStatus geminiStatus,
        bool geminiSweetSpot,
        PulseEngineStatus claudeStatus,
        bool claudeSweetSpot,
        PulseEngineStatus codexStatus,
        bool codexSweetSpot)
    {
        var geminiColor = ResolveAccentColor(geminiStatus, geminiSweetSpot, poolIndex: 0);
        var claudeColor = ResolveAccentColor(claudeStatus, claudeSweetSpot, poolIndex: 1);
        var codexColor = ResolveAccentColor(codexStatus, codexSweetSpot, poolIndex: 2);

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var bgBrush = new SolidBrush(Color.FromArgb(15, 23, 42));
            g.FillEllipse(bgBrush, 1, 1, 30, 30);

            using var gemPen = new Pen(geminiColor, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(gemPen, 3.5f, 3.5f, 25f, 25f, -135, 105);

            using var codexPen = new Pen(codexColor, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(codexPen, 3.5f, 3.5f, 25f, 25f, -15, 105);

            using var claudePen = new Pen(claudeColor, 3.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(claudePen, 3.5f, 3.5f, 25f, 25f, 105, 105);

            var pts = new PointF[]
            {
                new(7.5f, 16.5f), new(11.5f, 16.5f), new(14.0f, 10.5f),
                new(17.0f, 21.5f), new(19.5f, 14.5f), new(21.5f, 16.5f), new(24.5f, 16.5f)
            };
            using var pulsePen = new Pen(Color.FromArgb(240, 249, 255), 1.9f)
            {
                LineJoin = LineJoin.Round,
                StartCap = LineCap.Round,
                EndCap = LineCap.Round
            };
            g.DrawLines(pulsePen, pts);
        }

        var hIcon = bmp.GetHicon();
        try
        {
            using var wrapped = Icon.FromHandle(hIcon);
            return (Icon)wrapped.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    // Estado y pool (0=Gemini, 1=Claude, 2=Codex) -> asigna color semántico WCAG AA -> Color para HUD
    public static Color ResolveAccentColor(PulseEngineStatus status, bool isSweetSpot, bool isClaudePool = false) =>
        ResolveAccentColor(status, isSweetSpot, isClaudePool ? 1 : 0);

    // Estado e índice de pool -> color semántico WCAG AA -> Color para bandeja y tarjetas
    public static Color ResolveAccentColor(PulseEngineStatus status, bool isSweetSpot, int poolIndex)
    {
        if (status is PulseEngineStatus.PausedBilling or PulseEngineStatus.CircuitBreakerTripped or PulseEngineStatus.PulseFailed)
        {
            return Color.FromArgb(239, 68, 68);
        }

        if (status is PulseEngineStatus.PausedSubscription or PulseEngineStatus.PausedWeeklyFloor or PulseEngineStatus.PausedManually or PulseEngineStatus.PausedSchedule or PulseEngineStatus.PausedAutoDisabled)
        {
            return Color.FromArgb(245, 158, 11);
        }

        if (isSweetSpot || status == PulseEngineStatus.PulsedSuccessfully)
        {
            return Color.FromArgb(16, 185, 129);
        }

        return poolIndex switch
        {
            1 => Color.FromArgb(168, 85, 247),
            2 => Color.FromArgb(56, 189, 248),
            _ => Color.FromArgb(59, 130, 246)
        };
    }
}
