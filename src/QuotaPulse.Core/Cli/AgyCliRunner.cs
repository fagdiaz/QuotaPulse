using System.Diagnostics;
using System.Text;

namespace QuotaPulse.Core.Cli;

public sealed record AgyCliResult(
    int ExitCode,
    string StandardOutput,
    string StandardError,
    bool TimedOut,
    TimeSpan Duration)
{
    public bool Succeeded => !TimedOut && ExitCode == 0;
}

public interface IAgyCliRunner
{
    Task<AgyCliResult> RunAsync(
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default);
}

public static class AgyCommandBuilder
{
    public const string DefaultPulseModel = "gemini-4-neon-low";
    public const string DefaultClaudePulseModel = "claude-sonnet-5-5-low";
    public const string HardLockedNoCreditsSettingsJson = "{\"useG1Credits\":false}";
    public const string MinimalPulsePrompt = "Reply only: OK";
    public const string CalibratedPulsePrompt =
        "QuotaPulse 5h window heartbeat (no tools, no file access). Reply with a numbered checklist of 18 concise one-line software reliability tips in plain text, then end with PULSE_OK.";
    public const string CalibratedFollowUpPrompt =
        "QuotaPulse 5h calibration follow-up (no tools, no file access). Write 28 concise numbered one-line engineering diagnostics items in plain text, then end with PULSE_OK.";

    // Solicitud de lectura -> construye argumentos de agy usage --json -> consulta de 0 tokens
    public static IReadOnlyList<string> BuildUsageJsonArgs() =>
        ["usage", "--json"];

    // Modelo y timeout -> construye pulso mínimo con candado useG1Credits=false -> lista segura para ArgumentList
    public static IReadOnlyList<string> BuildMinimalPulseArgs(
        string? modelId = null,
        int printTimeoutSeconds = 45) =>
        BuildPulseArgsWithPrompt(modelId, printTimeoutSeconds, MinimalPulsePrompt);

    // Modelo, objetivo y paso -> construye pulso calibrado ~1% con candado useG1Credits=false -> ArgumentList segura
    public static IReadOnlyList<string> BuildCalibratedPulseArgs(
        string? modelId = null,
        int printTimeoutSeconds = 45,
        double targetFraction = 0.01,
        int stepIndex = 1)
    {
        var resolvedModel = string.IsNullOrWhiteSpace(modelId) ? DefaultPulseModel : modelId.Trim();
        var isNeonTier = resolvedModel.Contains("neon", StringComparison.OrdinalIgnoreCase);

        string prompt;
        if (targetFraction < 0.005)
        {
            prompt = MinimalPulsePrompt;
        }
        else if (isNeonTier)
        {
            // gemini-4-neon-low consume ~1.25% permanente con MinimalPulsePrompt; escalar solo en paso > 1
            prompt = stepIndex <= 1 ? MinimalPulsePrompt : CalibratedPulsePrompt;
        }
        else
        {
            prompt = stepIndex <= 1 ? CalibratedPulsePrompt : CalibratedFollowUpPrompt;
        }

        return BuildPulseArgsWithPrompt(resolvedModel, printTimeoutSeconds, prompt);
    }

    private static IReadOnlyList<string> BuildPulseArgsWithPrompt(
        string? modelId,
        int printTimeoutSeconds,
        string prompt)
    {
        var resolvedModel = string.IsNullOrWhiteSpace(modelId) ? DefaultPulseModel : modelId.Trim();
        var clampedTimeout = Math.Clamp(printTimeoutSeconds, 10, 120);

        return
        [
            "--model", resolvedModel,
            "--effort", "low",
            "--mode", "plan",
            "--sandbox",
            "--disable-slash-commands",
            "--settings", HardLockedNoCreditsSettingsJson,
            "--output-format", "json",
            "--print-timeout", $"{clampedTimeout}s",
            "--print", prompt
        ];
    }

    // Identificador de conversación -> arma limpieza directa sin confirmación -> elimina chat sintético
    public static IReadOnlyList<string> BuildConversationCleanArgs(string conversationId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(conversationId);
        return ["conversations", "clean", "-y", conversationId.Trim()];
    }

    // Límite y orden -> arma listado de conversaciones CLI -> vista de uso en disco
    public static IReadOnlyList<string> BuildConversationListArgs(int limit = 20, string sort = "size")
    {
        var safeLimit = Math.Clamp(limit, 0, 200);
        var safeSort = string.Equals(sort, "age", StringComparison.OrdinalIgnoreCase) ? "age" : "size";
        return ["conversations", "list", "--limit", safeLimit.ToString(), "--sort", safeSort];
    }

    // Solicitud de compactación -> arma comando conversations compact -> reduce espacio sin borrar historial
    public static IReadOnlyList<string> BuildConversationCompactArgs() =>
        ["conversations", "compact"];

    // Política de retención -> arma limpieza acotada con vista previa o confirmación -> preserva recientes
    public static IReadOnlyList<string> BuildConversationCleanKeepRecentArgs(int keepRecent, bool dryRun)
    {
        var safeKeep = Math.Clamp(keepRecent, 1, 500);
        return dryRun
            ? ["conversations", "clean", "--keep-recent", safeKeep.ToString(), "--dry-run"]
            : ["conversations", "clean", "--keep-recent", safeKeep.ToString(), "-y"];
    }
}

public sealed class ProcessAgyCliRunner : IAgyCliRunner
{
    public const string DisableAutoUpdateEnvVar = "AGY_CLI_DISABLE_AUTO_UPDATE";

    private readonly string _executablePath;

    public ProcessAgyCliRunner(string executablePath = "agy")
    {
        _executablePath = string.IsNullOrWhiteSpace(executablePath) ? "agy" : executablePath;
    }

    // Ejecutable y args -> configura ProcessStartInfo oculto y desactiva auto-updater de agy -> evita destello de consola
    public static ProcessStartInfo CreateStartInfo(string executablePath, IReadOnlyList<string> arguments)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = string.IsNullOrWhiteSpace(executablePath) ? "agy" : executablePath,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };

        // Invariante cero destellos: agy.exe (auto_updater.go) verifica actualizaciones cada 15 min y lanza
        // un hijo desacoplado `agy.exe --bg-updater` sin CREATE_NO_WINDOW; cuando el padre corre oculto,
        // Windows abre una consola/Terminal visible ~1s. Desactivarlo en subprocesos del servicio evita el flash
        // sin afectar las sesiones interactivas del usuario.
        startInfo.Environment[DisableAutoUpdateEnvVar] = "true";

        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        return startInfo;
    }

    // Argumentos CLI y timeout -> ejecuta subproceso sin shell leyendo pipes en paralelo -> AgyCliResult finito
    public async Task<AgyCliResult> RunAsync(
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var sw = Stopwatch.StartNew();
        using var process = new Process();
        process.StartInfo = CreateStartInfo(_executablePath, arguments);

        try
        {
            if (!process.Start())
            {
                return new AgyCliResult(-1, string.Empty, "No se pudo iniciar el proceso agy.", false, sw.Elapsed);
            }
        }
        catch (Exception ex)
        {
            return new AgyCliResult(-1, string.Empty, ex.Message, false, sw.Elapsed);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(timeout);

        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = !cancellationToken.IsCancellationRequested;
            TryKillProcessTree(process);

            if (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
        }

        var stdout = await SafeAwaitStreamAsync(stdoutTask).ConfigureAwait(false);
        var stderr = await SafeAwaitStreamAsync(stderrTask).ConfigureAwait(false);
        sw.Stop();

        var exitCode = timedOut ? -1 : process.ExitCode;
        return new AgyCliResult(exitCode, stdout, stderr, timedOut, sw.Elapsed);
    }

    // Subproceso colgado -> termina árbol completo ignorando carreras de cierre -> evita huérfanos en OS
    private static void TryKillProcessTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch
        {
            // Proceso ya finalizado o inaccesible al cancelar.
        }
    }

    // Lectura pendiente de pipe -> espera brevemente el volcado final -> evita bloquear tras Kill
    private static async Task<string> SafeAwaitStreamAsync(Task<string> streamTask)
    {
        try
        {
            var completed = await Task.WhenAny(streamTask, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
            return completed == streamTask ? await streamTask.ConfigureAwait(false) : string.Empty;
        }
        catch
        {
            return string.Empty;
        }
    }
}
