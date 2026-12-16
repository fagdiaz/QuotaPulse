using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using QuotaPulse.Core.Billing;

namespace QuotaPulse.Core.Cli;

public interface ICodexCliRunner
{
    Task<CodexTelemetrySnapshot> ReadTelemetryAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken = default);

    Task<AgyCliResult> RunMinimalPulseAsync(
        string modelId,
        int timeoutSeconds,
        CancellationToken cancellationToken = default);

    Task<AgyCliResult> RunCalibratedPulseAsync(
        string modelId,
        int timeoutSeconds,
        int targetPercent,
        int stepIndex,
        CancellationToken cancellationToken = default) =>
        RunMinimalPulseAsync(modelId, timeoutSeconds, cancellationToken);
}

public static class CodexCommandBuilder
{
    public const string DefaultCodexPulseModel = "gpt-6.2-sol";
    public const string MinimalPulsePrompt = "Reply only: OK";
    public const string CalibratedPulsePrompt =
        "QuotaPulse 5h window heartbeat (do not run shell commands or read files). Reply in plain text with 24 concise numbered one-line software reliability best practices, then end with PULSE_OK.";
    public const string CalibratedFollowUpPrompt =
        "QuotaPulse 5h calibration follow-up (do not run shell commands or read files). Reply in plain text with 36 concise numbered one-line distributed systems reliability checks, then end with PULSE_OK.";

    // Modelo -> construye pulso efímero read-only validando allowlist de modelo -> ArgumentList segura
    public static IReadOnlyList<string> BuildMinimalPulseArgs(string? modelId = null) =>
        BuildPulseArgsWithPrompt(modelId, MinimalPulsePrompt);

    // Modelo, objetivo y paso -> construye pulso efímero calibrado ~1% -> ArgumentList segura
    public static IReadOnlyList<string> BuildCalibratedPulseArgs(
        string? modelId = null,
        int targetPercent = 1,
        int stepIndex = 1)
    {
        var prompt = targetPercent <= 0
            ? MinimalPulsePrompt
            : (stepIndex <= 1 ? CalibratedPulsePrompt : CalibratedFollowUpPrompt);
        return BuildPulseArgsWithPrompt(modelId, prompt);
    }

    private static IReadOnlyList<string> BuildPulseArgsWithPrompt(string? modelId, string prompt)
    {
        var candidate = string.IsNullOrWhiteSpace(modelId) ? DefaultCodexPulseModel : modelId.Trim();
        var resolvedModel = QuotaPulse.Core.Storage.QuotaPulseConfig.IsSafeModelIdentifier(candidate)
            ? candidate
            : DefaultCodexPulseModel;
        return
        [
            "exec",
            "--ephemeral",
            "--sandbox", "read-only",
            "--skip-git-repo-check",
            "--ignore-user-config",
            "--ignore-rules",
            "-m", resolvedModel,
            "-c", "model_reasoning_effort=\"low\"",
            "--json",
            prompt
        ];
    }
}

public static class CodexJsonRpcParser
{
    // Líneas JSON-RPC de codex app-server (id 2 account/read + id 3 account/rateLimits/read) -> CodexTelemetrySnapshot
    public static CodexTelemetrySnapshot ParseAppServerResponses(
        string? accountReadLine,
        string? rateLimitsReadLine,
        DateTimeOffset capturedAtUtc)
    {
        var accountOk = false;
        var accountType = string.Empty;
        var planType = string.Empty;

        if (!string.IsNullOrWhiteSpace(accountReadLine))
        {
            try
            {
                using var doc = JsonDocument.Parse(accountReadLine);
                if (doc.RootElement.TryGetProperty("result", out var res) &&
                    res.TryGetProperty("account", out var acc) &&
                    acc.ValueKind == JsonValueKind.Object)
                {
                    accountOk = true;
                    accountType = GetString(acc, "type");
                    planType = GetString(acc, "planType");
                }
            }
            catch (JsonException)
            {
                // Se reporta accountOk = false más abajo (fail-closed).
            }
        }

        var rateOk = false;
        var ordinaryUsageAllowed = false;
        var spendControlReached = false;
        var hasCredits = false;
        var creditsUnlimited = false;
        var creditsBalance = "0";
        int? primaryUsed = null;
        int? primaryMins = null;
        DateTimeOffset? primaryReset = null;
        int? secondaryUsed = null;
        int? secondaryMins = null;
        DateTimeOffset? secondaryReset = null;

        if (!string.IsNullOrWhiteSpace(rateLimitsReadLine))
        {
            try
            {
                using var doc = JsonDocument.Parse(rateLimitsReadLine);
                if (doc.RootElement.TryGetProperty("result", out var res) &&
                    res.ValueKind == JsonValueKind.Object)
                {
                    if (res.TryGetProperty("ordinaryUsageAllowed", out var ordEl) && ordEl.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    {
                        ordinaryUsageAllowed = ordEl.GetBoolean();
                    }

                    if (res.TryGetProperty("rateLimits", out var rl) && rl.ValueKind == JsonValueKind.Object)
                    {
                        rateOk = true;
                        var rlPlan = GetString(rl, "planType");
                        if (string.IsNullOrWhiteSpace(planType) && !string.IsNullOrWhiteSpace(rlPlan))
                        {
                            planType = rlPlan;
                        }

                        if (rl.TryGetProperty("spendControlReached", out var scEl) && scEl.ValueKind == JsonValueKind.True)
                        {
                            spendControlReached = true;
                        }

                        if (rl.TryGetProperty("credits", out var cr) && cr.ValueKind == JsonValueKind.Object)
                        {
                            hasCredits = cr.TryGetProperty("hasCredits", out var hcEl) && hcEl.ValueKind == JsonValueKind.True;
                            creditsUnlimited = cr.TryGetProperty("unlimited", out var ulEl) && ulEl.ValueKind == JsonValueKind.True;
                            creditsBalance = GetString(cr, "balance");
                            if (string.IsNullOrWhiteSpace(creditsBalance))
                            {
                                creditsBalance = "0";
                            }
                        }

                        if (rl.TryGetProperty("primary", out var pEl) && pEl.ValueKind == JsonValueKind.Object)
                        {
                            primaryUsed = GetInt(pEl, "usedPercent");
                            primaryMins = GetInt(pEl, "windowDurationMins");
                            primaryReset = GetUnixSeconds(pEl, "resetsAt");
                        }

                        if (rl.TryGetProperty("secondary", out var sEl) && sEl.ValueKind == JsonValueKind.Object)
                        {
                            secondaryUsed = GetInt(sEl, "usedPercent");
                            secondaryMins = GetInt(sEl, "windowDurationMins");
                            secondaryReset = GetUnixSeconds(sEl, "resetsAt");
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // Se reporta rateOk = false (fail-closed).
            }
        }

        string? error = null;
        if (!accountOk && !rateOk)
        {
            error = "codex app-server no devolvió respuestas válidas de cuenta ni límites.";
        }
        else if (!accountOk)
        {
            error = "codex app-server no devolvió respuesta válida para account/read.";
        }
        else if (!rateOk)
        {
            error = "codex app-server no devolvió respuesta válida para account/rateLimits/read.";
        }

        return new CodexTelemetrySnapshot(
            capturedAtUtc,
            accountOk,
            rateOk,
            accountType,
            planType,
            ordinaryUsageAllowed,
            spendControlReached,
            hasCredits,
            creditsUnlimited,
            creditsBalance,
            primaryUsed,
            primaryMins,
            primaryReset,
            secondaryUsed,
            secondaryMins,
            secondaryReset,
            error);
    }

    private static string GetString(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? string.Empty : string.Empty;

    private static int? GetInt(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.TryGetInt32(out var val) ? val : null;

    private static DateTimeOffset? GetUnixSeconds(JsonElement el, string prop) =>
        el.TryGetProperty(prop, out var v) && v.TryGetInt64(out var secs) && secs > 0
            ? DateTimeOffset.FromUnixTimeSeconds(secs)
            : null;
}

public sealed class ProcessCodexCliRunner : ICodexCliRunner
{
    private readonly string? _explicitExecutablePath;

    public ProcessCodexCliRunner(string? executablePath = null)
    {
        _explicitExecutablePath = string.IsNullOrWhiteSpace(executablePath) ? null : executablePath.Trim();
    }

    // Consulta JSON-RPC de 0 tokens -> lanza codex app-server --stdio, lee plan y límites y cierra árbol -> snapshot
    public async Task<CodexTelemetrySnapshot> ReadTelemetryAsync(
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var launch = ResolveLaunchSpec(["app-server", "--stdio"]);
        if (launch is null)
        {
            return new CodexTelemetrySnapshot(
                nowUtc, false, false, string.Empty, string.Empty, false, false, false, false, "0",
                null, null, null, null, null, null,
                "CLI 'codex' no encontrado en PATH.");
        }

        using var process = CreateSafeProcess(launch.Value.FileName, launch.Value.Arguments, redirectStdin: true);
        try
        {
            if (!process.Start())
            {
                return CreateErrorSnapshot(nowUtc, "No se pudo iniciar 'codex app-server --stdio'.");
            }
        }
        catch (Exception ex)
        {
            return CreateErrorSnapshot(nowUtc, $"Error al iniciar codex app-server: {ex.Message}");
        }

        string? accountLine = null;
        string? rateLimitsLine = null;
        Task<string>? stderrTask = null;

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout);

            stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

            await process.StandardInput.WriteLineAsync(
                "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"clientInfo\":{\"name\":\"QuotaPulse\",\"version\":\"2.0.0\"},\"capabilities\":{}}}")
                .WaitAsync(timeoutCts.Token)
                .ConfigureAwait(false);
            await process.StandardInput.FlushAsync(timeoutCts.Token).ConfigureAwait(false);

            var initializedSent = false;
            while (!timeoutCts.IsCancellationRequested && (accountLine is null || rateLimitsLine is null))
            {
                var line = await process.StandardOutput.ReadLineAsync(timeoutCts.Token).ConfigureAwait(false);
                if (line is null)
                {
                    break;
                }

                var rpcId = TryExtractRpcId(line);
                if (rpcId == 1 && !initializedSent)
                {
                    initializedSent = true;
                    await process.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"method\":\"initialized\",\"params\":{}}").WaitAsync(timeoutCts.Token).ConfigureAwait(false);
                    await process.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"account/read\",\"params\":{\"refreshToken\":false}}").WaitAsync(timeoutCts.Token).ConfigureAwait(false);
                    await process.StandardInput.WriteLineAsync("{\"jsonrpc\":\"2.0\",\"id\":3,\"method\":\"account/rateLimits/read\",\"params\":{}}").WaitAsync(timeoutCts.Token).ConfigureAwait(false);
                    await process.StandardInput.FlushAsync(timeoutCts.Token).ConfigureAwait(false);
                }
                else if (rpcId == 2)
                {
                    accountLine = line;
                }
                else if (rpcId == 3)
                {
                    rateLimitsLine = line;
                }
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return CreateErrorSnapshot(nowUtc, "Timeout consultando 'codex app-server --stdio'.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return CreateErrorSnapshot(nowUtc, $"Fallo leyendo telemetría de Codex: {ex.Message}");
        }
        finally
        {
            try { process.StandardInput.Close(); } catch { }
            TryKillProcessTree(process);
            if (stderrTask is not null)
            {
                _ = await SafeAwaitStreamAsync(stderrTask).ConfigureAwait(false);
            }
        }

        return CodexJsonRpcParser.ParseAppServerResponses(accountLine, rateLimitsLine, DateTimeOffset.UtcNow);
    }

    // Pulso mínimo --ephemeral -> ejecuta codex exec read-only sin OPENAI_API_KEY y con timeout -> AgyCliResult
    public Task<AgyCliResult> RunMinimalPulseAsync(
        string modelId,
        int timeoutSeconds,
        CancellationToken cancellationToken = default) =>
        RunPulseArgsAsync(CodexCommandBuilder.BuildMinimalPulseArgs(modelId), timeoutSeconds, cancellationToken);

    // Pulso calibrado ~1% --ephemeral -> ejecuta codex exec read-only sin guardar sesión -> AgyCliResult
    public Task<AgyCliResult> RunCalibratedPulseAsync(
        string modelId,
        int timeoutSeconds,
        int targetPercent,
        int stepIndex,
        CancellationToken cancellationToken = default) =>
        RunPulseArgsAsync(
            CodexCommandBuilder.BuildCalibratedPulseArgs(modelId, targetPercent, stepIndex),
            timeoutSeconds,
            cancellationToken);

    private async Task<AgyCliResult> RunPulseArgsAsync(
        IReadOnlyList<string> args,
        int timeoutSeconds,
        CancellationToken cancellationToken)
    {
        var sw = Stopwatch.StartNew();
        var launch = ResolveLaunchSpec(args);
        if (launch is null)
        {
            return new AgyCliResult(-1, string.Empty, "CLI 'codex' no encontrado en PATH.", false, sw.Elapsed);
        }

        using var process = CreateSafeProcess(launch.Value.FileName, launch.Value.Arguments, redirectStdin: false);
        try
        {
            if (!process.Start())
            {
                return new AgyCliResult(-1, string.Empty, "No se pudo iniciar proceso codex.", false, sw.Elapsed);
            }
        }
        catch (Exception ex)
        {
            return new AgyCliResult(-1, string.Empty, ex.Message, false, sw.Elapsed);
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var stderrTask = process.StandardError.ReadToEndAsync(CancellationToken.None);

        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(timeoutSeconds, 15, 180)));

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
                _ = await SafeAwaitStreamAsync(stdoutTask).ConfigureAwait(false);
                _ = await SafeAwaitStreamAsync(stderrTask).ConfigureAwait(false);
                throw;
            }
        }

        var stdout = await SafeAwaitStreamAsync(stdoutTask).ConfigureAwait(false);
        var stderr = await SafeAwaitStreamAsync(stderrTask).ConfigureAwait(false);
        sw.Stop();

        var exitCode = timedOut ? -1 : process.ExitCode;
        return new AgyCliResult(exitCode, stdout, stderr, timedOut, sw.Elapsed);
    }

    // PATH de Windows -> resuelve codex.exe nativo (evitando flash de consola de codex.js) -> (FileName, Args)
    private (string FileName, IReadOnlyList<string> Arguments)? ResolveLaunchSpec(IReadOnlyList<string> codexArgs) =>
        ResolveLaunchSpec(
            codexArgs,
            _explicitExecutablePath,
            Environment.GetEnvironmentVariable("PATH"),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            RuntimeInformation.ProcessArchitecture);

    public static (string FileName, IReadOnlyList<string> Arguments)? ResolveLaunchSpec(
        IReadOnlyList<string> codexArgs,
        string? explicitExecutablePath,
        string? pathEnv,
        string? appDataDir,
        Architecture architecture)
    {
        if (!string.IsNullOrWhiteSpace(explicitExecutablePath))
        {
            return (explicitExecutablePath.Trim(), codexArgs);
        }

        var dirs = (pathEnv ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(d => d.Trim('"'))
            .Where(d => !string.IsNullOrWhiteSpace(d));

        foreach (var dir in dirs)
        {
            var exeCandidate = Path.Combine(dir, "codex.exe");
            if (File.Exists(exeCandidate))
            {
                return (exeCandidate, codexArgs);
            }

            var cmdCandidate = Path.Combine(dir, "codex.cmd");
            if (File.Exists(cmdCandidate))
            {
                // Priorizar el binario nativo codex.exe dentro del paquete npm de plataforma:
                // codex.js invoca spawn(codex.exe) sin windowsHide:true, lo que provoca un destello
                // de consola visible en Windows cuando node.exe corre bajo CreateNoWindow=true.
                var nativeExe = TryResolveNpmNativeCodexExe(dir, appDataDir, architecture);
                if (nativeExe is not null)
                {
                    return (nativeExe, codexArgs);
                }

                var jsEntry = Path.Combine(dir, "node_modules", "@openai", "codex", "bin", "codex.js");
                if (!File.Exists(jsEntry) && !string.IsNullOrWhiteSpace(appDataDir))
                {
                    var appDataNpm = Path.Combine(
                        appDataDir,
                        "npm", "node_modules", "@openai", "codex", "bin", "codex.js");
                    if (File.Exists(appDataNpm))
                    {
                        jsEntry = appDataNpm;
                    }
                }

                if (File.Exists(jsEntry))
                {
                    var localNode = Path.Combine(dir, "node.exe");
                    var nodeBin = File.Exists(localNode) ? localNode : "node.exe";
                    var nodeArgs = new List<string>(codexArgs.Count + 1) { jsEntry };
                    nodeArgs.AddRange(codexArgs);
                    return (nodeBin, nodeArgs);
                }
            }
        }

        return null;
    }

    private static string? TryResolveNpmNativeCodexExe(string shimDir, string? appDataDir, Architecture architecture)
    {
        var (platformPkg, targetTriple) = architecture == Architecture.Arm64
            ? ("codex-win32-arm64", "aarch64-pc-windows-msvc")
            : ("codex-win32-x64", "x86_64-pc-windows-msvc");

        var nodeModulesRoots = new List<string>(2)
        {
            Path.Combine(shimDir, "node_modules")
        };

        if (!string.IsNullOrWhiteSpace(appDataDir))
        {
            var appDataModules = Path.Combine(appDataDir, "npm", "node_modules");
            if (!string.Equals(appDataModules, nodeModulesRoots[0], StringComparison.OrdinalIgnoreCase))
            {
                nodeModulesRoots.Add(appDataModules);
            }
        }

        foreach (var root in nodeModulesRoots)
        {
            // 1. Layout hoisted de npm (@openai/codex-win32-x64 junto a @openai/codex)
            var hoisted = Path.Combine(root, "@openai", platformPkg, "vendor", targetTriple, "bin", "codex.exe");
            if (File.Exists(hoisted))
            {
                return hoisted;
            }

            // 2. Layout anidado de npm/nvm (@openai/codex/node_modules/@openai/codex-win32-x64)
            var nested = Path.Combine(root, "@openai", "codex", "node_modules", "@openai", platformPkg, "vendor", targetTriple, "bin", "codex.exe");
            if (File.Exists(nested))
            {
                return nested;
            }

            // 3. Layout vendor heredado (@openai/codex/vendor/<triple>/bin/codex.exe)
            var vendored = Path.Combine(root, "@openai", "codex", "vendor", targetTriple, "bin", "codex.exe");
            if (File.Exists(vendored))
            {
                return vendored;
            }
        }

        return null;
    }

    // Proceso hijo -> construye StartInfo removiendo OPENAI_API_KEY y CODEX_API_KEY -> Process seguro
    private static Process CreateSafeProcess(string fileName, IReadOnlyList<string> arguments, bool redirectStdin)
    {
        var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardInput = redirectStdin,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            }
        };

        // Defensa en profundidad: nunca propagar claves API de OpenAI/Codex al subproceso
        process.StartInfo.Environment.Remove("OPENAI_API_KEY");
        process.StartInfo.Environment.Remove("CODEX_API_KEY");

        foreach (var arg in arguments)
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        return process;
    }

    private static int? TryExtractRpcId(string line)
    {
        try
        {
            using var doc = JsonDocument.Parse(line);
            if (doc.RootElement.TryGetProperty("id", out var idEl) && idEl.TryGetInt32(out var idVal))
            {
                return idVal;
            }
        }
        catch
        {
            // Ignora líneas que no sean JSON-RPC válido.
        }

        return null;
    }

    private static CodexTelemetrySnapshot CreateErrorSnapshot(DateTimeOffset nowUtc, string error) =>
        new(nowUtc, false, false, string.Empty, string.Empty, false, false, false, false, "0",
            null, null, null, null, null, null, error);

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
            // Proceso ya finalizado.
        }
    }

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
