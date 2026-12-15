using System.Diagnostics;
using QuotaPulse.App.Forms;
using QuotaPulse.App.Tray;
using QuotaPulse.Core.Autostart;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Ipc;
using QuotaPulse.Core.Pulse;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using Microsoft.Win32;

namespace QuotaPulse.App;

public sealed class ResidentApplicationContext : ApplicationContext
{
    private readonly SynchronizationContext _uiContext;
    private readonly AppConfigStore _configStore;
    private readonly PulseStateStore _stateStore;
    private readonly RotatedJsonlLedger _ledger;
    private readonly IAgyCliRunner _cliRunner;
    private readonly FileSystemBillingProbe _billingProbe;
    private readonly BillingAndSubscriptionGuard _billingGuard;
    private readonly ICodexCliRunner _codexRunner;
    private readonly FileSystemCodexBillingProbe _codexBillingProbe;
    private readonly CodexBillingGuard _codexBillingGuard;
    private readonly PulseEngine _engine;
    private readonly PulseSchedulerHost _scheduler;
    private readonly ResidentIpcServer _ipcServer;
    private readonly RegistryRunAutostartManager _autostartManager;
    private readonly TrayHudController _trayHud;
    private ControlCenterForm? _controlCenter;
    private bool _disposed;

    public ResidentApplicationContext(string pipeName, bool openWindowOnStart)
    {
        _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
        _configStore = new AppConfigStore();
        _stateStore = new PulseStateStore();
        _ledger = new RotatedJsonlLedger();
        _cliRunner = new ProcessAgyCliRunner();
        _billingProbe = new FileSystemBillingProbe();
        _billingGuard = new BillingAndSubscriptionGuard(_billingProbe);
        _codexRunner = new ProcessCodexCliRunner();
        _codexBillingProbe = new FileSystemCodexBillingProbe();
        _codexBillingGuard = new CodexBillingGuard(_codexBillingProbe);
        _engine = new PulseEngine(_cliRunner, _billingGuard, _configStore, _stateStore, _ledger, null, _codexRunner, _codexBillingGuard);
        _scheduler = new PulseSchedulerHost(_engine);
        _autostartManager = new RegistryRunAutostartManager();
        _trayHud = new TrayHudController(_autostartManager.IsEnabled());
        _ipcServer = new ResidentIpcServer(pipeName, HandleIpcRequestAsync);

        WireEvents();
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        _ipcServer.Start();
        _scheduler.Start();

        _trayHud.UpdateFromState(_stateStore.Load(), _configStore.Load(), _autostartManager.IsEnabled());
        if (openWindowOnStart)
        {
            ShowOrActivateControlCenter();
        }
    }

    // Eventos de bandeja y scheduler -> conecta acciones asíncronas sobre ambos pools -> respuesta segura
    private void WireEvents()
    {
        _scheduler.EvaluationCompleted += (_, eval) =>
        {
            var shouldNotify = eval.PulseFired || eval.Status is PulseEngineStatus.PausedBilling or PulseEngineStatus.CircuitBreakerTripped;
            _uiContext.Post(_ => RefreshUiOnSta(notifyUser: shouldNotify), null);
        };

        _trayHud.OpenControlCenterRequested += (_, _) => ShowOrActivateControlCenter();
        _trayHud.RefreshRequested += async (_, _) => await RunSafeUiActionAsync(() => _scheduler.RunNowAsync(forceManualPulse: false, queryOnly: true));
        _trayHud.ForcePulseRequested += async (_, target) => await RunSafeUiActionAsync(() => _scheduler.RunNowAsync(forceManualPulse: true, queryOnly: false, target: target));
        _trayHud.PauseMinutesRequested += async (_, mins) => await RunSafeUiActionAsync(async () =>
        {
            await _engine.PauseAsync(TimeSpan.FromMinutes(mins));
            _uiContext.Post(_ => RefreshUiOnSta(notifyUser: false), null);
        });
        _trayHud.ResumeRequested += async (_, _) => await RunSafeUiActionAsync(async () =>
        {
            await _engine.ResumeAsync(resetCircuitBreaker: true);
            _scheduler.TriggerImmediateEvaluation();
            _uiContext.Post(_ => RefreshUiOnSta(notifyUser: false), null);
        });
        _trayHud.ToggleAutostartRequested += (_, _) => ToggleAutostart();
        _trayHud.ExitRequested += (_, _) => ExitThread();
    }

    private static async Task RunSafeUiActionAsync(Func<Task> action)
    {
        try
        {
            await action().ConfigureAwait(false);
        }
        catch
        {
            // Evita que un fallo transitorio en handler async void cierre el proceso residente.
        }
    }

    // Solicitud explícita del usuario -> abre o trae al frente ControlCenterForm liberándolo al cerrar -> baja RAM
    public void ShowOrActivateControlCenter()
    {
        if (_disposed)
        {
            return;
        }

        if (_controlCenter is not null && !_controlCenter.IsDisposed)
        {
            if (_controlCenter.WindowState == FormWindowState.Minimized)
            {
                _controlCenter.WindowState = FormWindowState.Normal;
            }

            _controlCenter.Activate();
            RefreshUiOnSta(notifyUser: false);
            return;
        }

        var form = new ControlCenterForm(_cliRunner);
        form.RefreshClicked += async () => await _scheduler.RunNowAsync(forceManualPulse: false, queryOnly: true);
        form.ForcePulseClicked += async target => await _scheduler.RunNowAsync(forceManualPulse: true, queryOnly: false, target: target);
        form.PauseClicked += async mins =>
        {
            await _engine.PauseAsync(TimeSpan.FromMinutes(mins));
            _uiContext.Post(_ => RefreshUiOnSta(notifyUser: false), null);
        };
        form.ResumeClicked += async () =>
        {
            await _engine.ResumeAsync(resetCircuitBreaker: true);
            _scheduler.TriggerImmediateEvaluation();
            _uiContext.Post(_ => RefreshUiOnSta(notifyUser: false), null);
        };
        form.SaveSettingsClicked += async (cfg, enableAutostart) =>
        {
            _configStore.Save(cfg);
            ApplyAutostartSetting(enableAutostart);
            _scheduler.TriggerImmediateEvaluation();
            await Task.CompletedTask;
            _uiContext.Post(_ => RefreshUiOnSta(notifyUser: false), null);
        };
        form.FormClosed += (_, _) =>
        {
            _controlCenter?.Dispose();
            _controlCenter = null;
        };

        _controlCenter = form;
        RefreshUiOnSta(notifyUser: false);
        form.Show();
        form.Activate();
    }

    // Hilo STA -> sincroniza ícono dual-arc de bandeja y formulario abierto con estado actual -> UI coherente
    private void RefreshUiOnSta(bool notifyUser)
    {
        if (_disposed)
        {
            return;
        }

        var state = _stateStore.Load();
        var config = _configStore.Load();
        var autostart = _autostartManager.IsEnabled();
        _trayHud.UpdateFromState(state, config, autostart, notifyUser);

        if (_controlCenter is not null && !_controlCenter.IsDisposed)
        {
            _controlCenter.BindData(state, config, _billingProbe.Probe(), _ledger.ReadRecent(100), autostart, _codexBillingProbe.Probe());
        }
    }

    private void ToggleAutostart()
    {
        ApplyAutostartSetting(!_autostartManager.IsEnabled());
        RefreshUiOnSta(notifyUser: false);
    }

    private void ApplyAutostartSetting(bool enable)
    {
        if (enable)
        {
            var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrWhiteSpace(exePath))
            {
                _autostartManager.Enable(exePath);
            }
        }
        else
        {
            _autostartManager.Disable();
        }
    }

    private void OnPowerModeChanged(object? sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Resume)
        {
            _scheduler.TriggerImmediateEvaluation();
        }
    }

    // Petición IPC desde CLI o segunda instancia -> ejecuta acción sobre el pool indicado -> IpcResponse JSON
    private async Task<IpcResponse> HandleIpcRequestAsync(IpcRequest request, CancellationToken ct)
    {
        var pid = Environment.ProcessId;
        switch (request.Command.Trim().ToLowerInvariant())
        {
            case "status":
                var state = _stateStore.Load();
                return new IpcResponse(true, state.LastStatusMessage, state, _configStore.Load(), pid);

            case "refresh":
                var refreshed = await _scheduler.RunNowAsync(forceManualPulse: false, queryOnly: true, ct, request.Target).ConfigureAwait(false);
                return new IpcResponse(true, refreshed.Message, _stateStore.Load(), _configStore.Load(), pid);

            case "pulse-now":
                var pulsed = await _scheduler.RunNowAsync(forceManualPulse: true, queryOnly: false, ct, request.Target).ConfigureAwait(false);
                return new IpcResponse(pulsed.BillingResult.IsAllowed, pulsed.Message, _stateStore.Load(), _configStore.Load(), pid);

            case "pause":
                var mins = Math.Clamp(request.PauseMinutes ?? 60, 1, 1440);
                var paused = await _engine.PauseAsync(TimeSpan.FromMinutes(mins), ct, request.Target).ConfigureAwait(false);
                _uiContext.Post(_ => RefreshUiOnSta(notifyUser: false), null);
                return new IpcResponse(true, paused.LastStatusMessage, paused, _configStore.Load(), pid);

            case "resume":
                var resumed = await _engine.ResumeAsync(request.ResetCircuitBreaker ?? true, ct, request.Target).ConfigureAwait(false);
                _scheduler.TriggerImmediateEvaluation();
                _uiContext.Post(_ => RefreshUiOnSta(notifyUser: false), null);
                return new IpcResponse(true, resumed.LastStatusMessage, resumed, _configStore.Load(), pid);

            case "show-ui":
                _uiContext.Post(_ => ShowOrActivateControlCenter(), null);
                return new IpcResponse(true, "Ventana de Centro de Control abierta.", _stateStore.Load(), _configStore.Load(), pid);

            case "shutdown":
                _ = Task.Run(async () =>
                {
                    await Task.Delay(150, CancellationToken.None).ConfigureAwait(false);
                    _uiContext.Post(_ => ExitThread(), null);
                });
                return new IpcResponse(true, "Deteniendo residente QuotaPulse limpiamente.", _stateStore.Load(), null, pid);

            default:
                return new IpcResponse(false, $"Comando IPC desconocido: '{request.Command}'.", null, null, pid);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (!_disposed && disposing)
        {
            _disposed = true;
            SystemEvents.PowerModeChanged -= OnPowerModeChanged;
            _controlCenter?.Dispose();
            _trayHud.Dispose();
            _ipcServer.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _scheduler.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }

        base.Dispose(disposing);
    }
}
