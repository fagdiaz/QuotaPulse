using System.Reflection;
using QuotaPulse.Core.Autostart;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Ipc;
using QuotaPulse.Core.Pulse;
using QuotaPulse.Core.Storage;

namespace QuotaPulse.Service;

public sealed class QuotaPulseServiceHost : IAsyncDisposable
{
    private readonly AppConfigStore _configStore;
    private readonly PulseStateStore _stateStore;
    private readonly PulseEngine _engine;
    private readonly PulseSchedulerHost _scheduler;
    private readonly ResidentIpcServer _ipcServer;
    private readonly RegistryRunAutostartManager _autostartManager;
    private readonly DateTimeOffset _startedAtUtc;
    private readonly TimeProvider _timeProvider;
    private readonly string _version;
    private readonly TaskCompletionSource _shutdownSignal = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private bool _disposed;

    public QuotaPulseServiceHost(
        string pipeName,
        string? dataDirectory = null,
        IAgyCliRunner? agyRunner = null,
        BillingAndSubscriptionGuard? billingGuard = null,
        ICodexCliRunner? codexRunner = null,
        CodexBillingGuard? codexBillingGuard = null,
        TimeProvider? timeProvider = null,
        RegistryRunAutostartManager? autostartManager = null)
    {
        _timeProvider = timeProvider ?? TimeProvider.System;
        _startedAtUtc = _timeProvider.GetUtcNow();
        _configStore = new AppConfigStore(dataDirectory);
        _stateStore = new PulseStateStore(dataDirectory);
        var ledger = new RotatedJsonlLedger(dataDirectory);
        var resolvedAgyRunner = agyRunner ?? new ProcessAgyCliRunner();
        var resolvedAgyGuard = billingGuard ?? new BillingAndSubscriptionGuard(new FileSystemBillingProbe());
        var resolvedCodexRunner = codexRunner ?? new ProcessCodexCliRunner();
        var resolvedCodexGuard = codexBillingGuard ?? new CodexBillingGuard(new FileSystemCodexBillingProbe());
        _autostartManager = autostartManager ?? new RegistryRunAutostartManager();
        _version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "2.1.0";

        _engine = new PulseEngine(
            resolvedAgyRunner,
            resolvedAgyGuard,
            _configStore,
            _stateStore,
            ledger,
            _timeProvider,
            resolvedCodexRunner,
            resolvedCodexGuard);
        _scheduler = new PulseSchedulerHost(_engine, _timeProvider);
        _ipcServer = new ResidentIpcServer(pipeName, HandleIpcRequestAsync);
    }

    public Task ShutdownTask => _shutdownSignal.Task;

    // Inicio del servicio headless -> arranca servidor IPC CurrentUserOnly y scheduler 24/7 -> servicio activo
    public void Start()
    {
        _ipcServer.Start();
        _scheduler.Start();
    }

    // Estado actual del proceso -> construye reporte de salud IPC (PID, uptime, próximo check) -> ServiceHealthInfo
    public ServiceHealthInfo BuildHealthSnapshot(QuotaPulseState? state = null)
    {
        var effectiveState = state ?? _stateStore.Load();
        var uptime = Math.Max(0, (long)(_timeProvider.GetUtcNow() - _startedAtUtc).TotalSeconds);
        return new ServiceHealthInfo(
            IsRunning: !_disposed,
            Pid: Environment.ProcessId,
            StartedAtUtc: _startedAtUtc,
            UptimeSeconds: uptime,
            Version: _version,
            ExecutablePath: Environment.ProcessPath,
            NextScheduledCheckUtc: effectiveState.NextScheduledCheckUtc,
            AutostartEnabled: _autostartManager.IsEnabled());
    }

    // Petición IPC de la app visual o CLI -> despacha health/status/pulse/config/shutdown -> IpcResponse JSON
    private async Task<IpcResponse> HandleIpcRequestAsync(IpcRequest request, CancellationToken ct)
    {
        var pid = Environment.ProcessId;
        switch (request.Command.Trim().ToLowerInvariant())
        {
            case "health":
            case "status":
                var state = _stateStore.Load();
                return new IpcResponse(true, state.LastStatusMessage, state, _configStore.Load(), pid, BuildHealthSnapshot(state));

            case "refresh":
                var refreshed = await _scheduler.RunNowAsync(forceManualPulse: false, queryOnly: true, ct, request.Target).ConfigureAwait(false);
                var refState = _stateStore.Load();
                return new IpcResponse(true, refreshed.Message, refState, _configStore.Load(), pid, BuildHealthSnapshot(refState));

            case "pulse-now":
                var pulsed = await _scheduler.RunNowAsync(forceManualPulse: true, queryOnly: false, ct, request.Target).ConfigureAwait(false);
                var pulseState = _stateStore.Load();
                return new IpcResponse(pulsed.BillingResult.IsAllowed, pulsed.Message, pulseState, _configStore.Load(), pid, BuildHealthSnapshot(pulseState));

            case "pause":
                var mins = Math.Clamp(request.PauseMinutes ?? 60, 1, 1440);
                var paused = await _engine.PauseAsync(TimeSpan.FromMinutes(mins), ct, request.Target).ConfigureAwait(false);
                return new IpcResponse(true, paused.LastStatusMessage, paused, _configStore.Load(), pid, BuildHealthSnapshot(paused));

            case "resume":
                var resumed = await _engine.ResumeAsync(request.ResetCircuitBreaker ?? true, ct, request.Target).ConfigureAwait(false);
                _scheduler.TriggerImmediateEvaluation();
                return new IpcResponse(true, resumed.LastStatusMessage, resumed, _configStore.Load(), pid, BuildHealthSnapshot(resumed));

            case "save-config":
                if (request.UpdatedConfig is null)
                {
                    return new IpcResponse(false, "Configuración vacía en solicitud save-config.", null, null, pid, BuildHealthSnapshot());
                }

                try
                {
                    var savedCfg = _configStore.Save(request.UpdatedConfig);
                    _scheduler.TriggerImmediateEvaluation();
                    var curState = _stateStore.Load();
                    return new IpcResponse(true, "Configuración guardada y aplicada por el servicio.", curState, savedCfg, pid, BuildHealthSnapshot(curState));
                }
                catch (Exception ex)
                {
                    return new IpcResponse(false, $"Error guardando configuración: {ex.Message}", null, null, pid, BuildHealthSnapshot());
                }

            case "shutdown":
                _ = Task.Run(async () =>
                {
                    await Task.Delay(150, CancellationToken.None).ConfigureAwait(false);
                    _shutdownSignal.TrySetResult();
                });
                var stOut = _stateStore.Load();
                return new IpcResponse(true, "Deteniendo servicio headless QuotaPulse limpiamente.", stOut, null, pid, BuildHealthSnapshot(stOut));

            default:
                return new IpcResponse(false, $"Comando IPC desconocido: '{request.Command}'.", null, null, pid, BuildHealthSnapshot());
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _shutdownSignal.TrySetResult();
        await _ipcServer.DisposeAsync().ConfigureAwait(false);
        await _scheduler.DisposeAsync().ConfigureAwait(false);
    }
}
