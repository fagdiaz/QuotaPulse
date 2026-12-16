using System.Diagnostics;
using QuotaPulse.App.Forms;
using QuotaPulse.Core.Autostart;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Ipc;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;

namespace QuotaPulse.App;

public sealed class VisualClientApplicationContext : ApplicationContext
{
    private readonly string _pipeName;
    private readonly AppConfigStore _configStore;
    private readonly PulseStateStore _stateStore;
    private readonly RotatedJsonlLedger _ledger;
    private readonly FileSystemBillingProbe _billingProbe;
    private readonly FileSystemCodexBillingProbe _codexBillingProbe;
    private readonly RegistryRunAutostartManager _autostartManager;
    private readonly ControlCenterForm _form;
    private readonly System.Windows.Forms.Timer _pollTimer;
    private int _pollInFlight;
    private bool _disposed;

    public VisualClientApplicationContext(string pipeName)
    {
        _pipeName = pipeName;
        _configStore = new AppConfigStore();
        _stateStore = new PulseStateStore();
        _ledger = new RotatedJsonlLedger();
        _billingProbe = new FileSystemBillingProbe();
        _codexBillingProbe = new FileSystemCodexBillingProbe();
        _autostartManager = new RegistryRunAutostartManager();

        _form = new ControlCenterForm(new ProcessAgyCliRunner());
        WireFormEvents();

        _pollTimer = new System.Windows.Forms.Timer { Interval = 3000 };
        _pollTimer.Tick += async (_, _) => await PollServiceAsync();
        _pollTimer.Start();

        _form.FormClosed += (_, _) => ExitThread();
        _form.Show();
        _form.Activate();
        _ = PollServiceAsync();
    }

    // Eventos de UI visual pura -> despacha comandos IPC al servicio headless sin ejecutar scheduler local -> async
    private void WireFormEvents()
    {
        _form.RefreshClicked += async () =>
        {
            var resp = await ResidentIpcClient.SendAsync(_pipeName, new IpcRequest("refresh"), connectTimeoutMs: 1200, readTimeoutSeconds: 30);
            if (resp is null)
            {
                await PollServiceAsync();
                throw new InvalidOperationException("El servicio está detenido. Inicialo primero para refrescar en vivo.");
            }

            await PollServiceAsync();
        };

        _form.ForcePulseClicked += async target =>
        {
            var resp = await ResidentIpcClient.SendAsync(_pipeName, new IpcRequest("pulse-now", Target: target), connectTimeoutMs: 1500, readTimeoutSeconds: 160);
            if (resp is null)
            {
                await PollServiceAsync();
                throw new InvalidOperationException("El servicio está detenido. Inicialo primero para enviar un pulso.");
            }

            await PollServiceAsync();
        };

        _form.PauseClicked += async mins =>
        {
            var resp = await ResidentIpcClient.SendAsync(_pipeName, new IpcRequest("pause", PauseMinutes: mins), connectTimeoutMs: 1200);
            if (resp is null)
            {
                throw new InvalidOperationException("El servicio está detenido.");
            }

            await PollServiceAsync();
        };

        _form.ResumeClicked += async () =>
        {
            var resp = await ResidentIpcClient.SendAsync(_pipeName, new IpcRequest("resume", ResetCircuitBreaker: true), connectTimeoutMs: 1200);
            if (resp is null)
            {
                throw new InvalidOperationException("El servicio está detenido.");
            }

            await PollServiceAsync();
        };

        _form.SaveSettingsClicked += async (cfg, enableAutostart) =>
        {
            ApplyServiceAutostart(enableAutostart);
            var resp = await ResidentIpcClient.SendAsync(_pipeName, new IpcRequest("save-config", UpdatedConfig: cfg), connectTimeoutMs: 1200);
            if (resp is null)
            {
                // Si el servicio está detenido, persistir localmente para el próximo arranque
                _configStore.Save(cfg);
            }
            else if (!resp.Success)
            {
                await PollServiceAsync();
                throw new InvalidOperationException(resp.Message);
            }

            await PollServiceAsync();
        };

        _form.StartServiceClicked += async () =>
        {
            var op = await ServiceLifecycleManager.StartServiceAsync(_pipeName);
            await PollServiceAsync();
            if (!op.Success)
            {
                throw new InvalidOperationException(op.Message);
            }
        };

        _form.StopServiceClicked += async () =>
        {
            var op = await ServiceLifecycleManager.StopServiceAsync(_pipeName);
            await PollServiceAsync();
            if (!op.Success)
            {
                throw new InvalidOperationException(op.Message);
            }
        };

        _form.RestartServiceClicked += async () =>
        {
            var op = await ServiceLifecycleManager.RestartServiceAsync(_pipeName);
            await PollServiceAsync();
            if (!op.Success)
            {
                throw new InvalidOperationException(op.Message);
            }
        };
    }

    // Timer de 3s (0 tokens) -> consulta estado y salud al servicio vía IPC con fallback local solo lectura -> UI
    private async Task PollServiceAsync()
    {
        if (_disposed || Interlocked.Exchange(ref _pollInFlight, 1) == 1)
        {
            return;
        }

        try
        {
            var snapshot = await Task.Run(async () =>
            {
                var resp = await ResidentIpcClient.SendAsync(_pipeName, new IpcRequest("status"), connectTimeoutMs: 750, readTimeoutSeconds: 8).ConfigureAwait(false);
                var health = resp is { Success: true, ServiceHealth: not null }
                    ? resp.ServiceHealth
                    : await ServiceLifecycleManager.GetHealthAsync(_pipeName).ConfigureAwait(false);
                var state = resp?.State ?? _stateStore.Load();
                var cfg = resp?.Config ?? _configStore.Load();
                var probe = _billingProbe.Probe();
                var codexProbe = _codexBillingProbe.Probe();
                var ledger = _ledger.ReadRecent(100);
                var autostart = _autostartManager.IsEnabled();
                return (state, cfg, probe, codexProbe, ledger, autostart, health);
            }).ConfigureAwait(false);

            if (!_disposed && !_form.IsDisposed)
            {
                void Bind()
                {
                    if (!_disposed && !_form.IsDisposed)
                    {
                        _form.BindData(snapshot.state, snapshot.cfg, snapshot.probe, snapshot.ledger, snapshot.autostart, snapshot.codexProbe, snapshot.health);
                    }
                }

                if (_form.InvokeRequired)
                {
                    _form.BeginInvoke(Bind);
                }
                else
                {
                    Bind();
                }
            }
        }
        catch
        {
            // Ignora fallo transitorio de sondeo IPC; el siguiente tick reintenta.
        }
        finally
        {
            Interlocked.Exchange(ref _pollInFlight, 0);
        }
    }

    private void ApplyServiceAutostart(bool enable)
    {
        if (enable)
        {
            var serviceExe = ServiceLifecycleManager.ResolveServiceExecutablePath(Environment.ProcessPath)
                ?? Environment.ProcessPath
                ?? Process.GetCurrentProcess().MainModule?.FileName;
            if (!string.IsNullOrWhiteSpace(serviceExe))
            {
                var isDedicatedService = serviceExe.EndsWith(ServiceLifecycleManager.ServiceExecutableName, StringComparison.OrdinalIgnoreCase);
                _autostartManager.Enable(serviceExe, arguments: isDedicatedService ? null : "--resident");
            }
        }
        else
        {
            _autostartManager.Disable();
            ServiceLifecycleManager.TryDeleteScheduledTask();
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (disposing)
        {
            _pollTimer.Stop();
            _pollTimer.Dispose();
            if (!_form.IsDisposed)
            {
                _form.Dispose();
            }
        }

        base.Dispose(disposing);
    }
}
