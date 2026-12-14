using System.Diagnostics;
using AgyPulse.Core.Cli;
using AgyPulse.Core.Quota;
using AgyPulse.Core.Storage;
using AgyPulse.Core.Workspaces;

namespace AgyPulse.App.Forms;

public sealed class MultiPoolDispatcherTab : TabPage
{
    private readonly ComboBox _workloadCombo;
    private readonly TextBox _workspaceBox;
    private readonly TextBox _handoffIdBox;
    private readonly Label _recommendationHeader;
    private readonly Label _rationaleLabel;
    private readonly TextBox _commandOutput;
    private readonly TextBox _handoffOutput;
    private QuotaSnapshot? _currentSnapshot;

    public MultiPoolDispatcherTab() : base("Despachador 3-Pools")
    {
        BackColor = DarkTheme.BgWindow;
        ForeColor = DarkTheme.TextPrimary;
        Padding = new Padding(16);

        var topPanel = new Panel { Dock = DockStyle.Top, Height = 108, BackColor = DarkTheme.BgCard, Padding = new Padding(12) };
        var lblTask = new Label { Text = "Tipo de tarea:", Location = new Point(12, 14), AutoSize = true, ForeColor = DarkTheme.TextMuted };
        _workloadCombo = new ComboBox
        {
            Location = new Point(115, 11),
            Width = 310,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary
        };
        _workloadCombo.Items.AddRange(
        [
            "Arquitectura / Auditoría Seguridad (Canal 1 / Opus / Carbon)",
            "Revisión Diff R2 / Hardening / xUnit (Canal 2 / Sonnet / Carbon)",
            "Escaneo Mecánico / Logs Read-Only (Hydrogen Medium)",
            "Orquestación & Integración en Disco (Local AGY Neon High)"
        ]);
        _workloadCombo.SelectedIndex = 0;
        _workloadCombo.SelectedIndexChanged += (_, _) => Recalculate();

        var lblHandoff = new Label { Text = "Handoff ID:", Location = new Point(445, 14), AutoSize = true, ForeColor = DarkTheme.TextMuted };
        _handoffIdBox = new TextBox
        {
            Location = new Point(525, 11),
            Width = 180,
            Text = $"GOB-{DateTime.Now:yyyyMMdd}-01",
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };
        _handoffIdBox.TextChanged += (_, _) => Recalculate();

        var lblWs = new Label { Text = "Workspace:", Location = new Point(12, 52), AutoSize = true, ForeColor = DarkTheme.TextMuted };
        _workspaceBox = new TextBox
        {
            Location = new Point(115, 49),
            Width = 590,
            Text = @"F:\08 - Desarrollo\AgyPulse",
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };
        _workspaceBox.TextChanged += (_, _) => Recalculate();

        var btnCopyCmd = DarkTheme.CreateActionButton("Copiar Comando CLI", DarkTheme.AccentBlue, 175);
        btnCopyCmd.Location = new Point(725, 10);
        btnCopyCmd.Height = 32;
        btnCopyCmd.Click += (_, _) => CopySafe(_commandOutput?.Text ?? string.Empty);

        var btnLaunchPs = DarkTheme.CreateActionButton("Abrir PowerShell Aquí", DarkTheme.AccentGreen, 175);
        btnLaunchPs.Location = new Point(725, 48);
        btnLaunchPs.Height = 32;
        btnLaunchPs.Click += (_, _) => LaunchPowerShellInWorkspace(_workspaceBox.Text);

        topPanel.Controls.AddRange([lblTask, _workloadCombo, lblHandoff, _handoffIdBox, lblWs, _workspaceBox, btnCopyCmd, btnLaunchPs]);

        var recCard = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = DarkTheme.BgCard, Padding = new Padding(12) };
        _recommendationHeader = new Label { Dock = DockStyle.Top, Height = 24, Font = new Font("Segoe UI", 10.5f, FontStyle.Bold), ForeColor = DarkTheme.AccentGreen };
        _rationaleLabel = new Label { Dock = DockStyle.Bottom, Height = 20, ForeColor = DarkTheme.TextMuted };
        recCard.Controls.Add(_rationaleLabel);
        recCard.Controls.Add(_recommendationHeader);

        var lblCmdTitle = new Label { Dock = DockStyle.Top, Height = 24, Text = "Comando CLI Windows PowerShell 5.1 (con candado --settings useG1Credits=false):", ForeColor = DarkTheme.TextMuted, Padding = new Padding(0, 6, 0, 0) };
        _commandOutput = new TextBox
        {
            Dock = DockStyle.Top,
            Height = 90,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9.5f),
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };

        var lblHandoffTitle = new Label { Dock = DockStyle.Top, Height = 24, Text = "Plantilla de Handoff Read-Only (guardar en scratch\\<HandoffId>_prompt.md):", ForeColor = DarkTheme.TextMuted, Padding = new Padding(0, 6, 0, 0) };
        _handoffOutput = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = new Font("Consolas", 9.5f),
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };

        Controls.Add(_handoffOutput);
        Controls.Add(lblHandoffTitle);
        Controls.Add(_commandOutput);
        Controls.Add(lblCmdTitle);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10 });
        Controls.Add(recCard);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10 });
        Controls.Add(topPanel);

        Recalculate();
    }

    // Snapshot de cuota vivo -> recalcula recomendación 3-Pools y comando CLI -> UI sincronizada
    public void UpdateQuota(QuotaSnapshot? snapshot)
    {
        _currentSnapshot = snapshot;
        Recalculate();
    }

    public void SetWorkspace(string workspacePath)
    {
        if (!string.IsNullOrWhiteSpace(workspacePath))
        {
            _workspaceBox.Text = workspacePath;
        }
    }

    private void Recalculate()
    {
        var kind = (AgentWorkloadKind)Math.Clamp(_workloadCombo.SelectedIndex, 0, 3);
        var rec = MultiPoolCommandBuilder.Recommend(kind, _currentSnapshot, _workspaceBox.Text, _handoffIdBox.Text);
        _recommendationHeader.Text = $"Ruta recomendada: {rec.PoolLabel} · {rec.DisplayModel} ({rec.EffortLabel})";
        _rationaleLabel.Text = rec.Rationale;
        _commandOutput.Text = rec.PowerShellCommand;
        _handoffOutput.Text = rec.HandoffTemplate;
    }

    private static void CopySafe(string text)
    {
        try
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                Clipboard.SetText(text);
            }
        }
        catch
        {
            // Ignorar bloqueo momentáneo del portapapeles de Windows.
        }
    }

    // Ruta del proyecto -> abre consola PowerShell posicionada en el repo -> acceso rápido sin shell injection
    private static void LaunchPowerShellInWorkspace(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                WorkingDirectory = path,
                UseShellExecute = true
            });
        }
        catch
        {
            // Ignorar si powershell.exe no está accesible.
        }
    }
}

public sealed class ConversationsAndWorkspacesTab : TabPage
{
    private readonly IAgyCliRunner _cliRunner;
    private readonly DataGridView _workspacesGrid;
    private readonly TextBox _conversationsOutput;
    private readonly NumericUpDown _numKeepRecent;

    public event Action<string>? WorkspaceSelectedForDispatcher;

    public ConversationsAndWorkspacesTab(IAgyCliRunner cliRunner) : base("Conversaciones & Specs")
    {
        _cliRunner = cliRunner;
        BackColor = DarkTheme.BgWindow;
        ForeColor = DarkTheme.TextPrimary;
        Padding = new Padding(16);

        var wsHeader = new Panel { Dock = DockStyle.Top, Height = 36 };
        var lblWs = new Label
        {
            Text = "Workspaces Spec Kit Locales (.specify/feature.json · rama Git · prompt.txt)",
            Dock = DockStyle.Left,
            Width = 560,
            Font = new Font("Segoe UI", 10f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        var btnOpenWsTerminal = DarkTheme.CreateActionButton("Abrir PowerShell en Repo", DarkTheme.AccentBlue, 190);
        btnOpenWsTerminal.Dock = DockStyle.Right;
        btnOpenWsTerminal.Height = 30;
        btnOpenWsTerminal.Click += (_, _) => OpenSelectedWorkspaceTerminal();

        var btnSendToDispatch = DarkTheme.CreateActionButton("Usar en 3-Pools", DarkTheme.AccentGreen, 145);
        btnSendToDispatch.Dock = DockStyle.Right;
        btnSendToDispatch.Height = 30;
        btnSendToDispatch.Click += (_, _) => SendSelectedWorkspaceToDispatcher();

        wsHeader.Controls.Add(lblWs);
        wsHeader.Controls.Add(btnSendToDispatch);
        wsHeader.Controls.Add(btnOpenWsTerminal);

        _workspacesGrid = new DataGridView
        {
            Dock = DockStyle.Top,
            Height = 195,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = DarkTheme.BgInput,
            BorderStyle = BorderStyle.None,
            EnableHeadersVisualStyles = false,
            ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = DarkTheme.BgCard, ForeColor = DarkTheme.TextPrimary, Font = new Font("Segoe UI", 9f, FontStyle.Bold) },
            DefaultCellStyle = new DataGridViewCellStyle { BackColor = DarkTheme.BgInput, ForeColor = DarkTheme.TextPrimary, SelectionBackColor = Color.FromArgb(37, 99, 235), SelectionForeColor = Color.White }
        };
        _workspacesGrid.Columns.Add("Name", "Proyecto");
        _workspacesGrid.Columns.Add("Branch", "Rama Git");
        _workspacesGrid.Columns.Add("Feature", "Spec Activa (.specify/feature.json)");
        _workspacesGrid.Columns.Add("Prompt", "Último prompt.txt");
        _workspacesGrid.Columns.Add("Path", "Ruta");
        _workspacesGrid.Columns[0].FillWeight = 16;
        _workspacesGrid.Columns[1].FillWeight = 18;
        _workspacesGrid.Columns[2].FillWeight = 28;
        _workspacesGrid.Columns[3].FillWeight = 14;
        _workspacesGrid.Columns[4].FillWeight = 24;

        var convToolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(0, 8, 0, 4) };
        var btnList = DarkTheme.CreateActionButton("Listar Conversaciones", DarkTheme.AccentBlue, 175);
        btnList.Height = 32;
        btnList.Click += async (_, _) => await RunConversationCommandAsync(AgyCommandBuilder.BuildConversationListArgs(25, "size"));

        var btnCompact = DarkTheme.CreateActionButton("Compactar Ociosas", Color.FromArgb(71, 85, 105), 160);
        btnCompact.Height = 32;
        btnCompact.Click += async (_, _) => await RunConversationCommandAsync(AgyCommandBuilder.BuildConversationCompactArgs());

        var lblKeep = new Label { Text = "Conservar recientes:", AutoSize = true, Margin = new Padding(8, 8, 4, 0), ForeColor = DarkTheme.TextMuted };
        _numKeepRecent = new NumericUpDown
        {
            Minimum = 5,
            Maximum = 200,
            Value = 20,
            Width = 60,
            Margin = new Padding(0, 5, 8, 0),
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary
        };

        var btnDryClean = DarkTheme.CreateActionButton("Simular Limpieza", DarkTheme.AccentAmber, 150);
        btnDryClean.Height = 32;
        btnDryClean.Click += async (_, _) => await RunConversationCommandAsync(AgyCommandBuilder.BuildConversationCleanKeepRecentArgs((int)_numKeepRecent.Value, dryRun: true));

        var btnRealClean = DarkTheme.CreateActionButton("Limpiar Antiguas", DarkTheme.AccentRed, 145);
        btnRealClean.Height = 32;
        btnRealClean.Click += async (_, _) =>
        {
            var keep = (int)_numKeepRecent.Value;
            var confirm = MessageBox.Show(
                this,
                $"¿Confirmás eliminar conversaciones antiguas de agy CLI conservando las {keep} más recientes?",
                "Confirmar limpieza de conversaciones",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);
            if (confirm == DialogResult.Yes)
            {
                await RunConversationCommandAsync(AgyCommandBuilder.BuildConversationCleanKeepRecentArgs(keep, dryRun: false));
            }
        };

        convToolbar.Controls.AddRange([btnList, btnCompact, lblKeep, _numKeepRecent, btnDryClean, btnRealClean]);

        _conversationsOutput = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Both,
            WordWrap = false,
            Font = new Font("Consolas", 9f),
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Text = "Hacé clic en 'Listar Conversaciones' para inspeccionar uso en disco (0 tokens)."
        };

        Controls.Add(_conversationsOutput);
        Controls.Add(convToolbar);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8 });
        Controls.Add(_workspacesGrid);
        Controls.Add(wsHeader);
    }

    // Rutas raíz configuradas -> escanea repositorios Spec Kit y puebla grilla -> vista instantánea
    public void RefreshWorkspaces(IReadOnlyList<string> roots)
    {
        var items = SpecKitWorkspaceScanner.ScanRoots(roots);
        _workspacesGrid.Rows.Clear();
        foreach (var ws in items)
        {
            _workspacesGrid.Rows.Add(
                ws.Name,
                ws.GitBranch,
                ws.ActiveFeature,
                ws.PromptUpdatedLocal?.ToString("dd/MM HH:mm") ?? "-",
                ws.FullPath);
        }
    }

    private async Task RunConversationCommandAsync(IReadOnlyList<string> args)
    {
        try
        {
            if (IsDisposed || _conversationsOutput.IsDisposed)
            {
                return;
            }

            _conversationsOutput.Text = $"Ejecutando: agy {string.Join(' ', args)} ...";
            var res = await _cliRunner.RunAsync(args, TimeSpan.FromSeconds(30));

            if (IsDisposed || _conversationsOutput.IsDisposed)
            {
                return;
            }

            _conversationsOutput.Text = res.Succeeded
                ? (string.IsNullOrWhiteSpace(res.StandardOutput) ? "(sin salida)" : res.StandardOutput)
                : $"Error (exit {res.ExitCode}): {res.StandardError}\r\n{res.StandardOutput}";
        }
        catch (Exception ex)
        {
            if (!IsDisposed && !_conversationsOutput.IsDisposed)
            {
                _conversationsOutput.Text = $"Error al ejecutar agy conversations: {ex.Message}";
            }
        }
    }

    private string? GetSelectedWorkspacePath() =>
        _workspacesGrid.SelectedRows.Count > 0
            ? _workspacesGrid.SelectedRows[0].Cells[4].Value?.ToString()
            : null;

    private void SendSelectedWorkspaceToDispatcher()
    {
        var path = GetSelectedWorkspacePath();
        if (!string.IsNullOrWhiteSpace(path))
        {
            WorkspaceSelectedForDispatcher?.Invoke(path);
        }
    }

    private void OpenSelectedWorkspaceTerminal()
    {
        var path = GetSelectedWorkspacePath();
        if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
        {
            try
            {
                Process.Start(new ProcessStartInfo { FileName = "powershell.exe", WorkingDirectory = path, UseShellExecute = true });
            }
            catch
            {
                // Ignorar si powershell.exe no está accesible.
            }
        }
    }
}
