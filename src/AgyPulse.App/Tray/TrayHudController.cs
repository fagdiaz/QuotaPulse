using AgyPulse.Core.Pulse;
using AgyPulse.Core.Quota;
using AgyPulse.Core.Storage;
using AgyPulse.Core.SystemInfo;

namespace AgyPulse.App.Tray;

public sealed class TrayHudController : IDisposable
{
    private const int MaxNotifyIconTextLength = 63;

    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _headerItem;
    private readonly ToolStripMenuItem _autostartItem;
    private Icon? _currentIcon;
    private bool _disposed;

    public event EventHandler? OpenControlCenterRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler? ForcePulseRequested;
    public event EventHandler<int>? PauseMinutesRequested;
    public event EventHandler? ResumeRequested;
    public event EventHandler? ToggleAutostartRequested;
    public event EventHandler? ExitRequested;

    public TrayHudController(bool autostartEnabled)
    {
        _menu = new ContextMenuStrip();
        _headerItem = new ToolStripMenuItem("AgyPulse · Iniciando...") { Enabled = false };
        _autostartItem = new ToolStripMenuItem("Iniciar con Windows")
        {
            Checked = autostartEnabled,
            CheckOnClick = false
        };
        _autostartItem.Click += (_, _) => ToggleAutostartRequested?.Invoke(this, EventArgs.Empty);

        var openItem = new ToolStripMenuItem("Abrir Centro de Control", null, (_, _) => OpenControlCenterRequested?.Invoke(this, EventArgs.Empty));
        openItem.Font = new Font(openItem.Font, FontStyle.Bold);

        _menu.Items.Add(_headerItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(openItem);
        _menu.Items.Add(new ToolStripMenuItem("Refrescar cuota ahora (0 tokens)", null, (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(new ToolStripMenuItem("Forzar pulso manual (<= 0.5%)", null, (_, _) => ForcePulseRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Pausar 1 hora", null, (_, _) => PauseMinutesRequested?.Invoke(this, 60)));
        _menu.Items.Add(new ToolStripMenuItem("Pausar 5 horas", null, (_, _) => PauseMinutesRequested?.Invoke(this, 300)));
        _menu.Items.Add(new ToolStripMenuItem("Reanudar / Reset Disyuntor", null, (_, _) => ResumeRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_autostartItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Salir de AgyPulse", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty)));

        _currentIcon = DynamicTrayIconFactory.CreateStatusIcon(PulseEngineStatus.Unknown, isSweetSpot: false);
        _notifyIcon = new NotifyIcon
        {
            Icon = _currentIcon,
            Text = "AgyPulse · Iniciando...",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => OpenControlCenterRequested?.Invoke(this, EventArgs.Empty);
    }

    // Estado de evaluación y config -> actualiza ícono, tooltip <=63 chars y emite aviso solo fuera de full-screen
    public void UpdateFromState(AgyPulseState state, AgyPulseConfig config, bool autostartEnabled, bool notifyUser = false)
    {
        if (_disposed)
        {
            return;
        }

        _autostartItem.Checked = autostartEnabled;
        var g5 = state.LastQuotaSnapshot?.GeminiFiveHour;
        var assessment = SprintWindowAdvisor.Assess(g5, DateTimeOffset.UtcNow, config.SweetSpotMinutesThreshold);

        var nextIcon = DynamicTrayIconFactory.CreateStatusIcon(state.LastStatus, assessment.IsSweetSpot);
        var oldIcon = _currentIcon;
        _currentIcon = nextIcon;
        _notifyIcon.Icon = nextIcon;
        oldIcon?.Dispose();

        var tooltip = BuildSafeTooltip(state, g5, assessment);
        _notifyIcon.Text = tooltip;
        _headerItem.Text = tooltip;

        if (notifyUser && config.NotificationsEnabled && !FullScreenDetector.IsFullScreenOrBusy())
        {
            var tipIcon = state.LastStatus is PulseEngineStatus.PausedBilling or PulseEngineStatus.CircuitBreakerTripped
                ? ToolTipIcon.Warning
                : ToolTipIcon.Info;
            var safeBody = string.IsNullOrWhiteSpace(state.LastStatusMessage)
                ? $"Estado actual: {state.LastStatus}"
                : state.LastStatusMessage;
            _notifyIcon.ShowBalloonTip(3500, "AgyPulse", safeBody, tipIcon);
        }
    }

    // Estado y bucket 5h -> formatea resumen compacto respetando límite Windows de 63 caracteres -> string seguro
    public static string BuildSafeTooltip(AgyPulseState state, QuotaBucket? fiveHour, SprintWindowAssessment assessment)
    {
        string raw;
        if (state.LastStatus == PulseEngineStatus.PausedBilling)
        {
            raw = "AgyPulse · BLOQUEADO (Créditos pagos)";
        }
        else if (state.LastStatus == PulseEngineStatus.CircuitBreakerTripped)
        {
            raw = "AgyPulse · DISYUNTOR (>0.5% delta)";
        }
        else if (fiveHour is not null && !fiveHour.Disabled)
        {
            var countdown = assessment.TimeUntilReset.HasValue
                ? SprintWindowAdvisor.FormatDuration(assessment.TimeUntilReset.Value)
                : "listo";
            var prefix = assessment.IsSweetSpot ? "⚡ " : string.Empty;
            raw = $"{prefix}AgyPulse · 5h: {fiveHour.RemainingPercent:F0}% ({countdown})";
        }
        else
        {
            raw = $"AgyPulse · {state.LastStatus}";
        }

        return raw.Length <= MaxNotifyIconTextLength ? raw : raw[..MaxNotifyIconTextLength];
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _notifyIcon.Visible = false;
        _notifyIcon.Dispose();
        _menu.Dispose();
        _currentIcon?.Dispose();
    }
}
