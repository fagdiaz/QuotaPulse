using QuotaPulse.App.Forms;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using QuotaPulse.Core.SystemInfo;

namespace QuotaPulse.App.Tray;

public sealed class TrayHudController : IDisposable
{
    private const int MaxNotifyIconTextLength = 63;

    private readonly NotifyIcon _notifyIcon;
    private readonly ContextMenuStrip _menu;
    private readonly ToolStripMenuItem _headerItem;
    private readonly ToolStripMenuItem _plansItem;
    private readonly ToolStripMenuItem _autostartItem;
    private Icon? _currentIcon;
    private bool _disposed;

    public event EventHandler? OpenControlCenterRequested;
    public event EventHandler? RefreshRequested;
    public event EventHandler<PoolTarget>? ForcePulseRequested;
    public event EventHandler<int>? PauseMinutesRequested;
    public event EventHandler? ResumeRequested;
    public event EventHandler? ToggleAutostartRequested;
    public event EventHandler? ExitRequested;

    public TrayHudController(bool autostartEnabled)
    {
        _menu = new ContextMenuStrip
        {
            Renderer = new DarkToolStripRenderer(),
            BackColor = DarkTheme.BgSidebar,
            ForeColor = DarkTheme.TextPrimary,
            ShowImageMargin = true
        };
        _headerItem = new ToolStripMenuItem("QuotaPulse v2.0 · Iniciando...") { Enabled = false };
        _plansItem = new ToolStripMenuItem("Planes: detectando...") { Enabled = false };
        _autostartItem = new ToolStripMenuItem("Iniciar con Windows")
        {
            Checked = autostartEnabled,
            CheckOnClick = false
        };
        _autostartItem.Click += (_, _) => ToggleAutostartRequested?.Invoke(this, EventArgs.Empty);

        var openItem = new ToolStripMenuItem("Abrir Centro de Control", null, (_, _) => OpenControlCenterRequested?.Invoke(this, EventArgs.Empty))
        {
            Font = DarkTheme.FontSubheading
        };

        _menu.Items.Add(_headerItem);
        _menu.Items.Add(_plansItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(openItem);
        _menu.Items.Add(new ToolStripMenuItem("Refrescar cuotas ahora (0 tokens)", null, (_, _) => RefreshRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(new ToolStripMenuItem("Forzar pulso Gemini (<= 0.5%)", null, (_, _) => ForcePulseRequested?.Invoke(this, PoolTarget.Gemini)));
        _menu.Items.Add(new ToolStripMenuItem("Forzar pulso Claude (<= 0.5%)", null, (_, _) => ForcePulseRequested?.Invoke(this, PoolTarget.Claude)));
        _menu.Items.Add(new ToolStripMenuItem("Forzar pulso Codex (<= 2%)", null, (_, _) => ForcePulseRequested?.Invoke(this, PoolTarget.Codex)));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Pausar 1 hora", null, (_, _) => PauseMinutesRequested?.Invoke(this, 60)));
        _menu.Items.Add(new ToolStripMenuItem("Pausar 5 horas", null, (_, _) => PauseMinutesRequested?.Invoke(this, 300)));
        _menu.Items.Add(new ToolStripMenuItem("Reanudar / Reset Disyuntores", null, (_, _) => ResumeRequested?.Invoke(this, EventArgs.Empty)));
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(_autostartItem);
        _menu.Items.Add(new ToolStripSeparator());
        _menu.Items.Add(new ToolStripMenuItem("Salir de QuotaPulse", null, (_, _) => ExitRequested?.Invoke(this, EventArgs.Empty)));

        _currentIcon = DynamicTrayIconFactory.CreateTriPoolIcon(
            PulseEngineStatus.Unknown, false,
            PulseEngineStatus.Unknown, false,
            PulseEngineStatus.Unknown, false);
        _notifyIcon = new NotifyIcon
        {
            Icon = _currentIcon,
            Text = "QuotaPulse · Iniciando...",
            ContextMenuStrip = _menu,
            Visible = true
        };
        _notifyIcon.DoubleClick += (_, _) => OpenControlCenterRequested?.Invoke(this, EventArgs.Empty);
    }

    // Estado tri-pool y config -> actualiza ícono tri-arco, planes activos, tooltip <=63 chars y alerta -> HUD
    public void UpdateFromState(QuotaPulseState state, QuotaPulseConfig config, bool autostartEnabled, bool notifyUser = false)
    {
        if (_disposed)
        {
            return;
        }

        _autostartItem.Checked = autostartEnabled;
        var nowUtc = DateTimeOffset.UtcNow;
        var g5 = state.LastQuotaSnapshot?.GeminiFiveHour;
        var c5 = state.LastQuotaSnapshot?.ThirdPartyFiveHour;
        var x5 = state.LastQuotaSnapshot?.CodexFiveHour;
        var gState = state.GetEffectiveGeminiState();
        var cState = state.GetEffectiveClaudeState();
        var xState = state.GetEffectiveCodexState();

        var gAssess = SprintWindowAdvisor.Assess(g5, nowUtc, config.SweetSpotMinutesThreshold);
        var cAssess = SprintWindowAdvisor.Assess(c5, nowUtc, config.SweetSpotMinutesThreshold);
        var xAssess = SprintWindowAdvisor.Assess(x5, nowUtc, config.SweetSpotMinutesThreshold);

        var nextIcon = DynamicTrayIconFactory.CreateTriPoolIcon(
            gState.LastStatus, gAssess.IsSweetSpot,
            cState.LastStatus, cAssess.IsSweetSpot,
            xState.LastStatus, xAssess.IsSweetSpot);
        var oldIcon = _currentIcon;
        _currentIcon = nextIcon;
        _notifyIcon.Icon = nextIcon;
        oldIcon?.Dispose();

        var tooltip = BuildSafeTooltip(state, g5, gAssess);
        _notifyIcon.Text = tooltip;
        _headerItem.Text = tooltip;
        _plansItem.Text = $"Planes: {state.AntigravityPlan?.PlanName ?? "AGY N/D"} · {state.CodexPlan?.PlanName ?? "Codex N/D"}";

        if (notifyUser && config.NotificationsEnabled && !FullScreenDetector.IsFullScreenOrBusy())
        {
            var tipIcon = state.LastStatus is PulseEngineStatus.PausedBilling or PulseEngineStatus.CircuitBreakerTripped
                ? ToolTipIcon.Warning
                : ToolTipIcon.Info;
            var safeBody = string.IsNullOrWhiteSpace(state.LastStatusMessage)
                ? $"Estado actual: {state.LastStatus}"
                : state.LastStatusMessage;
            _notifyIcon.ShowBalloonTip(3500, "QuotaPulse", safeBody, tipIcon);
        }
    }

    // Estado multi-proveedor -> formatea resumen compacto respetando límite Windows de 63 caracteres -> string
    public static string BuildSafeTooltip(QuotaPulseState state, QuotaBucket? fiveHour, SprintWindowAssessment assessment)
    {
        string raw;
        if (state.LastStatus == PulseEngineStatus.PausedBilling)
        {
            raw = "QuotaPulse · BLOQUEADO (Créditos pagos)";
        }
        else if (state.LastStatus == PulseEngineStatus.CircuitBreakerTripped)
        {
            raw = "QuotaPulse · DISYUNTOR ACTIVADO";
        }
        else if (fiveHour is not null && !fiveHour.Disabled)
        {
            var countdown = assessment.TimeUntilReset.HasValue
                ? SprintWindowAdvisor.FormatDuration(assessment.TimeUntilReset.Value)
                : "listo";
            var claudeW = state.LastQuotaSnapshot?.ThirdPartyWeekly;
            var codex5 = state.LastQuotaSnapshot?.CodexFiveHour;
            var claudeTag = claudeW is not null ? $" C:{claudeW.RemainingPercent:F0}%" : string.Empty;
            var codexTag = codex5 is not null && !codex5.Disabled ? $" X:{codex5.RemainingPercent:F0}%" : string.Empty;
            var prefix = assessment.IsSweetSpot ? "⚡ " : string.Empty;
            raw = $"{prefix}QuotaPulse · G:{fiveHour.RemainingPercent:F0}%({countdown}){claudeTag}{codexTag}";
        }
        else if (state.LastQuotaSnapshot?.CodexFiveHour is { } x5 && !x5.Disabled)
        {
            raw = $"QuotaPulse · Codex:{x5.RemainingPercent:F0}% ({state.CodexPlan?.PlanName ?? "Plus"})";
        }
        else
        {
            raw = $"QuotaPulse · {state.LastStatus}";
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
