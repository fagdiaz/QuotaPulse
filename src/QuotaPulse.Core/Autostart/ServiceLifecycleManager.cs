using System.Diagnostics;
using QuotaPulse.Core.Ipc;
using QuotaPulse.Core.Storage;

namespace QuotaPulse.Core.Autostart;

public sealed record ServiceOperationResult(bool Success, string Message, ServiceHealthInfo? Health = null);

public static class ServiceLifecycleManager
{
    public const string ServiceExecutableName = "QuotaPulse.Service.exe";
    public const string ServiceProcessName = "QuotaPulse.Service";

    // Ruta del binario cliente -> localiza QuotaPulse.Service.exe en el mismo directorio o ruta estable -> ruta o null
    public static string? ResolveServiceExecutablePath(string? currentAppExePath = null)
    {
        var baseDir = !string.IsNullOrWhiteSpace(currentAppExePath)
            ? Path.GetDirectoryName(currentAppExePath)
            : AppContext.BaseDirectory;

        if (!string.IsNullOrWhiteSpace(baseDir))
        {
            var sibling = Path.Combine(baseDir, ServiceExecutableName);
            if (File.Exists(sibling))
            {
                return sibling;
            }
        }

        var installed = Path.Combine(QuotaPulsePaths.GetDefaultDataDirectory(), "bin", ServiceExecutableName);
        return File.Exists(installed) ? installed : null;
    }

    // Named Pipe del usuario -> consulta salud en vivo del servicio con 0 tokens -> ServiceHealthInfo
    public static async Task<ServiceHealthInfo> GetHealthAsync(
        string pipeName,
        CancellationToken cancellationToken = default)
    {
        var resp = await ResidentIpcClient.SendAsync(
            pipeName,
            new IpcRequest("health"),
            connectTimeoutMs: 750,
            readTimeoutSeconds: 8,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        if (resp is { Success: true, ServiceHealth: not null })
        {
            return resp.ServiceHealth;
        }

        if (resp is { Success: true, ResidentPid: not null })
        {
            return new ServiceHealthInfo(
                IsRunning: true,
                Pid: resp.ResidentPid,
                StartedAtUtc: null,
                UptimeSeconds: 0,
                Version: "2.1.0",
                ExecutablePath: null,
                NextScheduledCheckUtc: resp.State?.NextScheduledCheckUtc,
                AutostartEnabled: new RegistryRunAutostartManager().IsEnabled());
        }

        return new ServiceHealthInfo(
            IsRunning: false,
            Pid: null,
            StartedAtUtc: null,
            UptimeSeconds: 0,
            Version: "2.1.0",
            ExecutablePath: ResolveServiceExecutablePath(),
            NextScheduledCheckUtc: null,
            AutostartEnabled: new RegistryRunAutostartManager().IsEnabled());
    }

    // Solicitud de encendido -> lanza QuotaPulse.Service.exe oculto y espera confirmación IPC -> ServiceOperationResult
    public static async Task<ServiceOperationResult> StartServiceAsync(
        string pipeName,
        string? explicitServiceExePath = null,
        CancellationToken cancellationToken = default)
    {
        var current = await GetHealthAsync(pipeName, cancellationToken).ConfigureAwait(false);
        if (current.IsRunning)
        {
            return new ServiceOperationResult(true, $"El servicio QuotaPulse ya está corriendo (PID {current.Pid}).", current);
        }

        var exePath = !string.IsNullOrWhiteSpace(explicitServiceExePath)
            ? explicitServiceExePath.Trim()
            : ResolveServiceExecutablePath();

        if (string.IsNullOrWhiteSpace(exePath) || !File.Exists(exePath))
        {
            return new ServiceOperationResult(false, $"No se encontró {ServiceExecutableName}. Ejecutá scripts\\install-autostart.ps1.");
        }

        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? Environment.CurrentDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };
            using var startedProc = Process.Start(psi);
        }
        catch (Exception ex)
        {
            return new ServiceOperationResult(false, $"No se pudo iniciar {ServiceExecutableName}: {ex.Message}");
        }

        var deadline = DateTimeOffset.UtcNow.AddSeconds(6);
        while (DateTimeOffset.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(250, cancellationToken).ConfigureAwait(false);
            var health = await GetHealthAsync(pipeName, cancellationToken).ConfigureAwait(false);
            if (health.IsRunning)
            {
                return new ServiceOperationResult(true, $"Servicio QuotaPulse iniciado y activo (PID {health.Pid}).", health);
            }
        }

        return new ServiceOperationResult(false, "Se lanzó QuotaPulse.Service.exe pero no respondió por IPC dentro de 6s.");
    }

    // Solicitud de detención -> envía shutdown IPC y verifica salida del proceso por PID -> ServiceOperationResult
    public static async Task<ServiceOperationResult> StopServiceAsync(
        string pipeName,
        CancellationToken cancellationToken = default)
    {
        var before = await GetHealthAsync(pipeName, cancellationToken).ConfigureAwait(false);
        if (!before.IsRunning)
        {
            return new ServiceOperationResult(true, "El servicio QuotaPulse ya estaba detenido.", before);
        }

        _ = await ResidentIpcClient.SendAsync(
            pipeName,
            new IpcRequest("shutdown"),
            connectTimeoutMs: 1200,
            readTimeoutSeconds: 8,
            cancellationToken: cancellationToken).ConfigureAwait(false);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(4);
        while (DateTimeOffset.UtcNow < deadline && !cancellationToken.IsCancellationRequested)
        {
            await Task.Delay(200, cancellationToken).ConfigureAwait(false);
            var check = await GetHealthAsync(pipeName, cancellationToken).ConfigureAwait(false);
            if (!check.IsRunning)
            {
                return new ServiceOperationResult(true, "Servicio QuotaPulse detenido limpiamente.", check);
            }
        }

        // Fallback seguro validando PID + ProcessName + StartTime (Constitución §IV) antes de terminar
        if (before.Pid is > 0 && before.StartedAtUtc.HasValue)
        {
            try
            {
                using var proc = Process.GetProcessById(before.Pid.Value);
                var procStartUtc = proc.StartTime.ToUniversalTime();
                var startDrift = Math.Abs((procStartUtc - before.StartedAtUtc.Value).TotalSeconds);
                if (!proc.HasExited &&
                    string.Equals(proc.ProcessName, ServiceProcessName, StringComparison.OrdinalIgnoreCase) &&
                    startDrift <= 30.0)
                {
                    proc.Kill(entireProcessTree: true);
                    proc.WaitForExit(2000);
                }
            }
            catch
            {
                // El proceso ya finalizó o no coincide con la identidad verificada.
            }
        }

        var finalHealth = await GetHealthAsync(pipeName, cancellationToken).ConfigureAwait(false);
        return !finalHealth.IsRunning
            ? new ServiceOperationResult(true, "Servicio QuotaPulse detenido.", finalHealth)
            : new ServiceOperationResult(false, $"El servicio (PID {finalHealth.Pid}) no se detuvo.", finalHealth);
    }

    // Solicitud de reinicio -> detiene limpiamente y vuelve a iniciar el servicio headless -> ServiceOperationResult
    public static async Task<ServiceOperationResult> RestartServiceAsync(
        string pipeName,
        string? explicitServiceExePath = null,
        CancellationToken cancellationToken = default)
    {
        var stop = await StopServiceAsync(pipeName, cancellationToken).ConfigureAwait(false);
        if (!stop.Success)
        {
            return stop;
        }

        await Task.Delay(300, cancellationToken).ConfigureAwait(false);
        return await StartServiceAsync(pipeName, explicitServiceExePath, cancellationToken).ConfigureAwait(false);
    }

    // Desactivación de autostart -> elimina la tarea programada QuotaPulseService si existe -> booleano
    public static bool TryDeleteScheduledTask(string taskName = "QuotaPulseService")
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            psi.ArgumentList.Add("/Delete");
            psi.ArgumentList.Add("/TN");
            psi.ArgumentList.Add(taskName);
            psi.ArgumentList.Add("/F");

            using var proc = Process.Start(psi);
            if (proc is null)
            {
                return false;
            }

            proc.WaitForExit(4000);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    // Segundos de uptime -> formatea duración legible para banner de UI -> texto compacto
    public static string FormatUptime(long uptimeSeconds)
    {
        if (uptimeSeconds <= 0)
        {
            return "0m";
        }

        var ts = TimeSpan.FromSeconds(uptimeSeconds);
        if (ts.TotalDays >= 1)
        {
            return $"{(int)ts.TotalDays}d {ts.Hours:D2}h {ts.Minutes:D2}m";
        }

        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}h {ts.Minutes:D2}m"
            : $"{ts.Minutes}m {ts.Seconds:D2}s";
    }
}
