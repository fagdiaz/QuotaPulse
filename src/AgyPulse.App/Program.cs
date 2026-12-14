using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using AgyPulse.Core.Autostart;
using AgyPulse.Core.Billing;
using AgyPulse.Core.Cli;
using AgyPulse.Core.Ipc;
using AgyPulse.Core.Pulse;
using AgyPulse.Core.Storage;

namespace AgyPulse.App;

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
        var isCliVerb = command is "status" or "pulse-now" or "pause" or "resume" or "autostart" or "shutdown" or "--help" or "-h";

        if (isCliVerb)
        {
            var attached = !Console.IsOutputRedirected && AttachConsole(-1);
            try
            {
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

        var startHiddenResident = command is "--resident" or "resident";
        var pipeName = IpcPipeName.ForCurrentUser();
        var mutexName = IpcPipeName.MutexForCurrentUser();

        using var instanceMutex = new Mutex(initiallyOwned: true, mutexName, out var createdNew);
        if (!createdNew)
        {
            // Ya existe un residente activo: solicitar por IPC abrir la ventana (si no es --resident) y salir
            if (!startHiddenResident)
            {
                _ = ResidentIpcClient.SendAsync(pipeName, new IpcRequest("show-ui")).GetAwaiter().GetResult();
            }

            return 0;
        }

        ApplicationConfiguration.Initialize();
        using var context = new ResidentApplicationContext(pipeName, openWindowOnStart: !startHiddenResident);
        Application.Run(context);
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
            Console.WriteLine("AgyPulse.exe — Residente de Cuota 5h y Centro de Control Antigravity");
            Console.WriteLine("Uso:");
            Console.WriteLine("  AgyPulse.exe                   Abre la ventana (o inicia residente + ventana)");
            Console.WriteLine("  AgyPulse.exe --resident        Inicia residente minimizado en bandeja");
            Console.WriteLine("  AgyPulse.exe ui                Abre la ventana del Centro de Control");
            Console.WriteLine("  AgyPulse.exe status [--json]   Muestra cuota 5h/semanal y estado del escudo");
            Console.WriteLine("  AgyPulse.exe pulse-now         Ejecuta pulso manual <=0.5% (si el escudo permite)");
            Console.WriteLine("  AgyPulse.exe pause [--minutes N] Pausa pulsos automáticos (default 60 min)");
            Console.WriteLine("  AgyPulse.exe resume            Reanuda pulsos y reinicia disyuntor");
            Console.WriteLine("  AgyPulse.exe autostart <enable|disable|status>");
            Console.WriteLine("  AgyPulse.exe shutdown          Detiene limpiamente el residente en ejecución");
            return 0;
        }

        if (verb == "autostart")
        {
            return HandleAutostartCli(args, asJson);
        }

        if (verb == "shutdown")
        {
            var res = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("shutdown")).ConfigureAwait(false);
            Console.WriteLine(res is null ? "No hay residente AgyPulse en ejecución." : res.Message);
            return 0;
        }

        if (verb == "pause")
        {
            var minutes = ParseMinutesFlag(args, defaultMinutes: 60);
            var ipcRes = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("pause", PauseMinutes: minutes)).ConfigureAwait(false);
            if (ipcRes is not null)
            {
                PrintResponse(ipcRes, asJson);
                return ipcRes.Success ? 0 : 1;
            }

            var engine = BuildStandaloneEngine();
            var st = await engine.PauseAsync(TimeSpan.FromMinutes(minutes)).ConfigureAwait(false);
            PrintResponse(new IpcResponse(true, st.LastStatusMessage, st), asJson);
            return 0;
        }

        if (verb == "resume")
        {
            var ipcRes = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("resume", ResetCircuitBreaker: true)).ConfigureAwait(false);
            if (ipcRes is not null)
            {
                PrintResponse(ipcRes, asJson);
                return ipcRes.Success ? 0 : 1;
            }

            var engine = BuildStandaloneEngine();
            var st = await engine.ResumeAsync(resetCircuitBreaker: true).ConfigureAwait(false);
            PrintResponse(new IpcResponse(true, st.LastStatusMessage, st), asJson);
            return 0;
        }

        if (verb == "pulse-now")
        {
            var ipcRes = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("pulse-now"), connectTimeoutMs: 1500, readTimeoutSeconds: 160).ConfigureAwait(false);
            if (ipcRes is not null)
            {
                PrintResponse(ipcRes, asJson);
                return ipcRes.Success ? 0 : 1;
            }

            // Evita duplicar pulsos si el residente está vivo pero ocupado/inaccesible momentáneamente
            if (IsResidentRunning())
            {
                PrintResponse(new IpcResponse(false, "Residente AgyPulse en ejecución pero no respondió por IPC; pulso duplicado cancelado."), asJson);
                return 1;
            }

            var engine = BuildStandaloneEngine();
            var eval = await engine.EvaluateAsync(forceManualPulse: true, queryOnly: false).ConfigureAwait(false);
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

    // Subcomando autostart -> habilita, deshabilita o consulta HKCU Run -> código salida
    private static int HandleAutostartCli(string[] args, bool asJson)
    {
        var action = args.Length > 1 ? args[1].Trim().ToLowerInvariant() : "status";
        var manager = new RegistryRunAutostartManager();
        var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "AgyPulse.exe";

        string msg;
        if (action == "enable")
        {
            var cmd = manager.Enable(exePath);
            msg = $"Autostart habilitado: {cmd}";
        }
        else if (action == "disable")
        {
            var removed = manager.Disable();
            msg = removed ? "Autostart deshabilitado limpiamente." : "Autostart ya estaba deshabilitado.";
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
        return new PulseEngine(runner, guard, new AppConfigStore(), new PulseStateStore(), new RotatedJsonlLedger());
    }

    private static void PrintResponse(IpcResponse response, bool asJson)
    {
        if (asJson)
        {
            Console.WriteLine(JsonSerializer.Serialize(response, CliJsonOptions));
            return;
        }

        Console.WriteLine($"Estado: {response.State?.LastStatus} | Residente PID: {(response.ResidentPid?.ToString() ?? "offline")}");
        Console.WriteLine($"Detalle: {response.Message}");
        Console.WriteLine($"Escudo: {response.State?.LastBillingSummary}");
        var g5 = response.State?.LastQuotaSnapshot?.GeminiFiveHour;
        var gw = response.State?.LastQuotaSnapshot?.GeminiWeekly;
        if (g5 is not null)
        {
            Console.WriteLine($"Gemini 5h: {g5.RemainingPercent:F1}% (Reset local: {g5.ResetTimeUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss})");
        }
        if (gw is not null)
        {
            Console.WriteLine($"Gemini Semanal: {gw.RemainingPercent:F1}% (Reset local: {gw.ResetTimeUtc?.ToLocalTime():yyyy-MM-dd HH:mm:ss})");
        }
    }
}
