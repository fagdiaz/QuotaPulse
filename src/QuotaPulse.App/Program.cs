using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using QuotaPulse.Core.Autostart;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Ipc;
using QuotaPulse.Core.Pulse;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;

namespace QuotaPulse.App;

internal static class Program
{
    private static readonly JsonSerializerOptions CliJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    [DllImport("kernel32.dll")]
    private static extern bool AttachConsole(int dwProcessId);

    [DllImport("kernel32.dll")]
    private static extern bool FreeConsole();

    [STAThread]
    private static int Main(string[] args)
    {
        var command = args.Length > 0 ? args[0].Trim().ToLowerInvariant() : string.Empty;
        var isCliVerb = command is "status" or "pulse-now" or "pause" or "resume" or "autostart" or "shutdown" or "service" or "--help" or "-h";

        if (isCliVerb)
        {
            var attached = !Console.IsOutputRedirected && AttachConsole(-1);
            try
            {
                try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
                return RunCliCommandAsync(args).GetAwaiter().GetResult();
            }
            finally
            {
                if (attached)
                {
                    FreeConsole();
                }
            }
        }

        var pipeName = IpcPipeName.ForCurrentUser();
        if (command is "--resident" or "resident")
        {
            // Compatibilidad heredada: delega al servicio headless independiente sin abrir ventana
            var startOp = ServiceLifecycleManager.StartServiceAsync(pipeName).GetAwaiter().GetResult();
            return startOp.Success ? 0 : 1;
        }

        var uiMutexName = IpcPipeName.UiMutexForCurrentUser();
        using var uiMutex = new Mutex(initiallyOwned: true, uiMutexName, out var createdUi);
        if (!createdUi)
        {
            return 0;
        }

        ApplicationConfiguration.Initialize();
        using var visualContext = new VisualClientApplicationContext(pipeName);
        Application.Run(visualContext);
        return 0;
    }

    // Argumentos CLI -> despacha contra residente por IPC o ejecuta consulta directa de 0 tokens -> código salida
    private static async Task<int> RunCliCommandAsync(string[] args)
    {
        var verb = args[0].Trim().ToLowerInvariant();
        var asJson = args.Any(a => string.Equals(a, "--json", StringComparison.OrdinalIgnoreCase));
        var pipeName = IpcPipeName.ForCurrentUser();

        if (verb is "--help" or "-h")
        {
            Console.WriteLine("QuotaPulse.exe — Cliente Visual y CLI del Servicio Multi-Proveedor (Antigravity + Codex)");
            Console.WriteLine("Uso:");
            Console.WriteLine("  QuotaPulse.exe                              Abre el Centro de Control Visual (no detiene el servicio al cerrar)");
            Console.WriteLine("  QuotaPulse.exe service <status|start|stop|restart> [--json]  Controla QuotaPulse.Service.exe");
            Console.WriteLine("  QuotaPulse.exe status [--json]              Muestra estado del servicio, planes activos, cuotas y escudos");
            Console.WriteLine("  QuotaPulse.exe pulse-now [--pool gemini|claude|codex|all]  Pulso manual calibrado ~1%");
            Console.WriteLine("  QuotaPulse.exe pause [--minutes N] [--pool ...]            Pausa pulsos automáticos");
            Console.WriteLine("  QuotaPulse.exe resume [--pool gemini|claude|codex|all]     Reanuda y reinicia disyuntores");
            Console.WriteLine("  QuotaPulse.exe autostart <enable|disable|status>");
            Console.WriteLine("  QuotaPulse.exe shutdown                     Detiene limpiamente QuotaPulse.Service.exe");
            return 0;
        }

        if (verb == "service")
        {
            return await HandleServiceCliAsync(args, pipeName, asJson).ConfigureAwait(false);
        }

        if (verb == "autostart")
        {
            return HandleAutostartCli(args, asJson);
        }

        if (verb == "shutdown")
        {
            var res = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("shutdown")).ConfigureAwait(false);
            Console.WriteLine(res is null ? "No hay residente QuotaPulse en ejecución." : res.Message);
            return 0;
        }

        var targetPool = ParsePoolFlag(args);

        if (verb == "pause")
        {
            var minutes = ParseMinutesFlag(args, defaultMinutes: 60);
            var ipcRes = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("pause", PauseMinutes: minutes, Target: targetPool)).ConfigureAwait(false);
            if (ipcRes is not null)
            {
                PrintResponse(ipcRes, asJson);
                return ipcRes.Success ? 0 : 1;
            }

            var engine = BuildStandaloneEngine();
            var st = await engine.PauseAsync(TimeSpan.FromMinutes(minutes), target: targetPool).ConfigureAwait(false);
            PrintResponse(new IpcResponse(true, st.LastStatusMessage, st), asJson);
            return 0;
        }

        if (verb == "resume")
        {
            var ipcRes = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("resume", ResetCircuitBreaker: true, Target: targetPool)).ConfigureAwait(false);
            if (ipcRes is not null)
            {
                PrintResponse(ipcRes, asJson);
                return ipcRes.Success ? 0 : 1;
            }

            var engine = BuildStandaloneEngine();
            var st = await engine.ResumeAsync(resetCircuitBreaker: true, target: targetPool).ConfigureAwait(false);
            PrintResponse(new IpcResponse(true, st.LastStatusMessage, st), asJson);
            return 0;
        }

        if (verb == "pulse-now")
        {
            var ipcRes = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("pulse-now", Target: targetPool), connectTimeoutMs: 1500, readTimeoutSeconds: 160).ConfigureAwait(false);
            if (ipcRes is not null)
            {
                PrintResponse(ipcRes, asJson);
                return ipcRes.Success ? 0 : 1;
            }

            // Evita duplicar pulsos si el residente está vivo pero ocupado/inaccesible momentáneamente
            if (IsResidentRunning())
            {
                PrintResponse(new IpcResponse(false, "Residente QuotaPulse en ejecución pero no respondió por IPC; pulso duplicado cancelado."), asJson);
                return 1;
            }

            var engine = BuildStandaloneEngine();
            var eval = await engine.EvaluateAsync(forceManualPulse: true, queryOnly: false, target: targetPool).ConfigureAwait(false);
            var state = new PulseStateStore().Load();
            PrintResponse(new IpcResponse(eval.BillingResult.IsAllowed, eval.Message, state), asJson);
            return eval.BillingResult.IsAllowed ? 0 : 2;
        }

        // status [--json]
        var liveStatus = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("status"), connectTimeoutMs: 1200).ConfigureAwait(false);
        if (liveStatus is not null)
        {
            PrintResponse(liveStatus, asJson);
            return 0;
        }

        // Fallback en solo lectura si el residente aún no está ejecutándose (0 tokens)
        var standalone = BuildStandaloneEngine();
        var evalStatus = await standalone.EvaluateAsync(forceManualPulse: false, queryOnly: true).ConfigureAwait(false);
        var currentState = new PulseStateStore().Load();
        var currentConfig = new AppConfigStore().Load();
        PrintResponse(new IpcResponse(true, $"[Offline] {evalStatus.Message}", currentState, currentConfig, null), asJson);
        return 0;
    }

    // Subcomando service -> consulta, inicia, detiene o reinicia QuotaPulse.Service.exe -> código salida
    private static async Task<int> HandleServiceCliAsync(string[] args, string pipeName, bool asJson)
    {
        var action = args.Length > 1 ? args[1].Trim().ToLowerInvariant() : "status";
        ServiceOperationResult op = action switch
        {
            "start" => await ServiceLifecycleManager.StartServiceAsync(pipeName).ConfigureAwait(false),
            "stop" => await ServiceLifecycleManager.StopServiceAsync(pipeName).ConfigureAwait(false),
            "restart" => await ServiceLifecycleManager.RestartServiceAsync(pipeName).ConfigureAwait(false),
            _ => await BuildServiceStatusOpAsync(pipeName).ConfigureAwait(false)
        };

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(op, CliJsonOptions));
        }
        else
        {
            Console.WriteLine(op.Message);
        }

        return op.Success ? 0 : 1;
    }

    private static async Task<ServiceOperationResult> BuildServiceStatusOpAsync(string pipeName)
    {
        var health = await ServiceLifecycleManager.GetHealthAsync(pipeName).ConfigureAwait(false);
        var msg = health.IsRunning
            ? $"Servicio QuotaPulse: ACTIVO · Corriendo (PID {health.Pid} · Uptime {ServiceLifecycleManager.FormatUptime(health.UptimeSeconds)} · v{health.Version})"
            : "Servicio QuotaPulse: DETENIDO (usa 'QuotaPulse.exe service start' o el botón Iniciar Servicio)";
        return new ServiceOperationResult(health.IsRunning, msg, health);
    }

    // Subcomando autostart -> habilita, deshabilita o consulta HKCU Run apuntando al servicio -> código salida
    private static int HandleAutostartCli(string[] args, bool asJson)
    {
        var action = args.Length > 1 ? args[1].Trim().ToLowerInvariant() : "status";
        var manager = new RegistryRunAutostartManager();
        var serviceExe = ServiceLifecycleManager.ResolveServiceExecutablePath(Environment.ProcessPath)
            ?? Environment.ProcessPath
            ?? Process.GetCurrentProcess().MainModule?.FileName
            ?? "QuotaPulse.Service.exe";
        var isDedicatedService = serviceExe.EndsWith(ServiceLifecycleManager.ServiceExecutableName, StringComparison.OrdinalIgnoreCase);

        string msg;
        if (action == "enable")
        {
            var cmd = manager.Enable(serviceExe, arguments: isDedicatedService ? null : "--resident");
            msg = $"Autostart del servicio habilitado: {cmd}";
        }
        else if (action == "disable")
        {
            var removed = manager.Disable();
            var taskRemoved = ServiceLifecycleManager.TryDeleteScheduledTask();
            msg = (removed || taskRemoved) ? "Autostart (HKCU y tarea programada) deshabilitado limpiamente." : "Autostart ya estaba deshabilitado.";
        }
        else
        {
            var cmd = manager.GetRegisteredCommand();
            msg = string.IsNullOrWhiteSpace(cmd) ? "Autostart: DESHABILITADO" : $"Autostart: HABILITADO ({cmd})";
        }

        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                enabled = manager.IsEnabled(),
                command = manager.GetRegisteredCommand(),
                message = msg
            }, CliJsonOptions));
        }
        else
        {
            Console.WriteLine(msg);
        }

        return 0;
    }

    private static PoolTarget ParsePoolFlag(string[] args)
    {
        for (var i = 1; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--pool", StringComparison.OrdinalIgnoreCase))
            {
                return args[i + 1].Trim().ToLowerInvariant() switch
                {
                    "gemini" => PoolTarget.Gemini,
                    "claude" or "3p" => PoolTarget.Claude,
                    "codex" or "openai" or "chatgpt" => PoolTarget.Codex,
                    _ => PoolTarget.All
                };
            }
        }

        return PoolTarget.All;
    }

    private static int ParseMinutesFlag(string[] args, int defaultMinutes)
    {
        for (var i = 1; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], "--minutes", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(args[i + 1], out var parsed) &&
                parsed > 0)
            {
                return Math.Clamp(parsed, 1, 1440);
            }
        }

        return defaultMinutes;
    }

    private static bool IsResidentRunning()
    {
        if (Mutex.TryOpenExisting(IpcPipeName.MutexForCurrentUser(), out var existing))
        {
            existing.Dispose();
            return true;
        }

        return false;
    }

    private static PulseEngine BuildStandaloneEngine()
    {
        var runner = new ProcessAgyCliRunner();
        var guard = new BillingAndSubscriptionGuard(new FileSystemBillingProbe());
        var codexRunner = new ProcessCodexCliRunner();
        var codexGuard = new CodexBillingGuard(new FileSystemCodexBillingProbe());
        return new PulseEngine(runner, guard, new AppConfigStore(), new PulseStateStore(), new RotatedJsonlLedger(), null, codexRunner, codexGuard);
    }

    private static void PrintResponse(IpcResponse response, bool asJson)
    {
        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(response, CliJsonOptions));
            return;
        }

        var st = response.State;
        var health = response.ServiceHealth;
        var svcLine = health is { IsRunning: true }
            ? $"ACTIVO (PID {health.Pid} · Uptime {ServiceLifecycleManager.FormatUptime(health.UptimeSeconds)})"
            : (response.ResidentPid.HasValue ? $"ACTIVO (PID {response.ResidentPid})" : "DETENIDO (offline)");
        Console.WriteLine($"Servicio: {svcLine} | Estado Motor: {st?.LastStatus}");
        Console.WriteLine($"Detalle: {response.Message}");
        Console.WriteLine($"Planes vigentes: Antigravity = {st?.AntigravityPlan?.PlanName ?? "N/D"} | Codex = {st?.CodexPlan?.PlanName ?? "N/D"}");
        Console.WriteLine($"Escudo AGY: {st?.LastBillingSummary}");
        if (!string.IsNullOrWhiteSpace(st?.LastCodexBillingSummary))
        {
            Console.WriteLine($"Escudo Codex: {st.LastCodexBillingSummary}");
        }

        var g5 = st?.LastQuotaSnapshot?.GeminiFiveHour;
        var gw = st?.LastQuotaSnapshot?.GeminiWeekly;
        var c5 = st?.LastQuotaSnapshot?.ThirdPartyFiveHour;
        var cw = st?.LastQuotaSnapshot?.ThirdPartyWeekly;
        var x5 = st?.LastQuotaSnapshot?.CodexFiveHour;
        var xw = st?.LastQuotaSnapshot?.CodexWeekly;

        if (g5 is not null)
        {
            Console.WriteLine($"Gemini 5h: {g5.RemainingPercent:F1}% (Reset local: {g5.ResetTimeUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss})");
        }
        if (gw is not null)
        {
            Console.WriteLine($"Gemini Semanal: {gw.RemainingPercent:F1}% (Reset local: {gw.ResetTimeUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss})");
        }
        if (c5 is not null)
        {
            var c5Text = c5.Disabled ? "DESHABILITADO (esperando semanal)" : $"{c5.RemainingPercent:F1}% (Reset local: {c5.ResetTimeUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss})";
            Console.WriteLine($"Claude 5h: {c5Text}");
        }
        if (cw is not null)
        {
            Console.WriteLine($"Claude Semanal: {cw.RemainingPercent:F1}% (Reset local: {cw.ResetTimeUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss})");
        }
        if (x5 is not null)
        {
            var x5Text = x5.Disabled ? "DESHABILITADO" : $"{x5.RemainingPercent:F0}% (Reset local: {x5.ResetTimeUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss})";
            Console.WriteLine($"Codex 5h: {x5Text}");
        }
        if (xw is not null)
        {
            Console.WriteLine($"Codex Semanal: {xw.RemainingPercent:F0}% (Reset local: {xw.ResetTimeUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss})");
        }
    }
}
