using AgyPulse.Core.Billing;
using AgyPulse.Core.Quota;
using AgyPulse.Core.Storage;

namespace AgyPulse.App.Forms;

public sealed class ControlCenterForm : Form
{
    private readonly TabControl _tabs;
    private readonly Panel _radarBanner;
    private readonly Label _radarLabel;
    private readonly Label _statusSummaryLabel;
    private readonly QuotaCardPanel _gemini5hCard;
    private readonly QuotaCardPanel _geminiWeeklyCard;
    private readonly QuotaCardPanel _claude5hCard;
    private readonly QuotaCardPanel _claudeWeeklyCard;

    private readonly Label _lockIdeLabel;
    private readonly Label _lockCliLabel;
    private readonly Label _lockEnvLabel;
    private readonly Label _lockEngineLabel;
    private readonly CheckBox _chkAutoPulse;
    private readonly CheckBox _chkAutostart;
    private readonly CheckBox _chkNotifications;
    private readonly CheckBox _chkSchedule;
    private readonly NumericUpDown _numWeeklyFloor;
    private readonly NumericUpDown _numStartHour;
    private readonly NumericUpDown _numEndHour;
    private readonly DataGridView _ledgerGrid;
    private readonly System.Windows.Forms.Timer _countdownTimer;
    private readonly MultiPoolDispatcherTab _dispatcherTab;
    private readonly ConversationsAndWorkspacesTab _workspacesTab;

    private AgyPulseState _latestState = new();
    private AgyPulseConfig _latestConfig = new();

    public event Func<Task>? RefreshClicked;
    public event Func<Task>? ForcePulseClicked;
    public event Func<int, Task>? PauseClicked;
    public event Func<Task>? ResumeClicked;
    public event Func<AgyPulseConfig, bool, Task>? SaveSettingsClicked;

    public TabControl Tabs => _tabs;

    public ControlCenterForm(Core.Cli.IAgyCliRunner? cliRunner = null)
    {
        Text = "AgyPulse — Centro de Control de Cuota 5h & Estación Antigravity";
        Size = new Size(1020, 700);
        MinimumSize = new Size(880, 580);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = DarkTheme.BgWindow;
        ForeColor = DarkTheme.TextPrimary;
        Font = new Font("Segoe UI", 9.5f);

        _tabs = new TabControl
        {
            Dock = DockStyle.Fill,
            Padding = new Point(14, 8)
        };

        // --- TAB 1: CUOTAS DUAL-POOL & RADAR DE SPRINT ---
        var tabDashboard = new TabPage("Cuotas & Radar Sprint")
        {
            BackColor = DarkTheme.BgWindow,
            ForeColor = DarkTheme.TextPrimary,
            Padding = new Padding(16)
        };

        _radarBanner = new Panel
        {
            Dock = DockStyle.Top,
            Height = 68,
            BackColor = DarkTheme.BgCard,
            Padding = new Padding(14, 10, 14, 10)
        };
        _radarLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            Font = new Font("Segoe UI", 11.5f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary,
            Text = "Evaluando ventana de 5 horas..."
        };
        _statusSummaryLabel = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 22,
            ForeColor = DarkTheme.TextMuted,
            Text = "Escudo de facturación en verificación..."
        };
        _radarBanner.Controls.Add(_statusSummaryLabel);
        _radarBanner.Controls.Add(_radarLabel);

        var cardsGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 320,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(0, 14, 0, 14)
        };
        cardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        cardsGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        cardsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        cardsGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

        _gemini5hCard = new QuotaCardPanel("Pool B · Gemini 4 (Ventana 5 Horas)");
        _geminiWeeklyCard = new QuotaCardPanel("Pool B · Gemini 4 (Límite Semanal)");
        _claude5hCard = new QuotaCardPanel("Pool C · Claude / 3P (Ventana 5 Horas)");
        _claudeWeeklyCard = new QuotaCardPanel("Pool C · Claude / 3P (Límite Semanal)");

        cardsGrid.Controls.Add(_gemini5hCard, 0, 0);
        cardsGrid.Controls.Add(_geminiWeeklyCard, 1, 0);
        cardsGrid.Controls.Add(_claude5hCard, 0, 1);
        cardsGrid.Controls.Add(_claudeWeeklyCard, 1, 1);

        var actionsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 96,
            WrapContents = true,
            Padding = new Padding(0, 8, 0, 0)
        };

        var btnRefresh = DarkTheme.CreateActionButton("Refrescar Cuota (0 tok)", DarkTheme.AccentBlue, 195);
        btnRefresh.Click += async (_, _) => await InvokeAsync(RefreshClicked);

        var btnPulse = DarkTheme.CreateActionButton("Forzar Pulso (<= 0.5%)", DarkTheme.AccentGreen, 195);
        btnPulse.Click += async (_, _) => await InvokeAsync(ForcePulseClicked);

        var btnPause1h = DarkTheme.CreateActionButton("Pausar 1 hora", Color.FromArgb(71, 85, 105), 140);
        btnPause1h.Click += async (_, _) => await InvokeAsync(PauseClicked, 60);

        var btnPause5h = DarkTheme.CreateActionButton("Pausar 5 horas", Color.FromArgb(71, 85, 105), 140);
        btnPause5h.Click += async (_, _) => await InvokeAsync(PauseClicked, 300);

        var btnResume = DarkTheme.CreateActionButton("Reanudar / Reset", DarkTheme.AccentAmber, 165);
        btnResume.Click += async (_, _) => await InvokeAsync(ResumeClicked);

        actionsFlow.Controls.AddRange([btnRefresh, btnPulse, btnPause1h, btnPause5h, btnResume]);

        tabDashboard.Controls.Add(actionsFlow);
        tabDashboard.Controls.Add(cardsGrid);
        tabDashboard.Controls.Add(_radarBanner);

        // --- TAB 2: ESCUDO DE FACTURACIÓN, CONFIGURACIÓN & LEDGER ---
        var tabShield = new TabPage("Escudo & Historial")
        {
            BackColor = DarkTheme.BgWindow,
            ForeColor = DarkTheme.TextPrimary,
            Padding = new Padding(16)
        };

        var shieldCard = new Panel
        {
            Dock = DockStyle.Top,
            Height = 132,
            BackColor = DarkTheme.BgCard,
            Padding = new Padding(14)
        };
        var shieldTitle = new Label
        {
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            Text = "Triple Candado Fail-Closed contra Créditos Pagos"
        };
        _lockIdeLabel = CreateShieldLine("Candado 1 (IDE config.json -> useAiCredits): pendiente...");
        _lockCliLabel = CreateShieldLine("Candado 2 (CLI settings.json -> useG1Credits): pendiente...");
        _lockEnvLabel = CreateShieldLine("Candado 2B (Variables API Key): pendiente...");
        _lockEngineLabel = CreateShieldLine("Candado 3 (Motor CLI): --settings {\"useG1Credits\":false} SIEMPRE ACTIVO");
        _lockEngineLabel.ForeColor = DarkTheme.AccentGreen;

        shieldCard.Controls.Add(_lockEngineLabel);
        shieldCard.Controls.Add(_lockEnvLabel);
        shieldCard.Controls.Add(_lockCliLabel);
        shieldCard.Controls.Add(_lockIdeLabel);
        shieldCard.Controls.Add(shieldTitle);

        var cfgPanel = new Panel
        {
            Dock = DockStyle.Top,
            Height = 128,
            BackColor = DarkTheme.BgCard,
            Padding = new Padding(14),
            Margin = new Padding(0, 12, 0, 12)
        };
        _chkAutoPulse = new CheckBox { Text = "Autopulso 5h activo", AutoSize = true, Location = new Point(14, 14), ForeColor = DarkTheme.TextPrimary };
        _chkAutostart = new CheckBox { Text = "Iniciar con Windows (HKCU Run)", AutoSize = true, Location = new Point(210, 14), ForeColor = DarkTheme.TextPrimary };
        _chkNotifications = new CheckBox { Text = "Alertas (respeta pantalla completa)", AutoSize = true, Location = new Point(465, 14), ForeColor = DarkTheme.TextPrimary };

        var lblFloor = new Label { Text = "Piso reserva semanal (%):", AutoSize = true, Location = new Point(14, 52), ForeColor = DarkTheme.TextMuted };
        _numWeeklyFloor = new NumericUpDown
        {
            Minimum = 5,
            Maximum = 80,
            Value = 15,
            Width = 65,
            Location = new Point(185, 49),
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary
        };

        _chkSchedule = new CheckBox { Text = "Solo franja horaria local:", AutoSize = true, Location = new Point(275, 51), ForeColor = DarkTheme.TextPrimary };
        _numStartHour = new NumericUpDown { Minimum = 0, Maximum = 23, Value = 7, Width = 54, Location = new Point(455, 49), BackColor = DarkTheme.BgInput, ForeColor = DarkTheme.TextPrimary };
        var lblTo = new Label { Text = "a", AutoSize = true, Location = new Point(515, 52), ForeColor = DarkTheme.TextMuted };
        _numEndHour = new NumericUpDown { Minimum = 0, Maximum = 23, Value = 23, Width = 54, Location = new Point(532, 49), BackColor = DarkTheme.BgInput, ForeColor = DarkTheme.TextPrimary };

        var btnSaveCfg = DarkTheme.CreateActionButton("Guardar Configuración", DarkTheme.AccentBlue, 195);
        btnSaveCfg.Location = new Point(14, 84);
        btnSaveCfg.Height = 32;
        btnSaveCfg.Click += async (_, _) =>
        {
            var updated = _latestConfig with
            {
                AutoPulseEnabled = _chkAutoPulse.Checked,
                NotificationsEnabled = _chkNotifications.Checked,
                WeeklyReserveFloor = (double)_numWeeklyFloor.Value / 100.0,
                UseActiveSchedule = _chkSchedule.Checked,
                ActiveStartHourLocal = (int)_numStartHour.Value,
                ActiveEndHourLocal = (int)_numEndHour.Value
            };
            if (SaveSettingsClicked is not null)
            {
                await InvokeAsync(() => SaveSettingsClicked.Invoke(updated, _chkAutostart.Checked));
            }
        };

        cfgPanel.Controls.AddRange([_chkAutoPulse, _chkAutostart, _chkNotifications, lblFloor, _numWeeklyFloor, _chkSchedule, _numStartHour, lblTo, _numEndHour, btnSaveCfg]);

        _ledgerGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = DarkTheme.BgInput,
            BorderStyle = BorderStyle.None,
            EnableHeadersVisualStyles = false,
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = DarkTheme.BgCard,
                ForeColor = DarkTheme.TextPrimary,
                Font = new Font("Segoe UI", 9f, FontStyle.Bold)
            },
            DefaultCellStyle = new DataGridViewCellStyle
            {
                BackColor = DarkTheme.BgInput,
                ForeColor = DarkTheme.TextPrimary,
                SelectionBackColor = Color.FromArgb(37, 99, 235),
                SelectionForeColor = Color.White
            }
        };
        _ledgerGrid.Columns.Add("Time", "Hora Local");
        _ledgerGrid.Columns.Add("Event", "Evento");
        _ledgerGrid.Columns.Add("Delta", "Delta %");
        _ledgerGrid.Columns.Add("Tokens", "Tokens");
        _ledgerGrid.Columns.Add("Clean", "Limpieza");
        _ledgerGrid.Columns.Add("Message", "Detalle");
        _ledgerGrid.Columns[0].FillWeight = 16;
        _ledgerGrid.Columns[1].FillWeight = 18;
        _ledgerGrid.Columns[2].FillWeight = 10;
        _ledgerGrid.Columns[3].FillWeight = 9;
        _ledgerGrid.Columns[4].FillWeight = 10;
        _ledgerGrid.Columns[5].FillWeight = 37;

        var spacer = new Panel { Dock = DockStyle.Top, Height = 10 };
        var spacer2 = new Panel { Dock = DockStyle.Top, Height = 10 };
        tabShield.Controls.Add(_ledgerGrid);
        tabShield.Controls.Add(spacer2);
        tabShield.Controls.Add(cfgPanel);
        tabShield.Controls.Add(spacer);
        tabShield.Controls.Add(shieldCard);

        _dispatcherTab = new MultiPoolDispatcherTab();
        _workspacesTab = new ConversationsAndWorkspacesTab(cliRunner ?? new Core.Cli.ProcessAgyCliRunner());
        _workspacesTab.WorkspaceSelectedForDispatcher += wsPath =>
        {
            _dispatcherTab.SetWorkspace(wsPath);
            _tabs.SelectedTab = _dispatcherTab;
        };

        _tabs.TabPages.Add(tabDashboard);
        _tabs.TabPages.Add(tabShield);
        _tabs.TabPages.Add(_dispatcherTab);
        _tabs.TabPages.Add(_workspacesTab);
        Controls.Add(_tabs);

        _countdownTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _countdownTimer.Tick += (_, _) => RefreshCountdownsOnly();
        _countdownTimer.Start();

        HandleCreated += (_, _) => DarkTheme.ApplyDarkTitleBar(this);
    }

    // Estado, configuración, candados y ledger -> hidrata todas las tarjetas y tabla en hilo UI -> vista actualizada
    public void BindData(
        AgyPulseState state,
        AgyPulseConfig config,
        BillingProbeSnapshot probe,
        IReadOnlyList<PulseLedgerEntry> recentLedger,
        bool autostartEnabled)
    {
        if (IsDisposed)
        {
            return;
        }

        _latestState = state;
        _latestConfig = config;

        _chkAutoPulse.Checked = config.AutoPulseEnabled;
        _chkAutostart.Checked = autostartEnabled;
        _chkNotifications.Checked = config.NotificationsEnabled;
        _chkSchedule.Checked = config.UseActiveSchedule;
        _numWeeklyFloor.Value = Math.Clamp((decimal)Math.Round(config.WeeklyReserveFloor * 100.0), 5, 80);
        _numStartHour.Value = Math.Clamp(config.ActiveStartHourLocal, 0, 23);
        _numEndHour.Value = Math.Clamp(config.ActiveEndHourLocal, 0, 23);

        UpdateBillingLockLabels(probe);
        RefreshCountdownsOnly();
        _dispatcherTab.UpdateQuota(state.LastQuotaSnapshot);
        _workspacesTab.RefreshWorkspaces(config.WorkspaceRoots);

        _ledgerGrid.Rows.Clear();
        foreach (var item in recentLedger)
        {
            _ledgerGrid.Rows.Add(
                item.TimestampUtc.ToLocalTime().ToString("dd/MM HH:mm:ss"),
                item.EventType,
                item.DeltaFraction.HasValue ? $"{item.DeltaFraction.Value * 100.0:F2}%" : "-",
                item.TotalTokens?.ToString() ?? "-",
                item.CleanupSucceeded.HasValue ? (item.CleanupSucceeded.Value ? "OK" : "Cola") : "-",
                item.Message);
        }
    }

    // Reloj local cada 1s (0 tokens) -> recalcula cuentas regresivas visuales y tarjetas de cuota -> HUD fluido
    private void RefreshCountdownsOnly()
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var snap = _latestState.LastQuotaSnapshot;
        var g5 = snap?.GeminiFiveHour;
        var gw = snap?.GeminiWeekly;
        var c5 = snap?.ThirdPartyFiveHour;
        var cw = snap?.ThirdPartyWeekly;

        var assessment = SprintWindowAdvisor.Assess(g5, nowUtc, _latestConfig.SweetSpotMinutesThreshold);
        _radarLabel.Text = _latestState.LastStatus switch
        {
            PulseEngineStatus.PausedBilling => $"BLOQUEADO POR ESCUDO: {_latestState.LastBillingSummary}",
            PulseEngineStatus.CircuitBreakerTripped => _latestState.CircuitBreakerReason ?? "Disyuntor activado (> 0.5%).",
            _ => assessment.Headline
        };
        _radarLabel.ForeColor = Tray.DynamicTrayIconFactory.ResolveAccentColor(_latestState.LastStatus, assessment.IsSweetSpot);
        _statusSummaryLabel.Text = $"Estado: {_latestState.LastStatus} | {_latestState.LastBillingSummary} | Próximo check: {_latestState.NextScheduledCheckUtc?.ToLocalTime().ToString("HH:mm:ss") ?? "-"}";

        _gemini5hCard.UpdateBucket(g5, nowUtc, DarkTheme.AccentGreen);
        _geminiWeeklyCard.UpdateBucket(gw, nowUtc, DarkTheme.AccentBlue);
        _claude5hCard.UpdateBucket(c5, nowUtc, Color.FromArgb(168, 85, 247));
        _claudeWeeklyCard.UpdateBucket(cw, nowUtc, Color.FromArgb(139, 92, 246));
    }

    // Snapshot de sondeo local -> colorea semáforo de los candados de facturación -> diagnóstico inmediato
    private void UpdateBillingLockLabels(BillingProbeSnapshot probe)
    {
        var ideOk = (!probe.IdeConfigExists || probe.IdeConfigValidJson) && probe.IdeUseAiCredits != true;
        _lockIdeLabel.Text = !probe.IdeConfigValidJson
            ? "Candado 1 (IDE config.json): CORRUPTO -> BLOQUEADO"
            : $"Candado 1 (IDE config.json -> useAiCredits): {(probe.IdeUseAiCredits == true ? "TRUE -> BLOQUEADO" : "False (Seguro)")}";
        _lockIdeLabel.ForeColor = ideOk ? DarkTheme.AccentGreen : DarkTheme.AccentRed;

        var cliOk = (!probe.CliSettingsExists || probe.CliSettingsValidJson) && probe.CliUseG1Credits != true;
        _lockCliLabel.Text = !probe.CliSettingsValidJson
            ? "Candado 2 (CLI settings.json): CORRUPTO -> BLOQUEADO"
            : $"Candado 2 (CLI settings.json -> useG1Credits): {(probe.CliUseG1Credits == true ? "TRUE -> BLOQUEADO" : "False / Ausente (Seguro)")}";
        _lockCliLabel.ForeColor = cliOk ? DarkTheme.AccentGreen : DarkTheme.AccentRed;

        var envOk = probe.ActivePaidEnvVarNames.Count == 0;
        _lockEnvLabel.Text = envOk
            ? "Candado 2B (Variables API Key): Ninguna activa (Seguro)"
            : $"Candado 2B (Variables API Key): ACTIVAS ({string.Join(", ", probe.ActivePaidEnvVarNames)}) -> BLOQUEADO";
        _lockEnvLabel.ForeColor = envOk ? DarkTheme.AccentGreen : DarkTheme.AccentRed;
    }

    private static Label CreateShieldLine(string text) => new()
    {
        Dock = DockStyle.Top,
        Height = 22,
        Text = text,
        ForeColor = DarkTheme.TextMuted
    };

    private static async Task InvokeAsync(Func<Task>? handler)
    {
        if (handler is null)
        {
            return;
        }

        try
        {
            await handler.Invoke();
        }
        catch
        {
            // Protege hilo STA frente a excepciones transitorias en callbacks de botones.
        }
    }

    private static async Task InvokeAsync(Func<int, Task>? handler, int arg)
    {
        if (handler is null)
        {
            return;
        }

        try
        {
            await handler.Invoke(arg);
        }
        catch
        {
            // Protege hilo STA frente a excepciones transitorias en callbacks de botones.
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _countdownTimer.Stop();
            _countdownTimer.Dispose();
        }

        base.Dispose(disposing);
    }
}

public sealed class QuotaCardPanel : Panel
{
    private readonly Label _titleLabel;
    private readonly Label _percentLabel;
    private readonly Label _resetLabel;
    private readonly Panel _barTrack;
    private readonly Panel _barFill;

    public string DisplayedPercentText => _percentLabel.Text;

    public QuotaCardPanel(string title)
    {
        Dock = DockStyle.Fill;
        Margin = new Padding(6);
        Padding = new Padding(14);
        BackColor = DarkTheme.BgCard;

        _titleLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 24,
            Text = title,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
            ForeColor = DarkTheme.TextMuted
        };

        _percentLabel = new Label
        {
            Dock = DockStyle.Top,
            Height = 42,
            Text = "-- %",
            Font = new Font("Segoe UI", 20f, FontStyle.Bold),
            ForeColor = DarkTheme.TextPrimary
        };

        _barTrack = new Panel
        {
            Dock = DockStyle.Top,
            Height = 10,
            BackColor = DarkTheme.BgInput
        };
        _barFill = new Panel
        {
            Dock = DockStyle.Left,
            Width = 0,
            BackColor = DarkTheme.AccentBlue
        };
        _barTrack.Controls.Add(_barFill);

        _resetLabel = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            Text = "Sin datos aún",
            ForeColor = DarkTheme.TextMuted,
            Font = new Font("Segoe UI", 8.8f)
        };

        Controls.Add(_resetLabel);
        Controls.Add(_barTrack);
        Controls.Add(_percentLabel);
        Controls.Add(_titleLabel);
    }

    // Bucket de cuota y hora UTC -> actualiza porcentaje, barra proporcional y hora local de reset -> tarjeta viva
    public void UpdateBucket(QuotaBucket? bucket, DateTimeOffset nowUtc, Color defaultAccent)
    {
        if (bucket is null)
        {
            _percentLabel.Text = "N/D";
            _barFill.Width = 0;
            _resetLabel.Text = "Bucket no reportado por agy usage.";
            return;
        }

        if (bucket.Disabled)
        {
            _percentLabel.Text = "DESHABILITADO";
            _percentLabel.ForeColor = DarkTheme.TextMuted;
            _barFill.Width = 0;
            _resetLabel.Text = bucket.Description;
            return;
        }

        var pct = bucket.RemainingPercent;
        _percentLabel.Text = $"{pct:F1}%";
        _percentLabel.ForeColor = pct <= 10.0 ? DarkTheme.AccentRed : DarkTheme.TextPrimary;
        _barFill.BackColor = pct <= 10.0 ? DarkTheme.AccentRed : (pct <= 25.0 ? DarkTheme.AccentAmber : defaultAccent);
        _barFill.Width = Math.Max(0, (int)Math.Round(_barTrack.Width * (pct / 100.0)));

        if (bucket.ResetTimeUtc.HasValue)
        {
            var remaining = bucket.ResetTimeUtc.Value - nowUtc;
            var countdown = remaining > TimeSpan.Zero ? SprintWindowAdvisor.FormatDuration(remaining) : "inminente";
            _resetLabel.Text = $"Reinicia en {countdown} ({bucket.ResetTimeUtc.Value.ToLocalTime():dd/MM HH:mm:ss})";
        }
        else
        {
            _resetLabel.Text = "Reloj en reposo (sin consumo activo en esta ventana).";
        }
    }
}
