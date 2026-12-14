using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using AgyPulse.Core.Storage;

namespace AgyPulse.App.Tray;

public static class DynamicTrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    // Estado del motor y radar dulce -> dibuja ícono vectorial 32x32 y libera HICON temporal -> Icon sin fugas GDI
    public static Icon CreateStatusIcon(PulseEngineStatus status, bool isSweetSpot)
    {
        var accent = ResolveAccentColor(status, isSweetSpot);
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);

            using var outerBrush = new SolidBrush(Color.FromArgb(15, 23, 42));
            g.FillEllipse(outerBrush, 1, 1, 30, 30);

            using var ringPen = new Pen(accent, 3.2f);
            g.DrawEllipse(ringPen, 3, 3, 26, 26);

            using var coreBrush = new SolidBrush(accent);
            g.FillEllipse(coreBrush, 10, 10, 12, 12);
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

    // Estado del motor -> asigna color semántico WCAG AA -> Color para bandeja e indicadores
    public static Color ResolveAccentColor(PulseEngineStatus status, bool isSweetSpot)
    {
        if (status is PulseEngineStatus.PausedBilling or PulseEngineStatus.CircuitBreakerTripped or PulseEngineStatus.PulseFailed)
        {
            return Color.FromArgb(239, 68, 68); // Rojo: bloqueo crítico o disyuntor
        }

        if (status is PulseEngineStatus.PausedSubscription or PulseEngineStatus.PausedWeeklyFloor or PulseEngineStatus.PausedManually or PulseEngineStatus.PausedSchedule or PulseEngineStatus.PausedAutoDisabled)
        {
            return Color.FromArgb(245, 158, 11); // Ámbar: pausado preventivo
        }

        if (isSweetSpot || status == PulseEngineStatus.PulsedSuccessfully)
        {
            return Color.FromArgb(16, 185, 129); // Verde: pulso OK o ventana dulce
        }

        return Color.FromArgb(59, 130, 246); // Azul: reloj 5h corriendo normalmente
    }
}
