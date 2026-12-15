using System.Text.Json;
using QuotaPulse.Core.Quota;

namespace QuotaPulse.Core.Billing;

public enum BillingBlockReason
{
    None = 0,
    BlockedIdeConfigCorrupted,
    BlockedIdePaidCreditsEnabled,
    BlockedCliSettingsCorrupted,
    BlockedCliPaidCreditsEnabled,
    BlockedPaidApiKeyEnvDetected,
    BlockedSubscriptionInactive,
    BlockedCodexApiKeyEnvDetected,
    BlockedCodexAuthCorrupted,
    BlockedCodexNotChatGptAuth,
    BlockedCodexPlanNotEligible,
    BlockedCodexPaidCreditsOverage,
    BlockedCodexCliUnavailable
}

public sealed record BillingProbeSnapshot(
    bool IdeConfigExists,
    bool IdeConfigValidJson,
    bool? IdeUseAiCredits,
    bool CliSettingsExists,
    bool CliSettingsValidJson,
    bool? CliUseG1Credits,
    IReadOnlyList<string> ActivePaidEnvVarNames,
    string IdeConfigPath,
    string CliSettingsPath);

public sealed record BillingGuardResult(
    bool IsAllowed,
    BillingBlockReason Reason,
    string Summary,
    BillingProbeSnapshot Probe);

public interface IBillingEnvironmentProbe
{
    BillingProbeSnapshot Probe();
}

public sealed class FileSystemBillingProbe : IBillingEnvironmentProbe
{
    public static readonly IReadOnlyList<string> MonitoredPaidEnvVars =
    [
        "GEMINI_API_KEY",
        "GOOGLE_API_KEY",
        "GOOGLE_GENAI_USE_VERTEXAI",
        "ANTHROPIC_API_KEY"
    ];

    private readonly string _ideConfigPath;
    private readonly string _cliSettingsPath;
    private readonly Func<string, IEnumerable<string?>> _envValuesReader;

    public FileSystemBillingProbe(
        string? ideConfigPath = null,
        string? cliSettingsPath = null,
        Func<string, string?>? envReader = null)
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _ideConfigPath = string.IsNullOrWhiteSpace(ideConfigPath)
            ? Path.Combine(userProfile, ".gemini", "config", "config.json")
            : ideConfigPath;
        _cliSettingsPath = string.IsNullOrWhiteSpace(cliSettingsPath)
            ? Path.Combine(userProfile, ".gemini", "antigravity-cli", "settings.json")
            : cliSettingsPath;
        _envValuesReader = envReader is not null
            ? name => [envReader(name)]
            : ReadAllEnvironmentScopes;
    }

    // Rutas de config IDE/CLI y variables de entorno -> inspecciona flags de pago sin exponer valores -> BillingProbeSnapshot
    public BillingProbeSnapshot Probe()
    {
        var (ideExists, ideValid, ideUseAiCredits) = ReadBooleanFlag(_ideConfigPath, "userSettings", "useAiCredits");
        var (cliExists, cliValid, cliUseG1Credits) = ReadBooleanFlag(_cliSettingsPath, null, "useG1Credits");

        var activePaidVars = new List<string>();
        foreach (var envName in MonitoredPaidEnvVars)
        {
            if (_envValuesReader(envName).Any(raw => IsPaidEnvValueActive(envName, raw)))
            {
                activePaidVars.Add(envName);
            }
        }

        return new BillingProbeSnapshot(
            ideExists,
            ideValid,
            ideUseAiCredits,
            cliExists,
            cliValid,
            cliUseG1Credits,
            activePaidVars,
            _ideConfigPath,
            _cliSettingsPath);
    }

    // Archivo JSON y clave booleana -> lee bandera en solo lectura aplicando fail-closed si está corrupto -> tupla estado
    private static (bool Exists, bool ValidJson, bool? FlagValue) ReadBooleanFlag(
        string path,
        string? parentObjectName,
        string propertyName)
    {
        if (!File.Exists(path))
        {
            return (false, true, null);
        }

        try
        {
            var raw = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return (true, false, null);
            }

            using var doc = JsonDocument.Parse(raw);
            var target = doc.RootElement;
            if (target.ValueKind != JsonValueKind.Object)
            {
                return (true, false, null);
            }

            if (!string.IsNullOrEmpty(parentObjectName))
            {
                if (!target.TryGetProperty(parentObjectName, out target))
                {
                    return (true, true, null);
                }

                if (target.ValueKind != JsonValueKind.Object)
                {
                    return (true, false, null);
                }
            }

            if (!target.TryGetProperty(propertyName, out var prop))
            {
                return (true, true, null);
            }

            return prop.ValueKind switch
            {
                JsonValueKind.True => (true, true, true),
                JsonValueKind.False => (true, true, false),
                _ => (true, false, null)
            };
        }
        catch
        {
            return (true, false, null);
        }
    }

    // Nombre y valor de variable -> determina si habilita cobro directo sin guardar el secreto -> booleano
    private static bool IsPaidEnvValueActive(string envName, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (string.Equals(envName, "GOOGLE_GENAI_USE_VERTEXAI", StringComparison.OrdinalIgnoreCase))
        {
            return !string.Equals(trimmed, "false", StringComparison.OrdinalIgnoreCase) &&
                   !string.Equals(trimmed, "0", StringComparison.OrdinalIgnoreCase);
        }

        return true;
    }

    // Nombre de variable -> consulta ámbitos Process, User y Machine independientemente -> secuencia de valores
    private static IEnumerable<string?> ReadAllEnvironmentScopes(string name) =>
    [
        Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process),
        Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User),
        Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine)
    ];
}

public sealed class BillingAndSubscriptionGuard
{
    private readonly IBillingEnvironmentProbe _probe;

    public BillingAndSubscriptionGuard(IBillingEnvironmentProbe probe)
    {
        _probe = probe;
    }

    // Entorno local -> valida Candados 1 y 2 antes de invocar cualquier comando CLI -> BillingGuardResult fail-closed
    public BillingGuardResult EvaluateLocalBillingLock()
    {
        var snap = _probe.Probe();

        if (snap.IdeConfigExists && !snap.IdeConfigValidJson)
        {
            return new BillingGuardResult(
                false,
                BillingBlockReason.BlockedIdeConfigCorrupted,
                "Bloqueado: config.json de Antigravity IDE está corrupto o ilegible (fail-closed).",
                snap);
        }

        if (snap.IdeUseAiCredits == true)
        {
            return new BillingGuardResult(
                false,
                BillingBlockReason.BlockedIdePaidCreditsEnabled,
                "Bloqueado: créditos pagos habilitados en Antigravity IDE (useAiCredits=true).",
                snap);
        }

        if (snap.CliSettingsExists && !snap.CliSettingsValidJson)
        {
            return new BillingGuardResult(
                false,
                BillingBlockReason.BlockedCliSettingsCorrupted,
                "Bloqueado: settings.json de Antigravity CLI está corrupto o ilegible (fail-closed).",
                snap);
        }

        if (snap.CliUseG1Credits == true)
        {
            return new BillingGuardResult(
                false,
                BillingBlockReason.BlockedCliPaidCreditsEnabled,
                "Bloqueado: créditos pagos habilitados en Antigravity CLI (useG1Credits=true).",
                snap);
        }

        if (snap.ActivePaidEnvVarNames.Count > 0)
        {
            return new BillingGuardResult(
                false,
                BillingBlockReason.BlockedPaidApiKeyEnvDetected,
                $"Bloqueado: facturación directa por entorno detectada ({string.Join(", ", snap.ActivePaidEnvVarNames)}).",
                snap);
        }

        return new BillingGuardResult(
            true,
            BillingBlockReason.None,
            "Escudo activo: créditos pagos deshabilitados (useAiCredits=false, useG1Credits=false).",
            snap);
    }

    // Snapshot local y cuota oficial -> valida además suscripción activa en Gemini 5h/semanal -> BillingGuardResult
    public BillingGuardResult EvaluateWithQuota(QuotaSnapshot? snapshot, string? usageError = null)
    {
        var localLock = EvaluateLocalBillingLock();
        if (!localLock.IsAllowed)
        {
            return localLock;
        }

        if (snapshot is null || !string.Equals(snapshot.Status, "SUCCESS", StringComparison.OrdinalIgnoreCase))
        {
            return new BillingGuardResult(
                false,
                BillingBlockReason.BlockedSubscriptionInactive,
                string.IsNullOrWhiteSpace(usageError)
                    ? "Bloqueado: suscripción de Antigravity inactiva o no autenticada."
                    : $"Bloqueado: {usageError}",
                localLock.Probe);
        }

        var fiveHour = snapshot.GeminiFiveHour;
        var weekly = snapshot.GeminiWeekly;
        if (fiveHour is null || weekly is null)
        {
            return new BillingGuardResult(
                false,
                BillingBlockReason.BlockedSubscriptionInactive,
                "Bloqueado: faltan buckets 'gemini-5h' o 'gemini-weekly' en la cuenta actual.",
                localLock.Probe);
        }

        if (fiveHour.Disabled || weekly.Disabled)
        {
            return new BillingGuardResult(
                false,
                BillingBlockReason.BlockedSubscriptionInactive,
                "Bloqueado: la cuota de Gemini Models figura deshabilitada en la suscripción.",
                localLock.Probe);
        }

        return new BillingGuardResult(
            true,
            BillingBlockReason.None,
            "Suscripción activa y escudo cero créditos pagos verificado.",
            localLock.Probe);
    }
}
