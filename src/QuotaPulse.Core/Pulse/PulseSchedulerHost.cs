using QuotaPulse.Core.Storage;

namespace QuotaPulse.Core.Pulse;

public sealed class PulseSchedulerHost : IAsyncDisposable
{
    private static readonly TimeSpan MaxSleepSlice = TimeSpan.FromMinutes(15);

    private readonly PulseEngine _engine;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _wakeSignal = new(0, 1);
    private readonly CancellationTokenSource _cts = new();
    private Task? _workerTask;

    public event EventHandler<PulseEvaluationResult>? EvaluationCompleted;

    public PulseEvaluationResult? LatestResult { get; private set; }

    public PulseSchedulerHost(PulseEngine engine, TimeProvider? timeProvider = null)
    {
        _engine = engine;
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    // Arranque del residente -> lanza bucle determinista sin polling de tokens -> monitorea ventana 5h
    public void Start()
    {
        if (_workerTask is not null)
        {
            return;
        }

        _workerTask = Task.Run(() => RunLoopAsync(_cts.Token), _cts.Token);
    }

    // Evento externo (PowerModes.Resume o UI) -> despierta la espera de inmediato -> recalcula reloj UTC
    public void TriggerImmediateEvaluation()
    {
        if (_wakeSignal.CurrentCount == 0)
        {
            try
            {
                _wakeSignal.Release();
            }
            catch (SemaphoreFullException)
            {
                // Ya existe una señal pendiente.
            }
        }
    }

    // Solicitud directa (CLI/UI) -> ejecuta evaluación inmediata del pool elegido sin disparar pulso extra en queryOnly
    public async Task<PulseEvaluationResult> RunNowAsync(
        bool forceManualPulse = false,
        bool queryOnly = false,
        CancellationToken cancellationToken = default,
        Quota.PoolTarget target = Quota.PoolTarget.All)
    {
        var result = await _engine.EvaluateAsync(forceManualPulse, queryOnly, cancellationToken, target).ConfigureAwait(false);
        LatestResult = result;
        EvaluationCompleted?.Invoke(this, result);
        return result;
    }

    // Bucle principal del daemon -> evalúa estado y duerme en rebanadas hasta NextCheckUtc -> consumo CPU ~0%
    private async Task RunLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TimeSpan waitDuration;
            try
            {
                var result = await _engine.EvaluateAsync(forceManualPulse: false, queryOnly: false, ct).ConfigureAwait(false);
                LatestResult = result;
                EvaluationCompleted?.Invoke(this, result);

                var delta = result.NextCheckUtc - _timeProvider.GetUtcNow();
                waitDuration = delta <= TimeSpan.FromSeconds(5)
                    ? TimeSpan.FromSeconds(30)
                    : (delta > MaxSleepSlice ? MaxSleepSlice : delta);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                waitDuration = TimeSpan.FromMinutes(5);
            }

            try
            {
                await _wakeSignal.WaitAsync(waitDuration, ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        if (_workerTask is not null)
        {
            try
            {
                await _workerTask.WaitAsync(TimeSpan.FromSeconds(3)).ConfigureAwait(false);
            }
            catch
            {
                // Cierre limpio tras cancelación.
            }
        }

        _wakeSignal.Dispose();
        _cts.Dispose();
    }
}
