using System.Diagnostics;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Workspaces;

namespace QuotaPulse.App.Forms;

public sealed class MultiPoolDispatcherView : Panel
{
    private readonly ComboBox _workloadCombo;
    private readonly TextBox _workspaceBox;
    private readonly TextBox _handoffIdBox;
    private readonly Label _recommendationHeader;
    private readonly Label _rationaleLabel;
    private readonly TextBox _commandOutput;
    private readonly TextBox _handoffOutput;
    private QuotaSnapshot? _currentSnapshot;

    public event Action<string>? StatusToastRequested;

    public MultiPoolDispatcherView()
    {
        Dock = DockStyle.Fill;
        BackColor = DarkTheme.BgWindow;
        ForeColor = DarkTheme.TextPrimary;
        Padding = new Padding(20, 14, 20, 16);

        var topCard = new RoundedCardPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            MinimumSize = new Size(0, 108),
            Padding = new Padding(12)
        };

        var rowTask = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = DarkTheme.BgCard,
            Padding = new Padding(0, 0, 0, 6)
        };
        var lblTask = new Label { Text = "Tipo de tarea:", AutoSize = true, Margin = new Padding(0, 6, 6, 4), ForeColor = DarkTheme.TextMuted, BackColor = DarkTheme.BgCard };
        _workloadCombo = new ComboBox
        {
            Width = 315,
            Margin = new Padding(0, 2, 14, 4),
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            FlatStyle = FlatStyle.Flat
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

        var lblHandoff = new Label { Text = "Handoff ID:", AutoSize = true, Margin = new Padding(0, 6, 6, 4), ForeColor = DarkTheme.TextMuted, BackColor = DarkTheme.BgCard };
        _handoffIdBox = new TextBox
        {
            Width = 165,
            Margin = new Padding(0, 3, 4, 4),
            Text = $"GOB-{DateTime.Now:yyyyMMdd}-01",
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };
        _handoffIdBox.TextChanged += (_, _) => Recalculate();
        rowTask.Controls.AddRange([lblTask, _workloadCombo, lblHandoff, _handoffIdBox]);

        var rowWs = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = DarkTheme.BgCard,
            Padding = new Padding(0, 2, 0, 0)
        };
        var lblWs = new Label { Text = "Workspace:", AutoSize = true, Margin = new Padding(0, 7, 6, 4), ForeColor = DarkTheme.TextMuted, BackColor = DarkTheme.BgCard };
        _workspaceBox = new TextBox
        {
            Width = 330,
            Margin = new Padding(0, 4, 10, 4),
            Text = @"F:\08 - Desarrollo\QuotaPulse",
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };
        _workspaceBox.TextChanged += (_, _) => Recalculate();

        var btnCopyCmd = DarkTheme.CreateActionButton("Copiar Comando CLI", DarkTheme.AccentBlue, 155);
        btnCopyCmd.Height = 32;
        btnCopyCmd.Click += (_, _) =>
        {
            CopySafe(_commandOutput?.Text ?? string.Empty);
            StatusToastRequested?.Invoke("Comando CLI PowerShell 5.1 copiado al portapapeles.");
        };

        var btnLaunchPs = DarkTheme.CreateActionButton("Abrir PowerShell", DarkTheme.AccentGreen, 135);
        btnLaunchPs.Height = 32;
        btnLaunchPs.Click += (_, _) => LaunchPowerShellInWorkspace(_workspaceBox.Text);

        rowWs.Controls.AddRange([lblWs, _workspaceBox, btnCopyCmd, btnLaunchPs]);
        topCard.Controls.Add(rowWs);
        topCard.Controls.Add(rowTask);

        var recCard = new RoundedCardPanel { Dock = DockStyle.Top, Height = 68, Padding = new Padding(14) };
        _recommendationHeader = new Label { Dock = DockStyle.Top, Height = 24, Font = DarkTheme.FontHeading, ForeColor = DarkTheme.AccentGreen, BackColor = DarkTheme.BgCard };
        _rationaleLabel = new Label { Dock = DockStyle.Bottom, Height = 20, ForeColor = DarkTheme.TextMuted, BackColor = DarkTheme.BgCard };
        recCard.Controls.Add(_rationaleLabel);
        recCard.Controls.Add(_recommendationHeader);

        var lblCmdTitle = new Label { Dock = DockStyle.Top, Height = 26, Text = "Comando CLI Windows PowerShell 5.1 (con candado --settings '{\"useG1Credits\":false}'):", ForeColor = DarkTheme.TextMuted, Padding = new Padding(2, 8, 0, 0) };
        _commandOutput = new TextBox
        {
            Dock = DockStyle.Top,
            Height = 84,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = DarkTheme.FontMono,
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.AccentCyan,
            BorderStyle = BorderStyle.FixedSingle
        };

        var lblHandoffTitle = new Label { Dock = DockStyle.Top, Height = 26, Text = "Plantilla de Handoff Read-Only (guardar en scratch\\<HandoffId>_prompt.md):", ForeColor = DarkTheme.TextMuted, Padding = new Padding(2, 8, 0, 0) };
        _handoffOutput = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Font = DarkTheme.FontMono,
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle
        };

        Controls.Add(_handoffOutput);
        Controls.Add(lblHandoffTitle);
        Controls.Add(_commandOutput);
        Controls.Add(lblCmdTitle);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10, BackColor = DarkTheme.BgWindow });
        Controls.Add(recCard);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 10, BackColor = DarkTheme.BgWindow });
        Controls.Add(topCard);

        Recalculate();
    }

    // Snapshot de cuota vivo -> recalcula recomendación 3-Pools y comando CLI -> vista sincronizada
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

    private static void LaunchPowerShellInWorkspace(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            return;
        }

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

public sealed class ConversationsAndWorkspacesView : Panel
{
    private readonly IAgyCliRunner _cliRunner;
    private readonly DataGridView _workspacesGrid;
    private readonly TextBox _conversationsOutput;
    private readonly NumericUpDown _numKeepRecent;

    public event Action<string>? WorkspaceSelectedForDispatcher;
    public event Action<string>? StatusToastRequested;

    public ConversationsAndWorkspacesView(IAgyCliRunner cliRunner)
    {
        _cliRunner = cliRunner;
        Dock = DockStyle.Fill;
        BackColor = DarkTheme.BgWindow;
        ForeColor = DarkTheme.TextPrimary;
        Padding = new Padding(20, 14, 20, 16);

        var wsHeader = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            BackColor = DarkTheme.BgWindow,
            Padding = new Padding(0, 0, 0, 6)
        };
        var lblWs = new Label
        {
            Text = "Workspaces Spec Kit (.specify/feature.json · rama · prompt.txt)",
            AutoSize = true,
            Margin = new Padding(0, 7, 12, 4),
            Font = DarkTheme.FontSubheading,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var btnPrompt = DarkTheme.CreateActionButton("Ver prompt.txt", Color.FromArgb(71, 85, 105), 122);
        btnPrompt.Height = 30;
        btnPrompt.Click += (_, _) => PreviewSelectedPromptTxt();

        var btnSendToDispatch = DarkTheme.CreateActionButton("Usar en 3-Pools", DarkTheme.AccentGreen, 125);
        btnSendToDispatch.Height = 30;
        btnSendToDispatch.Click += (_, _) => SendSelectedWorkspaceToDispatcher();

        var btnOpenWsTerminal = DarkTheme.CreateActionButton("PowerShell Aquí", DarkTheme.AccentBlue, 128);
        btnOpenWsTerminal.Height = 30;
        btnOpenWsTerminal.Click += (_, _) => OpenSelectedWorkspaceTerminal();

        wsHeader.Controls.AddRange([lblWs, btnPrompt, btnSendToDispatch, btnOpenWsTerminal]);

        _workspacesGrid = new DataGridView
        {
            Dock = DockStyle.Top,
            Height = 200,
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
        DarkTheme.EnableDoubleBuffer(_workspacesGrid);
        _workspacesGrid.Columns.Add("Name", "Proyecto");
        _workspacesGrid.Columns.Add("Branch", "Rama Git");
        _workspacesGrid.Columns.Add("Feature", "Spec Activa (.specify/feature.json)");
        _workspacesGrid.Columns.Add("Prompt", "Último prompt.txt");
        _workspacesGrid.Columns.Add("Path", "Ruta");
        _workspacesGrid.Columns[0].FillWeight = 16;
        _workspacesGrid.Columns[1].FillWeight = 16;
        _workspacesGrid.Columns[2].FillWeight = 30;
        _workspacesGrid.Columns[3].FillWeight = 14;
        _workspacesGrid.Columns[4].FillWeight = 24;

        var convToolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            Padding = new Padding(0, 8, 0, 4),
            BackColor = DarkTheme.BgWindow
        };
        var btnList = DarkTheme.CreateActionButton("Listar Conversaciones", DarkTheme.AccentBlue, 170);
        btnList.Height = 32;
        btnList.Click += async (_, _) => await RunConversationCommandAsync(AgyCommandBuilder.BuildConversationListArgs(25, "size"));

        var btnCompact = DarkTheme.CreateActionButton("Compactar Ociosas", Color.FromArgb(71, 85, 105), 155);
        btnCompact.Height = 32;
        btnCompact.Click += async (_, _) => await RunConversationCommandAsync(AgyCommandBuilder.BuildConversationCompactArgs());

        var lblKeep = new Label { Text = "Conservar:", AutoSize = true, Margin = new Padding(6, 8, 4, 0), ForeColor = DarkTheme.TextMuted };
        _numKeepRecent = new NumericUpDown
        {
            Minimum = 5,
            Maximum = 200,
            Value = 20,
            Width = 58,
            Margin = new Padding(0, 5, 8, 0),
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary
        };

        var btnDryClean = DarkTheme.CreateActionButton("Simular Limpieza", DarkTheme.AccentAmber, 140);
        btnDryClean.Height = 32;
        btnDryClean.Click += async (_, _) => await RunConversationCommandAsync(AgyCommandBuilder.BuildConversationCleanKeepRecentArgs((int)_numKeepRecent.Value, dryRun: true));

        var btnRealClean = DarkTheme.CreateActionButton("Limpiar Antiguas", DarkTheme.AccentRed, 140);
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
            Font = DarkTheme.FontMono,
            BackColor = DarkTheme.BgInput,
            ForeColor = DarkTheme.TextPrimary,
            BorderStyle = BorderStyle.FixedSingle,
            Text = "Hacé clic en 'Listar Conversaciones' para inspeccionar uso en disco (0 tokens)."
        };

        Controls.Add(_conversationsOutput);
        Controls.Add(convToolbar);
        Controls.Add(new Panel { Dock = DockStyle.Top, Height = 8, BackColor = DarkTheme.BgWindow });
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

    // Repo seleccionado -> muestra vista previa oscura de prompt.txt en diálogo modal -> lectura rápida de relevo
    private void PreviewSelectedPromptTxt()
    {
        var path = GetSelectedWorkspacePath();
        if (string.IsNullOrWhiteSpace(path))
        {
            StatusToastRequested?.Invoke("Seleccioná un workspace en la tabla para ver su prompt.txt.");
            return;
        }

        var promptPath = Path.Combine(path, "prompt.txt");
        if (!File.Exists(promptPath))
        {
            StatusToastRequested?.Invoke($"No existe prompt.txt en {Path.GetFileName(path)}.");
            return;
        }

        try
        {
            var content = File.ReadAllText(promptPath);
            using var dialog = new Form
            {
                Text = $"prompt.txt — {Path.GetFileName(path)}",
                Size = new Size(760, 520),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = DarkTheme.BgWindow,
                ForeColor = DarkTheme.TextPrimary
            };
            dialog.HandleCreated += (_, _) => DarkTheme.ApplyDarkTitleBar(dialog);
            var box = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                Font = DarkTheme.FontMono,
                BackColor = DarkTheme.BgInput,
                ForeColor = DarkTheme.TextPrimary,
                Text = content
            };
            dialog.Controls.Add(box);
            dialog.ShowDialog(FindForm());
        }
        catch (Exception ex)
        {
            StatusToastRequested?.Invoke($"No se pudo leer prompt.txt: {ex.Message}");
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
