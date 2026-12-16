using QuotaPulse.Core.Ipc;

namespace QuotaPulse.Service;

internal static class Program
{
    // Punto de entrada headless -> adquiere Mutex exclusivo y mantiene vivo el servicio hasta shutdown -> código 0
    private static async Task<int> Main(string[] args)
    {
        var pipeName = IpcPipeName.ForCurrentUser();
        var mutexName = IpcPipeName.MutexForCurrentUser();

        using var serviceMutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
        if (!createdNew)
        {
            // Ya existe una instancia activa de QuotaPulse.Service para este usuario.
            return 0;
        }

        using var cancelCts = new CancellationTokenSource();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => cancelCts.Cancel();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancelCts.Cancel();
        };

        await using var host = new QuotaPulseServiceHost(pipeName);
        host.Start();

        try
        {
            var cancelTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            using var reg = cancelCts.Token.Register(() => cancelTcs.TrySetResult());
            await Task.WhenAny(host.ShutdownTask, cancelTcs.Task).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Apagado limpio por señal del sistema operativo.
        }

        return 0;
    }
}
