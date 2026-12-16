using QuotaPulse.App.Tray;
using QuotaPulse.Core.Autostart;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Ipc;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;

namespace QuotaPulse.App.Forms;

public sealed class ControlCenterForm : Form
{
    private readonly Panel _contentHost;
    private readonly Panel _toastBar;
    private readonly Label _toastLabel;
    private readonly System.Windows.Forms.Timer _toastHideTimer;
    private readonly System.Windows.Forms.Timer _countdownTimer;

    private readonly List<SidebarNavButton> _navButtons = [];
    private readonly List<Control> _views = [];
    private readonly Label _sidebarGeminiPill;
    private readonly Label _sidebarClaudePill;
    private readonly Label _sidebarCodexPill;
    private readonly Label _sidebarPlansLabel;
    private readonly Label _sidebarServicePill;
    private readonly Label _sidebarShieldBadge;

    private readonly Panel _serviceStatusBanner;
    private readonly Label _serviceStatusLabel;
    private readonly Button _btnStartService;
    private readonly Button _btnRestartService;
    private readonly Button _btnStopService;

    private readonly Label _radarHeadline;
    private readonly Label _radarSubtitle;
    private readonly PoolClockCard _geminiClockCard;
    private readonly PoolClockCard _claudeClockCard;
    private readonly PoolClockCard _codexClockCard;

    private readonly Label _lockIdeLabel;
    private readonly Label _lockCliLabel;
    private readonly Label _lockEnvLabel;
    private readonly Label _lockEngineLabel;
    private readonly Label _lockCodexAuthLabel;
    private readonly Label _lockCodexEnvLabel;
    private readonly Label _lockCodexPlanLabel;

    private readonly CheckBox _chkAutoPulse;
    private readonly CheckBox _chkGeminiPool;
    private readonly CheckBox _chkClaudePool;
    private readonly CheckBox _chkCodexPool;
    private readonly CheckBox _chkAutostart;
    private readonly CheckBox _chkNotifications;
    private readonly CheckBox _chkSchedule;
    private readonly NumericUpDown _numWeeklyFloor;
    private readonly NumericUpDown _numTargetPulsePct;
    private readonly NumericUpDown _numBreakerMaxPct;
    private readonly NumericUpDown _numStartHour;
    private readonly NumericUpDown _numEndHour;
    private readonly DataGridView _ledgerGrid;

    private readonly MultiPoolDispatcherView _dispatcherView;
    private readonly ConversationsAndWorkspacesView _workspacesView;
    private readonly Icon _ownedFormIcon;

    private QuotaPulseState _latestState = new();
    private QuotaPulseConfig _latestConfig = new();

    public event Func<Task>? RefreshClicked;
    public event Func<PoolTarget, Task>? ForcePulseClicked;
    public event Func<int, Task>? PauseClicked;
    public event Func<Task>? ResumeClicked;
    public event Func<QuotaPulseConfig, bool, Task>? SaveSettingsClicked;
    public event Func<Task>? StartServiceClicked;
    public event Func<Task>? StopServiceClicked;
    public event Func<Task>? RestartServiceClicked;

    public int ViewCount => _views.Count;
    public PoolClockCard GeminiClockCard => _geminiClockCard;
    public PoolClockCard ClaudeClockCard => _claudeClockCard;
    public PoolClockCard CodexClockCard => _codexClockCard;
    public string ServiceStatusText => _serviceStatusLabel.Text;
    public bool IsStartServiceButtonEnabled => _btnStartService.Enabled;
    public bool IsStopServiceButtonEnabled => _btnStopService.Enabled;

    public ControlCenterForm(IAgyCliRunner? cliRunner = null)
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "QuotaPulse v2.1 — Centro de Control Visual (Servicio Independiente)";
        Size = new Size(1240, 760);
        MinimumSize = new Size(980, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = DarkTheme.BgWindow;
        ForeColor = DarkTheme.TextPrimary;
        Font = DarkTheme.FontBody;

        _ownedFormIcon = DynamicTrayIconFactory.LoadBrandedAppIcon();
        Icon = _ownedFormIcon;

        var shell = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = DarkTheme.BgWindow,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 224f));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        // --- BARRA LATERAL MODERNA ---
        var sidebar = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = DarkTheme.BgSidebar,
            Padding = new Padding(12, 16, 12, 14)
        };

        var brandPanel = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = DarkTheme.BgSidebar };
        var brandTitle = new Label
        {
            Text = "QuotaPulse",
            Font = DarkTheme.FontBrand,
            ForeColor = DarkTheme.TextPrimary,
            AutoSize = true,
            Location = new Point(4, 2)
        };
        var brandVersion = new Label
        {
            Text = "v2.1 · Cliente Visual IPC",
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.AccentCyan,
            AutoSize = true,
            Location = new Point(5, 30)
        };
        brandPanel.Controls.AddRange([brandTitle, brandVersion]);

        var navPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 216,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            BackColor = DarkTheme.BgSidebar,
            Padding = new Padding(0, 12, 0, 0)
        };

        var livePillsPanel = new RoundedCardPanel
        {
            Dock = DockStyle.Bottom,
            Height = 190,
            FillColor = Color.FromArgb(18, 27, 46),
            BorderColor = DarkTheme.BorderSubtle,
            Padding = new Padding(10)
        };
        var pillsTitle = new Label
        {
            Text = "SERVICIO & CUOTAS EN VIVO",
            Dock = DockStyle.Top,
            Height = 18,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.TextMuted,
            BackColor = Color.FromArgb(18, 27, 46)
        };
        _sidebarServicePill = new Label
        {
            Text = "● Servicio: verificando...",
            Dock = DockStyle.Top,
            Height = 22,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.AccentAmber,
            BackColor = Color.FromArgb(18, 27, 46)
        };
        _sidebarPlansLabel = new Label
        {
            Text = "AGY: detectando · Codex: ...",
            Dock = DockStyle.Top,
            Height = 22,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.AccentCyan,
            BackColor = Color.FromArgb(18, 27, 46)
        };
        _sidebarGeminiPill = new Label
        {
            Text = "● Gemini: cargando...",
            Dock = DockStyle.Top,
            Height = 22,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.AccentGreen,
            BackColor = Color.FromArgb(18, 27, 46)
        };
        _sidebarClaudePill = new Label
        {
            Text = "● Claude: cargando...",
            Dock = DockStyle.Top,
            Height = 22,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.AccentViolet,
            BackColor = Color.FromArgb(18, 27, 46)
        };
        _sidebarCodexPill = new Label
        {
            Text = "● Codex: cargando...",
            Dock = DockStyle.Top,
            Height = 22,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.AccentCyan,
            BackColor = Color.FromArgb(18, 27, 46)
        };
        _sidebarShieldBadge = new Label
        {
            Text = "Escudos: verificando",
            Dock = DockStyle.Bottom,
            Height = 22,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.AccentGreen,
            BackColor = Color.FromArgb(18, 27, 46)
        };
        livePillsPanel.Controls.Add(_sidebarShieldBadge);
        livePillsPanel.Controls.Add(_sidebarCodexPill);
        livePillsPanel.Controls.Add(_sidebarClaudePill);
        livePillsPanel.Controls.Add(_sidebarGeminiPill);
        livePillsPanel.Controls.Add(_sidebarPlansLabel);
        livePillsPanel.Controls.Add(_sidebarServicePill);
        livePillsPanel.Controls.Add(pillsTitle);

        sidebar.Controls.Add(livePillsPanel);
        sidebar.Controls.Add(navPanel);
        sidebar.Controls.Add(brandPanel);

        // --- CONTENEDOR PRINCIPAL DERECHO ---
        var rightArea = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow };

        _toastBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            BackColor = Color.FromArgb(20, 83, 45),
            Visible = false,
            Padding = new Padding(16, 6, 16, 4)
        };
        _toastLabel = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = DarkTheme.TextPrimary,
            Font = DarkTheme.FontSubheading,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _toastBar.Controls.Add(_toastLabel);

        // --- BANNER PERMANENTE DE ESTADO DEL SERVICIO HEADLESS ---
        _serviceStatusBanner = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Color.FromArgb(24, 34, 54),
            Padding = new Padding(14, 6, 12, 6)
        };
        var serviceBtnFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            BackColor = Color.Transparent,
            Margin = Padding.Empty,
            Padding = Padding.Empty
        };
        _btnStartService = DarkTheme.CreateActionButton("Iniciar Servicio", DarkTheme.AccentGreen, 118);
        _btnStartService.Height = 30;
        _btnStartService.Margin = new Padding(6, 1, 0, 0);
        _btnStartService.Click += async (_, _) =>
        {
            if (StartServiceClicked is not null)
            {
                var ok = await InvokeAsync(StartServiceClicked);
                ShowToast(ok ? "Servicio QuotaPulse iniciado y activo." : "No se pudo iniciar el servicio QuotaPulse.");
            }
        };
        _btnRestartService = DarkTheme.CreateActionButton("Reiniciar", DarkTheme.AccentBlue, 90);
        _btnRestartService.Height = 30;
        _btnRestartService.Margin = new Padding(6, 1, 0, 0);
        _btnRestartService.Click += async (_, _) =>
        {
            if (RestartServiceClicked is not null)
            {
                var ok = await InvokeAsync(RestartServiceClicked);
                ShowToast(ok ? "Servicio QuotaPulse reiniciado." : "No se pudo reiniciar el servicio QuotaPulse.");
            }
        };
        _btnStopService = DarkTheme.CreateActionButton("Detener", DarkTheme.AccentRed, 86);
        _btnStopService.Height = 30;
        _btnStopService.Margin = new Padding(6, 1, 0, 0);
        _btnStopService.Click += async (_, _) =>
        {
            if (StopServiceClicked is not null)
            {
                var ok = await InvokeAsync(StopServiceClicked);
                ShowToast(ok ? "Servicio QuotaPulse detenido." : "No se pudo detener el servicio QuotaPulse.");
            }
        };
        serviceBtnFlow.Controls.AddRange([_btnStartService, _btnRestartService, _btnStopService]);

        _serviceStatusLabel = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = DarkTheme.AccentAmber,
            Font = DarkTheme.FontSubheading,
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true,
            Text = "● SERVICIO: consultando estado del motor en segundo plano..."
        };
        _serviceStatusBanner.Controls.Add(_serviceStatusLabel);
        _serviceStatusBanner.Controls.Add(serviceBtnFlow);

        _contentHost = new Panel { Dock = DockStyle.Fill, BackColor = DarkTheme.BgWindow };
        rightArea.Controls.Add(_contentHost);
        rightArea.Controls.Add(_toastBar);
        rightArea.Controls.Add(_serviceStatusBanner);

        // --- VISTA 1: DASHBOARD & RELOJES EN VIVO (GEMINI + CLAUDE + CODEX) ---
        var viewDashboard = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = DarkTheme.BgWindow,
            Padding = new Padding(18, 14, 18, 16)
        };

        var radarCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 76,
            Padding = new Padding(16, 12, 16, 10)
        };
        _radarHeadline = new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            AutoEllipsis = true,
            Font = DarkTheme.FontHeading,
            ForeColor = DarkTheme.TextPrimary,
            BackColor = DarkTheme.BgCard,
            Text = "Evaluando relojes 5h/semanal y planes vigentes (Antigravity + Codex)..."
        };
        _radarSubtitle = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 22,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.TextMuted,
            BackColor = DarkTheme.BgCard,
            Text = "Escudos de facturación en verificación..."
        };
        radarCard.Controls.Add(_radarSubtitle);
        radarCard.Controls.Add(_radarHeadline);

        var clocksGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 456,
            ColumnCount = 3,
            RowCount = 1,
            BackColor = DarkTheme.BgWindow,
            Padding = new Padding(0, 12, 0, 12)
        };
        clocksGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.34f));
        clocksGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        clocksGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.33f));
        clocksGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        _geminiClockCard = new PoolClockCard("Gemini 4", DarkTheme.AccentGreen, "Pulso Gemini", poolIndex: 0);
        _geminiClockCard.PulsePoolClicked += async () =>
        {
            ShowToast("Ejecutando pulso manual Gemini (<= 0.5%)...");
            await InvokeAsync(ForcePulseClicked, PoolTarget.Gemini);
        };

        _claudeClockCard = new PoolClockCard("Claude / 3P", DarkTheme.AccentViolet, "Pulso Claude", poolIndex: 1);
        _claudeClockCard.PulsePoolClicked += async () =>
        {
            ShowToast("Ejecutando pulso manual Claude (<= 0.5%)...");
            await InvokeAsync(ForcePulseClicked, PoolTarget.Claude);
        };

        _codexClockCard = new PoolClockCard("Codex (OpenAI)", DarkTheme.AccentCyan, "Pulso Codex", poolIndex: 2);
        _codexClockCard.PulsePoolClicked += async () =>
        {
            ShowToast("Ejecutando pulso manual Codex --ephemeral...");
            await InvokeAsync(ForcePulseClicked, PoolTarget.Codex);
        };

        clocksGrid.Controls.Add(_geminiClockCard, 0, 0);
        clocksGrid.Controls.Add(_claudeClockCard, 1, 0);
        clocksGrid.Controls.Add(_codexClockCard, 2, 0);

        var actionsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 48),
            BackColor = DarkTheme.BgWindow,
            WrapContents = true,
            Padding = new Padding(2, 4, 0, 4)
        };

        var btnRefresh = DarkTheme.CreateActionButton("Refrescar Todo (0 tok)", DarkTheme.AccentBlue, 185);
        btnRefresh.Click += async (_, _) =>
        {
            ShowToast("Consultando agy usage + codex app-server (0 tokens)...");
            await InvokeAsync(RefreshClicked);
        };

        var btnPulseAll = DarkTheme.CreateActionButton("Pulso Todos los Pools", DarkTheme.AccentGreen, 180);
        btnPulseAll.Click += async (_, _) =>
        {
            ShowToast("Evaluando pulso manual seguro en Gemini, Claude y Codex...");
            await InvokeAsync(ForcePulseClicked, PoolTarget.All);
        };

        var btnPause1h = DarkTheme.CreateActionButton("Pausar 1h", Color.FromArgb(71, 85, 105), 108);
        btnPause1h.Click += async (_, _) =>
        {
            await InvokeAsync(PauseClicked, 60);
            ShowToast("Autopulso pausado por 1 hora.");
        };

        var btnPause5h = DarkTheme.CreateActionButton("Pausar 5h", Color.FromArgb(71, 85, 105), 108);
        btnPause5h.Click += async (_, _) =>
        {
            await InvokeAsync(PauseClicked, 300);
            ShowToast("Autopulso pausado por 5 horas.");
        };

        var btnResume = DarkTheme.CreateActionButton("Reanudar / Reset", DarkTheme.AccentAmber, 155);
        btnResume.Click += async (_, _) =>
        {
            await InvokeAsync(ResumeClicked);
            ShowToast("Residente reanudado y disyuntores reiniciados.");
        };

        actionsFlow.Controls.AddRange([btnRefresh, btnPulseAll, btnPause1h, btnPause5h, btnResume]);

        viewDashboard.Controls.Add(actionsFlow);
        viewDashboard.Controls.Add(clocksGrid);
        viewDashboard.Controls.Add(radarCard);

        // --- VISTA 2: ESCUDOS DE FACTURACIÓN (AGY + CODEX), CONFIG & LEDGER ---
        var viewShield = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = DarkTheme.BgWindow,
            Padding = new Padding(18, 14, 18, 16)
        };

        var shieldsRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 148),
            ColumnCount = 2,
            RowCount = 1,
            BackColor = DarkTheme.BgWindow,
            Margin = Padding.Empty
        };
        shieldsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        shieldsRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        shieldsRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        var shieldAgyCard = new RoundedCardPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0), Padding = new Padding(12) };
        var shieldAgyTitle = new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Font = DarkTheme.FontSubheading,
            BackColor = DarkTheme.BgCard,
            ForeColor = DarkTheme.AccentGreen,
            Text = "Escudo Antigravity (Triple Candado)"
        };
        _lockIdeLabel = CreateShieldLine("Candado 1 (IDE useAiCredits): pendiente...");
        _lockCliLabel = CreateShieldLine("Candado 2 (CLI useG1Credits): pendiente...");
        _lockEnvLabel = CreateShieldLine("Candado 2B (API Keys Google/Anthropic): pendiente...");
        _lockEngineLabel = CreateShieldLine("Candado 3: --settings {\"useG1Credits\":false} ACTIVO");
        _lockEngineLabel.ForeColor = DarkTheme.AccentGreen;
        shieldAgyCard.Controls.Add(_lockEngineLabel);
        shieldAgyCard.Controls.Add(_lockEnvLabel);
        shieldAgyCard.Controls.Add(_lockCliLabel);
        shieldAgyCard.Controls.Add(_lockIdeLabel);
        shieldAgyCard.Controls.Add(shieldAgyTitle);

        var shieldCodexCard = new RoundedCardPanel { Dock = DockStyle.Fill, Margin = new Padding(6, 0, 0, 0), Padding = new Padding(12) };
        var shieldCodexTitle = new Label
        {
            Dock = DockStyle.Top,
            Height = 22,
            Font = DarkTheme.FontSubheading,
            BackColor = DarkTheme.BgCard,
            ForeColor = DarkTheme.AccentCyan,
            Text = "Escudo Codex OpenAI (Cuádruple Candado)"
        };
        _lockCodexEnvLabel = CreateShieldLine("Candado 1 (OPENAI_API_KEY entorno): pendiente...");
        _lockCodexAuthLabel = CreateShieldLine("Candado 2 (~/.codex/auth.json): pendiente...");
        _lockCodexPlanLabel = CreateShieldLine("Candado 3-4 (Plan activo + cero créditos extra): pendiente...");
        var lockCodexEngineLabel = CreateShieldLine("Motor Codex: --ephemeral read-only sin OPENAI_API_KEY ACTIVO");
        lockCodexEngineLabel.ForeColor = DarkTheme.AccentGreen;
        shieldCodexCard.Controls.Add(lockCodexEngineLabel);
        shieldCodexCard.Controls.Add(_lockCodexPlanLabel);
        shieldCodexCard.Controls.Add(_lockCodexAuthLabel);
        shieldCodexCard.Controls.Add(_lockCodexEnvLabel);
        shieldCodexCard.Controls.Add(shieldCodexTitle);

        shieldsRow.Controls.Add(shieldAgyCard, 0, 0);
        shieldsRow.Controls.Add(shieldCodexCard, 1, 0);

        var cfgCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 144),
            Padding = new Padding(14, 10, 14, 10)
        };
        var cfgRow1 = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = DarkTheme.BgCard,
            Padding = new Padding(0, 0, 0, 6)
        };
        _chkAutoPulse = new CheckBox { Text = "Autopulso Maestro", AutoSize = true, Margin = new Padding(0, 4, 14, 4), ForeColor = DarkTheme.TextPrimary, BackColor = DarkTheme.BgCard };
        _chkGeminiPool = new CheckBox { Text = "Auto Gemini", AutoSize = true, Margin = new Padding(0, 4, 14, 4), ForeColor = DarkTheme.AccentGreen, BackColor = DarkTheme.BgCard };
        _chkClaudePool = new CheckBox { Text = "Auto Claude", AutoSize = true, Margin = new Padding(0, 4, 14, 4), ForeColor = DarkTheme.AccentViolet, BackColor = DarkTheme.BgCard };
        _chkCodexPool = new CheckBox { Text = "Auto Codex (Plus)", AutoSize = true, Margin = new Padding(0, 4, 14, 4), ForeColor = DarkTheme.AccentCyan, BackColor = DarkTheme.BgCard };
        _chkAutostart = new CheckBox { Text = "Iniciar servicio con Windows", AutoSize = true, Margin = new Padding(0, 4, 8, 4), ForeColor = DarkTheme.TextPrimary, BackColor = DarkTheme.BgCard };
        cfgRow1.Controls.AddRange([_chkAutoPulse, _chkGeminiPool, _chkClaudePool, _chkCodexPool, _chkAutostart]);

        var cfgRow2 = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = DarkTheme.BgCard,
            Padding = new Padding(0, 4, 0, 8)
        };
        _chkNotifications = new CheckBox { Text = "Alertas (respeta full-screen)", AutoSize = true, Margin = new Padding(0, 6, 14, 4), ForeColor = DarkTheme.TextPrimary, BackColor = DarkTheme.BgCard };
        var lblFloor = new Label { Text = "Piso semanal (%):", AutoSize = true, Margin = new Padding(0, 7, 6, 4), ForeColor = DarkTheme.TextMuted, BackColor = DarkTheme.BgCard };
        _numWeeklyFloor = new NumericUpDown { Minimum = 5, Maximum = 80, Value = 15, Width = 54, Margin = new Padding(0, 3, 12, 4), BackColor = DarkTheme.BgInput, ForeColor = DarkTheme.TextPrimary };

        var lblTarget = new Label { Text = "Pulso 5h (%):", AutoSize = true, Margin = new Padding(0, 7, 6, 4), ForeColor = DarkTheme.AccentCyan, BackColor = DarkTheme.BgCard };
        _numTargetPulsePct = new NumericUpDown { Minimum = 0.5M, Maximum = 2.5M, DecimalPlaces = 1, Increment = 0.5M, Value = 1.0M, Width = 56, Margin = new Padding(0, 3, 12, 4), BackColor = DarkTheme.BgInput, ForeColor = DarkTheme.TextPrimary };

        var lblBreaker = new Label { Text = "Techo disyuntor (%):", AutoSize = true, Margin = new Padding(0, 7, 6, 4), ForeColor = DarkTheme.TextMuted, BackColor = DarkTheme.BgCard };
        _numBreakerMaxPct = new NumericUpDown { Minimum = 1.5M, Maximum = 5.0M, DecimalPlaces = 1, Increment = 0.5M, Value = 3.0M, Width = 56, Margin = new Padding(0, 3, 12, 4), BackColor = DarkTheme.BgInput, ForeColor = DarkTheme.TextPrimary };

        _chkSchedule = new CheckBox { Text = "Solo franja local:", AutoSize = true, Margin = new Padding(0, 6, 6, 4), ForeColor = DarkTheme.TextPrimary, BackColor = DarkTheme.BgCard };
        _numStartHour = new NumericUpDown { Minimum = 0, Maximum = 23, Value = 7, Width = 50, Margin = new Padding(0, 3, 6, 4), BackColor = DarkTheme.BgInput, ForeColor = DarkTheme.TextPrimary };
        var lblTo = new Label { Text = "a", AutoSize = true, Margin = new Padding(0, 7, 6, 4), ForeColor = DarkTheme.TextMuted, BackColor = DarkTheme.BgCard };
        _numEndHour = new NumericUpDown { Minimum = 0, Maximum = 23, Value = 23, Width = 50, Margin = new Padding(0, 3, 8, 4), BackColor = DarkTheme.BgInput, ForeColor = DarkTheme.TextPrimary };
        cfgRow2.Controls.AddRange([_chkNotifications, lblFloor, _numWeeklyFloor, lblTarget, _numTargetPulsePct, lblBreaker, _numBreakerMaxPct, _chkSchedule, _numStartHour, lblTo, _numEndHour]);

        var cfgRow3 = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            BackColor = DarkTheme.BgCard,
            Padding = new Padding(0, 4, 0, 0)
        };
        var btnSaveCfg = DarkTheme.CreateActionButton("Guardar Configuración", DarkTheme.AccentBlue, 195);
        btnSaveCfg.Height = 34;
        btnSaveCfg.Click += async (_, _) =>
        {
            var updated = _latestConfig with
            {
                AutoPulseEnabled = _chkAutoPulse.Checked,
                GeminiPoolEnabled = _chkGeminiPool.Checked,
                ClaudePoolEnabled = _chkClaudePool.Checked,
                CodexPoolEnabled = _chkCodexPool.Checked,
                NotificationsEnabled = _chkNotifications.Checked,
                WeeklyReserveFloor = (double)_numWeeklyFloor.Value / 100.0,
                TargetPulseFraction = (double)_numTargetPulsePct.Value / 100.0,
                MaxAllowedDeltaFraction = (double)_numBreakerMaxPct.Value / 100.0,
                CodexTargetPulsePercent = Math.Clamp((int)Math.Round(_numTargetPulsePct.Value), 1, 3),
                CodexMaxAllowedDeltaPercent = Math.Clamp((int)Math.Ceiling(_numBreakerMaxPct.Value), 2, 5),
                UseActiveSchedule = _chkSchedule.Checked,
                ActiveStartHourLocal = (int)_numStartHour.Value,
                ActiveEndHourLocal = (int)_numEndHour.Value
            };
            if (SaveSettingsClicked is not null)
            {
                var saved = await InvokeAsync(() => SaveSettingsClicked.Invoke(updated, _chkAutostart.Checked));
                ShowToast(saved
                    ? "Configuración Multi-Proveedor guardada y aplicada."
                    : "Error al guardar la configuración. Reintentá.");
            }
        };
        cfgRow3.Controls.Add(btnSaveCfg);

        cfgCard.Controls.Add(cfgRow3);
        cfgCard.Controls.Add(cfgRow2);
        cfgCard.Controls.Add(cfgRow1);

        _ledgerGrid = new DataGridView
        {
            Dock = DockStyle.Fill,
            MinimumSize = new Size(0, 180),
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = DarkTheme.BgInput,
            GridColor = DarkTheme.BorderSubtle,
            BorderStyle = BorderStyle.FixedSingle,
            EnableHeadersVisualStyles = false,
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = DarkTheme.BgCard, ForeColor = DarkTheme.TextPrimary, Font = DarkTheme.FontSubheading },
            DefaultCellStyle = new DataGridViewCellStyle { BackColor = DarkTheme.BgInput, ForeColor = DarkTheme.TextPrimary, SelectionBackColor = Color.FromArgb(37, 99, 235), SelectionForeColor = Color.White }
        };
        DarkTheme.EnableDoubleBuffer(_ledgerGrid);
        _ledgerGrid.Columns.Add("Time", "Hora Local");
        _ledgerGrid.Columns.Add("Pool", "Pool");
        _ledgerGrid.Columns.Add("Event", "Evento");
        _ledgerGrid.Columns.Add("Delta", "Delta %");
        _ledgerGrid.Columns.Add("Tokens", "Tokens");
        _ledgerGrid.Columns.Add("Clean", "Limpieza");
        _ledgerGrid.Columns.Add("Message", "Detalle");
        _ledgerGrid.Columns[0].FillWeight = 15;
        _ledgerGrid.Columns[1].FillWeight = 9;
        _ledgerGrid.Columns[2].FillWeight = 18;
        _ledgerGrid.Columns[3].FillWeight = 9;
        _ledgerGrid.Columns[4].FillWeight = 7;
        _ledgerGrid.Columns[5].FillWeight = 9;
        _ledgerGrid.Columns[6].FillWeight = 33;

        viewShield.Controls.Add(_ledgerGrid);
        viewShield.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10, BackColor = DarkTheme.BgWindow });
        viewShield.Controls.Add(cfgCard);
        viewShield.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10, BackColor = DarkTheme.BgWindow });
        viewShield.Controls.Add(shieldsRow);

        // --- VISTA 3 & 4: UTILIDADES ---
        _dispatcherView = new MultiPoolDispatcherView();
        _dispatcherView.StatusToastRequested += ShowToast;

        _workspacesView = new ConversationsAndWorkspacesView(cliRunner ?? new ProcessAgyCliRunner());
        _workspacesView.StatusToastRequested += ShowToast;
        _workspacesView.WorkspaceSelectedForDispatcher += wsPath =>
        {
            _dispatcherView.SetWorkspace(wsPath);
            SelectView(2);
            ShowToast($"Workspace cargado en Despachador 3-Pools: {Path.GetFileName(wsPath)}");
        };

        RegisterView(navPanel, "Dashboard & Relojes", viewDashboard);
        RegisterView(navPanel, "Escudos & Historial", viewShield);
        RegisterView(navPanel, "Despachador 3-Pools", _dispatcherView);
        RegisterView(navPanel, "Conversaciones & Specs", _workspacesView);
        SelectView(0);

        shell.Controls.Add(sidebar, 0, 0);
        shell.Controls.Add(rightArea, 1, 0);
        Controls.Add(shell);

        _toastHideTimer = new System.Windows.Forms.Timer { Interval = 3500 };
        _toastHideTimer.Tick += (_, _) =>
        {
            _toastHideTimer.Stop();
            _toastBar.Visible = false;
        };

        _countdownTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _countdownTimer.Tick += (_, _) => RefreshCountdownsOnly();
        _countdownTimer.Start();

        HandleCreated += (_, _) => DarkTheme.ApplyDarkTitleBar(this);
    }

    // Estado multi-proveedor, salud del servicio y ledger -> hidrata banner, relojes y escudos -> vista actualizada
    public void BindData(
        QuotaPulseState state,
        QuotaPulseConfig config,
        BillingProbeSnapshot probe,
        IReadOnlyList<PulseLedgerEntry> recentLedger,
        bool autostartEnabled,
        CodexBillingProbeSnapshot? codexProbe = null,
        ServiceHealthInfo? serviceHealth = null)
    {
        if (IsDisposed)
        {
            return;
        }

        _latestState = state;
        _latestConfig = config;
        UpdateServiceStatusBanner(serviceHealth);

        _chkAutoPulse.Checked = config.AutoPulseEnabled;
        _chkGeminiPool.Checked = config.GeminiPoolEnabled;
        _chkClaudePool.Checked = config.ClaudePoolEnabled;
        _chkCodexPool.Checked = config.CodexPoolEnabled;
        _chkAutostart.Checked = autostartEnabled;
        _chkNotifications.Checked = config.NotificationsEnabled;
        _chkSchedule.Checked = config.UseActiveSchedule;
        _numWeeklyFloor.Value = Math.Clamp((decimal)Math.Round(config.WeeklyReserveFloor * 100.0), 5, 80);
        _numTargetPulsePct.Value = Math.Clamp((decimal)Math.Round(config.TargetPulseFraction * 100.0, 1), 0.5M, 2.5M);
        _numBreakerMaxPct.Value = Math.Clamp((decimal)Math.Round(config.MaxAllowedDeltaFraction * 100.0, 1), 1.5M, 5.0M);
        _numStartHour.Value = Math.Clamp(config.ActiveStartHourLocal, 0, 23);
        _numEndHour.Value = Math.Clamp(config.ActiveEndHourLocal, 0, 23);

        UpdateBillingLockLabels(probe, codexProbe, state);
        RefreshCountdownsOnly();
        _dispatcherView.UpdateQuota(state.LastQuotaSnapshot);
        _workspacesView.RefreshWorkspaces(config.WorkspaceRoots);

        _ledgerGrid.Rows.Clear();
        foreach (var item in recentLedger)
        {
            _ledgerGrid.Rows.Add(
                item.TimestampUtc.ToLocalTime().ToString("dd/MM HH:mm:ss"),
                item.Pool?.ToString() ?? "Gemini",
                item.EventType,
                item.DeltaFraction.HasValue ? $"{item.DeltaFraction.Value * 100.0:F2}%" : "-",
                item.TotalTokens?.ToString() ?? "-",
                item.CleanupSucceeded.HasValue ? (item.CleanupSucceeded.Value ? "OK" : "Cola") : "-",
                item.Message);
        }
    }

    // Estado del servicio headless -> actualiza banner superior, píldora lateral y botones -> feedback claro
    public void UpdateServiceStatusBanner(ServiceHealthInfo? health)
    {
        if (IsDisposed)
        {
            return;
        }

        if (health is { IsRunning: true })
        {
            var uptime = ServiceLifecycleManager.FormatUptime(health.UptimeSeconds);
            _serviceStatusBanner.BackColor = Color.FromArgb(14, 48, 36);
            _serviceStatusLabel.ForeColor = DarkTheme.AccentGreen;
            _serviceStatusLabel.Text = $"● SERVICIO ACTIVO · Corriendo (PID {health.Pid} · Uptime {uptime} · v{health.Version})";
            _sidebarServicePill.ForeColor = DarkTheme.AccentGreen;
            _sidebarServicePill.Text = $"● Servicio: ACTIVO (PID {health.Pid})";
            _btnStartService.Enabled = false;
            _btnRestartService.Enabled = true;
            _btnStopService.Enabled = true;
        }
        else if (health is { IsRunning: false })
        {
            _serviceStatusBanner.BackColor = Color.FromArgb(68, 22, 28);
            _serviceStatusLabel.ForeColor = DarkTheme.AccentRed;
            _serviceStatusLabel.Text = "● SERVICIO DETENIDO · Pulsos automáticos inactivos (pulsá Iniciar Servicio)";
            _sidebarServicePill.ForeColor = DarkTheme.AccentRed;
            _sidebarServicePill.Text = "● Servicio: DETENIDO";
            _btnStartService.Enabled = true;
            _btnRestartService.Enabled = false;
            _btnStopService.Enabled = false;
        }
        else
        {
            _serviceStatusBanner.BackColor = Color.FromArgb(24, 34, 54);
            _serviceStatusLabel.ForeColor = DarkTheme.AccentAmber;
            _serviceStatusLabel.Text = "● SERVICIO: sin reporte IPC aún (modo solo lectura local)";
            _sidebarServicePill.ForeColor = DarkTheme.AccentAmber;
            _sidebarServicePill.Text = "● Servicio: conectando...";
            _btnStartService.Enabled = true;
            _btnRestartService.Enabled = false;
            _btnStopService.Enabled = false;
        }
    }

    public void SelectView(int index)
    {
        if (index < 0 || index >= _views.Count)
        {
            return;
        }

        for (var i = 0; i < _views.Count; i++)
        {
            _views[i].Visible = i == index;
            _navButtons[i].SetSelected(i == index);
        }
    }

    private void RegisterView(FlowLayoutPanel navHost, string title, Control view)
    {
        var idx = _views.Count;
        view.Visible = false;
        _views.Add(view);
        _contentHost.Controls.Add(view);

        var btn = new SidebarNavButton(title);
        btn.Click += (_, _) => SelectView(idx);
        _navButtons.Add(btn);
        navHost.Controls.Add(btn);
    }

    private void ShowToast(string message)
    {
        if (IsDisposed || string.IsNullOrWhiteSpace(message))
        {
            return;
        }

        _toastLabel.Text = message;
        _toastBar.Visible = true;
        _toastHideTimer.Stop();
        _toastHideTimer.Start();
    }

    // Reloj local cada 1s (0 tokens) -> recalcula relojes 5h/semanal y planes de los 3 pools -> HUD en tiempo real
    private void RefreshCountdownsOnly()
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var snap = _latestState.LastQuotaSnapshot;
        var g5 = snap?.GeminiFiveHour;
        var gw = snap?.GeminiWeekly;
        var c5 = snap?.ThirdPartyFiveHour;
        var cw = snap?.ThirdPartyWeekly;
        var x5 = snap?.CodexFiveHour;
        var xw = snap?.CodexWeekly;

        var gState = _latestState.GetEffectiveGeminiState();
        var cState = _latestState.GetEffectiveClaudeState();
        var xState = _latestState.GetEffectiveCodexState();
        var gAssess = SprintWindowAdvisor.Assess(g5, nowUtc, _latestConfig.SweetSpotMinutesThreshold);
        var cAssess = SprintWindowAdvisor.Assess(c5, nowUtc, _latestConfig.SweetSpotMinutesThreshold);
        var xAssess = SprintWindowAdvisor.Assess(x5, nowUtc, _latestConfig.SweetSpotMinutesThreshold);

        var agyPlan = _latestState.AntigravityPlan ?? snap?.AntigravityPlan;
        var codexPlan = _latestState.CodexPlan ?? snap?.CodexPlan;
        var agyPlanName = agyPlan?.PlanName ?? "Antigravity (detectando)";
        var codexPlanName = codexPlan?.PlanName ?? "Codex (detectando)";

        var claudeCompact = c5 is not null && !c5.Disabled
            ? $"{c5.RemainingPercent:F0}%"
            : (cw is not null ? $"W:{cw.RemainingPercent:F0}%" : "N/D");

        _radarHeadline.Text = _latestState.LastStatus switch
        {
            PulseEngineStatus.PausedBilling => $"BLOQUEADO POR ESCUDO: {(_latestState.LastBillingBlockReason != BillingBlockReason.None ? _latestState.LastBillingSummary : _latestState.LastCodexBillingSummary)}",
            PulseEngineStatus.CircuitBreakerTripped => _latestState.CircuitBreakerReason ?? "Disyuntor activado.",
            _ => gAssess.IsSweetSpot
                ? $"⚡ {gAssess.Headline}"
                : $"Planes: {agyPlanName} + {codexPlanName} | G:{(g5 is not null ? $"{g5.RemainingPercent:F0}%" : "N/D")} · C:{claudeCompact} · X:{(x5 is not null && !x5.Disabled ? $"{x5.RemainingPercent:F0}%" : "N/D")}"
        };
        _radarHeadline.ForeColor = DynamicTrayIconFactory.ResolveAccentColor(_latestState.LastStatus, gAssess.IsSweetSpot);
        var codexSub = string.IsNullOrWhiteSpace(_latestState.LastCodexBillingSummary) ? "Codex: pendiente" : _latestState.LastCodexBillingSummary;
        _radarSubtitle.Text = $"Check: {_latestState.NextScheduledCheckUtc?.ToLocalTime().ToString("dd/MM HH:mm:ss") ?? "-"} | AGY: {_latestState.LastBillingSummary} | {codexSub}";

        _geminiClockCard.UpdatePool(g5, gw, gState, gAssess, _latestConfig.GeminiPoolEnabled, agyPlan, nowUtc);
        _claudeClockCard.UpdatePool(c5, cw, cState, cAssess, _latestConfig.ClaudePoolEnabled, agyPlan, nowUtc);
        _codexClockCard.UpdatePool(x5, xw, xState, xAssess, _latestConfig.CodexPoolEnabled, codexPlan, nowUtc);

        _sidebarPlansLabel.Text = $"{agyPlanName} · {codexPlanName}";
        _sidebarGeminiPill.Text = g5 is not null ? $"● Gemini 5h:{g5.RemainingPercent:F0}% · W:{gw?.RemainingPercent:F0}%" : "● Gemini: N/D";
        _sidebarGeminiPill.ForeColor = DynamicTrayIconFactory.ResolveAccentColor(gState.LastStatus, gAssess.IsSweetSpot, poolIndex: 0);

        _sidebarClaudePill.Text = c5 is not null && !c5.Disabled
            ? $"● Claude 5h:{c5.RemainingPercent:F0}% · W:{cw?.RemainingPercent:F0}%"
            : $"● Claude: W {cw?.RemainingPercent:F0}% (bloqueado)";
        _sidebarClaudePill.ForeColor = DynamicTrayIconFactory.ResolveAccentColor(cState.LastStatus, cAssess.IsSweetSpot, poolIndex: 1);

        _sidebarCodexPill.Text = x5 is not null && !x5.Disabled
            ? $"● Codex 5h:{x5.RemainingPercent:F0}% · W:{xw?.RemainingPercent:F0}%"
            : $"● Codex: {(codexPlan?.IsActiveSubscription == true ? "N/D" : codexPlanName)}";
        _sidebarCodexPill.ForeColor = DynamicTrayIconFactory.ResolveAccentColor(xState.LastStatus, xAssess.IsSweetSpot, poolIndex: 2);
    }

    private void UpdateBillingLockLabels(BillingProbeSnapshot probe, CodexBillingProbeSnapshot? codexProbe, QuotaPulseState state)
    {
        var ideOk = (!probe.IdeConfigExists || probe.IdeConfigValidJson) && probe.IdeUseAiCredits != true;
        _lockIdeLabel.Text = !probe.IdeConfigValidJson
            ? "Candado 1 (IDE config.json): CORRUPTO -> BLOQUEADO"
            : $"Candado 1 (useAiCredits): {(probe.IdeUseAiCredits == true ? "TRUE -> BLOQUEADO" : "False (Seguro)")}";
        _lockIdeLabel.ForeColor = ideOk ? DarkTheme.AccentGreen : DarkTheme.AccentRed;

        var cliOk = (!probe.CliSettingsExists || probe.CliSettingsValidJson) && probe.CliUseG1Credits != true;
        _lockCliLabel.Text = !probe.CliSettingsValidJson
            ? "Candado 2 (CLI settings.json): CORRUPTO -> BLOQUEADO"
            : $"Candado 2 (useG1Credits): {(probe.CliUseG1Credits == true ? "TRUE -> BLOQUEADO" : "False / Ausente (Seguro)")}";
        _lockCliLabel.ForeColor = cliOk ? DarkTheme.AccentGreen : DarkTheme.AccentRed;

        var envOk = probe.ActivePaidEnvVarNames.Count == 0;
        _lockEnvLabel.Text = envOk
            ? "Candado 2B (API Keys Google/Anthropic): Ninguna activa (Seguro)"
            : $"Candado 2B (API Keys): ACTIVAS ({string.Join(", ", probe.ActivePaidEnvVarNames)}) -> BLOQUEADO";
        _lockEnvLabel.ForeColor = envOk ? DarkTheme.AccentGreen : DarkTheme.AccentRed;

        var codexOk = true;
        if (codexProbe is not null)
        {
            var cEnvOk = codexProbe.ActiveOpenAiEnvVarNames.Count == 0 && !codexProbe.StoredApiKeyPresent;
            _lockCodexEnvLabel.Text = cEnvOk
                ? "Candado 1 (OPENAI_API_KEY env/archivo): Ausente (Seguro)"
                : "Candado 1 (OPENAI_API_KEY): DETECTADA -> BLOQUEADO";
            _lockCodexEnvLabel.ForeColor = cEnvOk ? DarkTheme.AccentGreen : DarkTheme.AccentRed;

            var cAuthOk = codexProbe.AuthFileExists && codexProbe.AuthFileValidJson &&
                          string.Equals(codexProbe.AuthMode, "chatgpt", StringComparison.OrdinalIgnoreCase);
            _lockCodexAuthLabel.Text = !codexProbe.AuthFileExists
                ? "Candado 2 (~/.codex/auth.json): Ausente (sin sesión)"
                : (!codexProbe.AuthFileValidJson
                    ? "Candado 2 (~/.codex/auth.json): CORRUPTO -> BLOQUEADO"
                    : $"Candado 2 (auth_mode): {codexProbe.AuthMode ?? "N/D"} {(cAuthOk ? "(Seguro)" : "-> BLOQUEADO")}");
            _lockCodexAuthLabel.ForeColor = cAuthOk ? DarkTheme.AccentGreen : DarkTheme.AccentAmber;
            codexOk = cEnvOk && cAuthOk;
        }

        var codexPlan = state.CodexPlan ?? state.LastQuotaSnapshot?.CodexPlan;
        var codexPlanOk = codexPlan?.IsActiveSubscription == true &&
                          state.LastCodexBillingBlockReason == BillingBlockReason.None;
        _lockCodexPlanLabel.Text = codexPlan is not null
            ? $"Candado 3-4 (Plan): {codexPlan.PlanName} {(codexPlanOk ? "(Activo)" : "-> Pausado")}"
            : $"Candado 3-4 (Plan): {(string.IsNullOrWhiteSpace(state.LastCodexBillingSummary) ? "esperando lectura" : state.LastCodexBillingSummary)}";
        _lockCodexPlanLabel.ForeColor = codexPlanOk ? DarkTheme.AccentGreen : DarkTheme.AccentAmber;

        var agySafe = ideOk && cliOk && envOk;
        _sidebarShieldBadge.Text = agySafe && codexOk
            ? "Escudos: AGY OK · Codex OK"
            : (agySafe ? "Escudos: AGY OK · Codex Revisar" : "Escudos: BLOQUEADO");
        _sidebarShieldBadge.ForeColor = agySafe ? (codexOk ? DarkTheme.AccentGreen : DarkTheme.AccentAmber) : DarkTheme.AccentRed;
    }

    private static Label CreateShieldLine(string text) => new()
    {
        Dock = DockStyle.Top,
        Height = 22,
        AutoEllipsis = true,
        Text = text,
        ForeColor = DarkTheme.TextMuted,
        BackColor = DarkTheme.BgCard
    };

    private static async Task<bool> InvokeAsync(Func<Task>? handler)
    {
        if (handler is null) return false;
        try
        {
            await handler.Invoke();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static async Task<bool> InvokeAsync<T>(Func<T, Task>? handler, T arg)
    {
        if (handler is null) return false;
        try
        {
            await handler.Invoke(arg);
            return true;
        }
        catch
        {
            return false;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _countdownTimer.Stop();
            _countdownTimer.Dispose();
            _toastHideTimer.Stop();
            _toastHideTimer.Dispose();
            _ownedFormIcon.Dispose();
        }

        base.Dispose(disposing);
    }
}

internal sealed class SidebarNavButton : Button
{
    private bool _selected;

    public SidebarNavButton(string text)
    {
        Text = "  " + text;
        Width = 200;
        Height = 42;
        FlatStyle = FlatStyle.Flat;
        TextAlign = ContentAlignment.MiddleLeft;
        Font = DarkTheme.FontSubheading;
        BackColor = DarkTheme.BgSidebar;
        ForeColor = DarkTheme.TextMuted;
        Cursor = Cursors.Hand;
        Margin = new Padding(0, 0, 0, 6);
        FlatAppearance.BorderSize = 0;
        FlatAppearance.MouseOverBackColor = DarkTheme.BgCard;
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        BackColor = selected ? DarkTheme.BgCardElevated : DarkTheme.BgSidebar;
        ForeColor = selected ? DarkTheme.TextPrimary : DarkTheme.TextMuted;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs pevent)
    {
        base.OnPaint(pevent);
        if (_selected)
        {
            using var bar = new SolidBrush(DarkTheme.AccentCyan);
            pevent.Graphics.FillRectangle(bar, 0, 7, 4, Height - 14);
        }
    }
}

public sealed class PoolClockCard : RoundedCardPanel
{
    private readonly Color _poolAccent;
    private readonly int _poolIndex;
    private readonly Label _titleLabel;
    private readonly Label _planBadgeLabel;
    private readonly Label _badgeLabel;
    private readonly Label _fiveHourHeaderLabel;
    private readonly Label _fiveHourClockLabel;
    private readonly Label _fiveHourResetLabel;
    private readonly DarkProgressBar _fiveHourBar;
    private readonly Label _weeklyHeaderLabel;
    private readonly Label _weeklyClockLabel;
    private readonly Label _weeklyResetLabel;
    private readonly DarkProgressBar _weeklyBar;
    private readonly Label _nextAutoLabel;
    private readonly Button _pulseBtn;

    public event Func<Task>? PulsePoolClicked;

    public string FiveHourClockText => _fiveHourClockLabel.Text;
    public string WeeklyClockText => _weeklyClockLabel.Text;
    public string PlanBadgeText => _planBadgeLabel.Text;

    public PoolClockCard(string poolTitle, Color poolAccent, string pulseButtonText, int poolIndex = 0)
    {
        _poolAccent = poolAccent;
        _poolIndex = poolIndex;
        Dock = DockStyle.Fill;
        Margin = new Padding(5);
        Padding = new Padding(14);

        var header = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = DarkTheme.BgCard };
        var topRow = new Panel { Dock = DockStyle.Top, Height = 26, BackColor = DarkTheme.BgCard };
        _titleLabel = new Label
        {
            Text = poolTitle,
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            Font = DarkTheme.FontHeading,
            ForeColor = DarkTheme.TextPrimary,
            BackColor = DarkTheme.BgCard,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _badgeLabel = new Label
        {
            Text = "Iniciando",
            Dock = DockStyle.Right,
            AutoSize = true,
            MinimumSize = new Size(78, 26),
            Font = DarkTheme.FontSmall,
            ForeColor = poolAccent,
            BackColor = DarkTheme.BgCard,
            TextAlign = ContentAlignment.MiddleRight
        };
        topRow.Controls.Add(_titleLabel);
        topRow.Controls.Add(_badgeLabel);

        _planBadgeLabel = new Label
        {
            Text = "Plan: detectando...",
            Dock = DockStyle.Bottom,
            Height = 20,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.AccentCyan,
            BackColor = DarkTheme.BgCard,
            TextAlign = ContentAlignment.MiddleLeft
        };
        header.Controls.Add(_planBadgeLabel);
        header.Controls.Add(topRow);

        // Bloque Reloj 5 Horas
        var block5h = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 130,
            FillColor = DarkTheme.BgInput,
            BorderColor = DarkTheme.BorderSubtle,
            Padding = new Padding(12, 10, 12, 10)
        };
        _fiveHourHeaderLabel = new Label
        {
            Text = "RELOJ 5 HORAS · -- %",
            Dock = DockStyle.Top,
            Height = 18,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.TextMuted,
            BackColor = DarkTheme.BgInput
        };
        _fiveHourClockLabel = new Label
        {
            Text = "--:--:--",
            Dock = DockStyle.Top,
            Height = 42,
            AutoEllipsis = true,
            Font = DarkTheme.FontClockBig,
            ForeColor = DarkTheme.TextPrimary,
            BackColor = DarkTheme.BgInput
        };
        _fiveHourBar = new DarkProgressBar { Dock = DockStyle.Top, Height = 10, BackColor = DarkTheme.BgInput };
        _fiveHourResetLabel = new Label
        {
            Text = "Esperando lectura oficial...",
            Dock = DockStyle.Bottom,
            Height = 22,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.TextMuted,
            BackColor = DarkTheme.BgInput
        };
        block5h.Controls.Add(_fiveHourResetLabel);
        block5h.Controls.Add(_fiveHourBar);
        block5h.Controls.Add(_fiveHourClockLabel);
        block5h.Controls.Add(_fiveHourHeaderLabel);

        // Bloque Reloj Semanal
        var blockWeekly = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            Height = 112,
            FillColor = DarkTheme.BgInput,
            BorderColor = DarkTheme.BorderSubtle,
            Padding = new Padding(12, 10, 12, 10)
        };
        _weeklyHeaderLabel = new Label
        {
            Text = "RELOJ SEMANAL · -- %",
            Dock = DockStyle.Top,
            Height = 18,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.TextMuted,
            BackColor = DarkTheme.BgInput
        };
        _weeklyClockLabel = new Label
        {
            Text = "--d --h --m",
            Dock = DockStyle.Top,
            Height = 30,
            AutoEllipsis = true,
            Font = DarkTheme.FontClockMedium,
            ForeColor = DarkTheme.TextPrimary,
            BackColor = DarkTheme.BgInput
        };
        _weeklyBar = new DarkProgressBar { Dock = DockStyle.Top, Height = 8, BackColor = DarkTheme.BgInput };
        _weeklyResetLabel = new Label
        {
            Text = "Esperando fecha semanal...",
            Dock = DockStyle.Bottom,
            Height = 20,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.TextMuted,
            BackColor = DarkTheme.BgInput
        };
        blockWeekly.Controls.Add(_weeklyResetLabel);
        blockWeekly.Controls.Add(_weeklyBar);
        blockWeekly.Controls.Add(_weeklyClockLabel);
        blockWeekly.Controls.Add(_weeklyHeaderLabel);

        // Footer con próximo auto-pulso y botón individual
        var footer = new Panel { Dock = DockStyle.Bottom, Height = 44, BackColor = DarkTheme.BgCard };
        _nextAutoLabel = new Label
        {
            Text = "Auto-check: -",
            Dock = DockStyle.Fill,
            AutoEllipsis = true,
            Font = DarkTheme.FontSmall,
            ForeColor = DarkTheme.TextMuted,
            BackColor = DarkTheme.BgCard,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _pulseBtn = DarkTheme.CreateActionButton(pulseButtonText, poolAccent, 126);
        _pulseBtn.Dock = DockStyle.Right;
        _pulseBtn.Height = 32;
        _pulseBtn.Click += async (_, _) =>
        {
            if (PulsePoolClicked is not null)
            {
                try { await PulsePoolClicked.Invoke(); } catch { }
            }
        };
        footer.Controls.Add(_nextAutoLabel);
        footer.Controls.Add(_pulseBtn);

        Controls.Add(footer);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10, BackColor = DarkTheme.BgCard });
        Controls.Add(blockWeekly);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10, BackColor = DarkTheme.BgCard });
        Controls.Add(block5h);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8, BackColor = DarkTheme.BgCard });
        Controls.Add(header);
    }

    // Buckets 5h/semanal y plan vigente -> actualiza relojes en vivo, barras y badge de plan -> tarjeta viva
    public void UpdatePool(
        QuotaBucket? fiveHour,
        QuotaBucket? weekly,
        PoolRuntimeState poolState,
        SprintWindowAssessment assessment,
        bool poolEnabled,
        ProviderPlanInfo? planInfo,
        DateTimeOffset nowUtc)
    {
        if (planInfo is not null)
        {
            var tag = planInfo.IsAutoDetected ? "detectado" : "activo";
            _planBadgeLabel.Text = $"Plan: {planInfo.PlanName} ({tag})";
            _planBadgeLabel.ForeColor = planInfo.IsActiveSubscription ? _poolAccent : DarkTheme.AccentAmber;
        }
        else
        {
            _planBadgeLabel.Text = "Plan: esperando telemetría...";
            _planBadgeLabel.ForeColor = DarkTheme.TextMuted;
        }

        _badgeLabel.Text = !poolEnabled
            ? "Auto: OFF"
            : poolState.LastStatus switch
            {
                PulseEngineStatus.WaitingForReset => assessment.IsSweetSpot ? "⚡ Ventana Dulce" : "● Reloj Activo",
                PulseEngineStatus.PulsedSuccessfully => "● Pulso OK",
                PulseEngineStatus.PausedWeeklyFloor => "⏳ Semanal",
                PulseEngineStatus.CircuitBreakerTripped => "⛔ Disyuntor",
                PulseEngineStatus.PausedBilling => "⛔ Bloq. Pago",
                PulseEngineStatus.PausedSubscription => "⚠ Sin Plan",
                _ => poolState.LastStatus.ToString()
            };
        _badgeLabel.ForeColor = !poolEnabled
            ? DarkTheme.TextMuted
            : DynamicTrayIconFactory.ResolveAccentColor(poolState.LastStatus, assessment.IsSweetSpot, _poolIndex);

        if (fiveHour is null)
        {
            _fiveHourHeaderLabel.Text = "RELOJ 5 HORAS · N/D";
            _fiveHourClockLabel.Text = "--:--:--";
            _fiveHourResetLabel.Text = "Bucket aún no reportado por el CLI.";
            _fiveHourBar.SetValue(0, DarkTheme.BorderSubtle);
        }
        else if (fiveHour.Disabled)
        {
            _fiveHourHeaderLabel.Text = "RELOJ 5 HORAS · INACTIVO (SEMANAL 0%)";
            _fiveHourClockLabel.Text = "EN ESPERA";
            _fiveHourClockLabel.ForeColor = DarkTheme.AccentAmber;
            _fiveHourResetLabel.Text = "Se reactiva automáticamente al renovar cuota semanal.";
            _fiveHourBar.SetValue(0, DarkTheme.AccentAmber);
        }
        else
        {
            var pct5 = fiveHour.RemainingPercent;
            _fiveHourHeaderLabel.Text = $"RELOJ 5 HORAS · DISPONIBLE {pct5:F1}%";
            _fiveHourClockLabel.ForeColor = pct5 <= 10.0 ? DarkTheme.AccentRed : DarkTheme.TextPrimary;
            if (fiveHour.ResetTimeUtc.HasValue && fiveHour.ResetTimeUtc.Value > nowUtc)
            {
                _fiveHourClockLabel.Text = SprintWindowAdvisor.FormatDuration(fiveHour.ResetTimeUtc.Value - nowUtc);
                _fiveHourResetLabel.Text = $"Reinicia: {fiveHour.ResetTimeUtc.Value.ToLocalTime():ddd dd/MM · HH:mm:ss}";
            }
            else
            {
                _fiveHourClockLabel.Text = "LISTO (100%)";
                _fiveHourResetLabel.Text = "Ventana en reposo: lista para iniciar reloj de 5h.";
            }

            var barColor = pct5 <= 10.0 ? DarkTheme.AccentRed : (pct5 <= 25.0 ? DarkTheme.AccentAmber : _poolAccent);
            _fiveHourBar.SetValue(fiveHour.RemainingFraction, barColor);
        }

        if (weekly is null)
        {
            _weeklyHeaderLabel.Text = "RELOJ SEMANAL · N/D";
            _weeklyClockLabel.Text = "--d --h --m";
            _weeklyResetLabel.Text = "Bucket semanal no reportado.";
            _weeklyBar.SetValue(0, DarkTheme.BorderSubtle);
        }
        else
        {
            var pctW = weekly.RemainingPercent;
            _weeklyHeaderLabel.Text = $"RELOJ SEMANAL · DISPONIBLE {pctW:F1}%";
            _weeklyClockLabel.ForeColor = pctW <= 15.0 ? DarkTheme.AccentAmber : DarkTheme.AccentCyan;
            if (weekly.ResetTimeUtc.HasValue && weekly.ResetTimeUtc.Value > nowUtc)
            {
                _weeklyClockLabel.Text = SprintWindowAdvisor.FormatWeeklyDuration(weekly.ResetTimeUtc.Value - nowUtc);
                _weeklyResetLabel.Text = $"Reinicia: {weekly.ResetTimeUtc.Value.ToLocalTime():ddd dd/MM · HH:mm:ss}";
            }
            else
            {
                _weeklyClockLabel.Text = "RENOVANDO";
                _weeklyResetLabel.Text = "Reset semanal inminente.";
            }

            var wColor = pctW <= 15.0 ? DarkTheme.AccentAmber : DarkTheme.AccentBlue;
            _weeklyBar.SetValue(weekly.RemainingFraction, wColor);
        }

        _nextAutoLabel.Text = poolState.NextScheduledCheckUtc.HasValue
            ? $"Check: {poolState.NextScheduledCheckUtc.Value.ToLocalTime():dd/MM HH:mm:ss}"
            : "Check: pendiente";
    }
}
