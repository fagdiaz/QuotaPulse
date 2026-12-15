using System.Globalization;
using System.Text.Json;
using QuotaPulse.Core.Quota;

namespace QuotaPulse.Core.Billing;

public sealed record CodexBillingProbeSnapshot(
    bool AuthFileExists,
    bool AuthFileValidJson,
    string? AuthMode,
    bool StoredApiKeyPresent,
    IReadOnlyList<string> ActiveOpenAiEnvVarNames,
    string AuthFilePath);

public sealed record CodexTelemetrySnapshot(
    DateTimeOffset CapturedAtUtc,
    bool AccountReadSucceeded,
    bool RateLimitsReadSucceeded,
    string AccountType,
    string PlanType,
    bool OrdinaryUsageAllowed,
    bool SpendControlReached,
    bool HasPaidCredits,
    bool CreditsUnlimited,
    string CreditsBalance,
    int? PrimaryUsedPercent,
    int? PrimaryWindowDurationMins,
    DateTimeOffset? PrimaryResetTimeUtc,
    int? SecondaryUsedPercent,
    int? SecondaryWindowDurationMins,
    DateTimeOffset? SecondaryResetTimeUtc,
    string? ErrorMessage = null)
{
    public static readonly IReadOnlySet<string> EligibleSubscriptionPlanCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "plus",
        "pro",
        "team",
        "business",
        "enterprise",
        "edu"
    };

    // Telemetría Codex -> construye descriptor legible del plan vigente -> ProviderPlanInfo
    public ProviderPlanInfo ToPlanInfo()
    {
        if (!AccountReadSucceeded && !RateLimitsReadSucceeded)
        {
            return new ProviderPlanInfo(
                ProviderKind.Codex,
                "Codex (OpenAI)",
                "Codex desconectado / no disponible",
                "unavailable",
                IsActiveSubscription: false,
                IsAutoDetected: true,
                "codex app-server");
        }

        if (string.Equals(AccountType, "apiKey", StringComparison.OrdinalIgnoreCase))
        {
            return new ProviderPlanInfo(
                ProviderKind.Codex,
                "Codex (OpenAI)",
                "OpenAI API Key (Bloqueado)",
                "apikey",
                IsActiveSubscription: false,
                IsAutoDetected: true,
                "codex app-server (account/read)");
        }

        var normalizedCode = string.IsNullOrWhiteSpace(PlanType) ? "unknown" : PlanType.Trim().ToLowerInvariant();
        var friendly = normalizedCode switch
        {
            "plus" => "ChatGPT Plus",
            "pro" => "ChatGPT Pro",
            "team" => "ChatGPT Team",
            "business" => "ChatGPT Business",
            "enterprise" => "ChatGPT Enterprise",
            "edu" => "ChatGPT Edu",
            "free" => "ChatGPT Free (No elegible)",
            "unknown" => "Plan Codex desconocido",
            _ => $"ChatGPT {CultureInfo.InvariantCulture.TextInfo.ToTitleCase(normalizedCode.Replace('_', ' '))}"
        };

        var isEligible = string.Equals(AccountType, "chatgpt", StringComparison.OrdinalIgnoreCase) &&
                         EligibleSubscriptionPlanCodes.Contains(normalizedCode);

        return new ProviderPlanInfo(
            ProviderKind.Codex,
            "Codex (OpenAI)",
            friendly,
            normalizedCode,
            IsActiveSubscription: isEligible,
            IsAutoDetected: true,
            "codex app-server (account/read)");
    }

    // Ventana primaria (300 min) -> normaliza a QuotaBucket compatible con el motor -> QuotaBucket o null
    public QuotaBucket? ToFiveHourBucket()
    {
        if (!RateLimitsReadSucceeded || !PrimaryUsedPercent.HasValue)
        {
            return null;
        }

        var used = Math.Clamp(PrimaryUsedPercent.Value, 0, 100);
        var remainingFraction = Math.Clamp((100.0 - used) / 100.0, 0.0, 1.0);
        var disabled = !OrdinaryUsageAllowed && used >= 100;
        var mins = PrimaryWindowDurationMins ?? 300;

        return new QuotaBucket(
            "codex-5h",
            "Codex 5-Hour Limit Remaining",
            "5h",
            remainingFraction,
            PrimaryResetTimeUtc,
            disabled,
            $"Ventana {mins}m · usado {used}%");
    }

    // Ventana secundaria (7d) -> normaliza a QuotaBucket semanal -> QuotaBucket o null
    public QuotaBucket? ToWeeklyBucket()
    {
        if (!RateLimitsReadSucceeded || !SecondaryUsedPercent.HasValue)
        {
            return null;
        }

        var used = Math.Clamp(SecondaryUsedPercent.Value, 0, 100);
        var remainingFraction = Math.Clamp((100.0 - used) / 100.0, 0.0, 1.0);
        var disabled = !OrdinaryUsageAllowed && used >= 100;
        var mins = SecondaryWindowDurationMins ?? 10080;

        return new QuotaBucket(
            "codex-weekly",
            "Codex Weekly Limit Remaining",
            "weekly",
            remainingFraction,
            SecondaryResetTimeUtc,
            disabled,
            $"Ventana {mins}m · usado {used}%");
    }
}

public sealed record CodexBillingGuardResult(
    bool IsAllowed,
    BillingBlockReason Reason,
    string Summary,
    CodexBillingProbeSnapshot Probe);

public interface ICodexBillingEnvironmentProbe
{
    CodexBillingProbeSnapshot Probe();
}

public sealed class FileSystemCodexBillingProbe : ICodexBillingEnvironmentProbe
{
    public static readonly IReadOnlyList<string> MonitoredOpenAiEnvVars =
    [
        "OPENAI_API_KEY",
        "CODEX_API_KEY"
    ];

    private readonly string _authFilePath;
    private readonly Func<string, IEnumerable<string?>> _envValuesReader;

    public FileSystemCodexBillingProbe(
        string? authFilePath = null,
        Func<string, string?>? envReader = null)
    {
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _authFilePath = string.IsNullOrWhiteSpace(authFilePath)
            ? Path.Combine(userProfile, ".codex", "auth.json")
            : authFilePath;
        _envValuesReader = envReader is not null
            ? name => [envReader(name)]
            : ReadAllEnvironmentScopes;
    }

    // auth.json y env OPENAI/CODEX -> lee auth_mode y presencia de API key sin secretos -> snapshot
    public CodexBillingProbeSnapshot Probe()
    {
        var activeEnvVars = new List<string>();
        foreach (var envName in MonitoredOpenAiEnvVars)
        {
            if (_envValuesReader(envName).Any(val => !string.IsNullOrWhiteSpace(val)))
            {
                activeEnvVars.Add(envName);
            }
        }

        if (!File.Exists(_authFilePath))
        {
            return new CodexBillingProbeSnapshot(false, true, null, false, activeEnvVars, _authFilePath);
        }

        try
        {
            var raw = File.ReadAllText(_authFilePath);
            if (string.IsNullOrWhiteSpace(raw))
            {
                return new CodexBillingProbeSnapshot(true, false, null, false, activeEnvVars, _authFilePath);
            }

            using var doc = JsonDocument.Parse(raw);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new CodexBillingProbeSnapshot(true, false, null, false, activeEnvVars, _authFilePath);
            }

            var root = doc.RootElement;
            string? authMode = null;
            if (root.TryGetProperty("auth_mode", out var modeEl) && modeEl.ValueKind == JsonValueKind.String)
            {
                authMode = modeEl.GetString();
            }

            var storedKeyPresent = false;
            if (root.TryGetProperty("OPENAI_API_KEY", out var keyEl) &&
                keyEl.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(keyEl.GetString()))
            {
                storedKeyPresent = true;
            }

            return new CodexBillingProbeSnapshot(true, true, authMode, storedKeyPresent, activeEnvVars, _authFilePath);
        }
        catch
        {
            return new CodexBillingProbeSnapshot(true, false, null, false, activeEnvVars, _authFilePath);
        }
    }

    // Nombre de variable -> lee Process, User y Machine independientemente -> secuencia de valores
    private static IEnumerable<string?> ReadAllEnvironmentScopes(string name) =>
    [
        Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Process),
        Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User),
        Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine)
    ];
}

public sealed class CodexBillingGuard
{
    private readonly ICodexBillingEnvironmentProbe _probe;

    public CodexBillingGuard(ICodexBillingEnvironmentProbe probe)
    {
        _probe = probe;
    }

    // Entorno local Codex -> valida Candados 1 y 2 antes de invocar codex -> resultado fail-closed
    public CodexBillingGuardResult EvaluateLocalLock()
    {
        var snap = _probe.Probe();

        if (snap.ActiveOpenAiEnvVarNames.Count > 0)
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexApiKeyEnvDetected,
                $"Codex bloqueado: variable de facturación directa detectada ({string.Join(", ", snap.ActiveOpenAiEnvVarNames)}).",
                snap);
        }

        if (!snap.AuthFileExists)
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexNotChatGptAuth,
                "Codex bloqueado: no existe ~/.codex/auth.json (sesión ChatGPT no iniciada).",
                snap);
        }

        if (!snap.AuthFileValidJson)
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexAuthCorrupted,
                "Codex bloqueado: ~/.codex/auth.json está corrupto o ilegible (fail-closed).",
                snap);
        }

        if (snap.StoredApiKeyPresent)
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexApiKeyEnvDetected,
                "Codex bloqueado: OPENAI_API_KEY presente en ~/.codex/auth.json (riesgo de cobro por API).",
                snap);
        }

        if (!string.Equals(snap.AuthMode, "chatgpt", StringComparison.OrdinalIgnoreCase))
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexNotChatGptAuth,
                $"Codex bloqueado: auth_mode='{snap.AuthMode ?? "desconocido"}' (se exige suscripción 'chatgpt').",
                snap);
        }

        return new CodexBillingGuardResult(
            true,
            BillingBlockReason.None,
            "Escudo local Codex OK: auth_mode=chatgpt sin OPENAI_API_KEY.",
            snap);
    }

    // Telemetría codex app-server -> valida Candados 3 y 4 (plan Plus/Pro y cero overage) -> resultado
    public CodexBillingGuardResult EvaluateWithTelemetry(CodexTelemetrySnapshot? telemetry, string? error = null)
    {
        var local = EvaluateLocalLock();
        if (!local.IsAllowed)
        {
            return local;
        }

        if (telemetry is null || !telemetry.AccountReadSucceeded || !telemetry.RateLimitsReadSucceeded)
        {
            var reasonMsg = string.IsNullOrWhiteSpace(error)
                ? (telemetry?.ErrorMessage ?? "no se pudo leer cuenta/cuotas desde codex app-server.")
                : error;
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexCliUnavailable,
                $"Codex bloqueado: {reasonMsg}",
                local.Probe);
        }

        if (!string.Equals(telemetry.AccountType, "chatgpt", StringComparison.OrdinalIgnoreCase))
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexNotChatGptAuth,
                $"Codex bloqueado: tipo de cuenta '{telemetry.AccountType}' (se exige suscripción ChatGPT).",
                local.Probe);
        }

        var planInfo = telemetry.ToPlanInfo();
        if (!planInfo.IsActiveSubscription)
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexPlanNotEligible,
                $"Codex bloqueado: plan '{planInfo.PlanName}' no es una suscripción paga elegible (Plus/Pro/Team).",
                local.Probe);
        }

        if (telemetry.SpendControlReached)
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexPaidCreditsOverage,
                "Codex bloqueado: control de gasto alcanzado (spendControlReached=true).",
                local.Probe);
        }

        var primaryExhausted = (telemetry.PrimaryUsedPercent ?? 0) >= 100;
        var secondaryExhausted = (telemetry.SecondaryUsedPercent ?? 0) >= 100;
        if ((telemetry.HasPaidCredits || telemetry.CreditsUnlimited) && (primaryExhausted || secondaryExhausted))
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexPaidCreditsOverage,
                "Codex bloqueado: créditos pagos o ilimitados detectados con ventana agotada (fail-closed).",
                local.Probe);
        }

        if (!telemetry.OrdinaryUsageAllowed)
        {
            return new CodexBillingGuardResult(
                false,
                BillingBlockReason.BlockedCodexPaidCreditsOverage,
                "Codex bloqueado: ordinaryUsageAllowed=false (fail-closed para evitar cobro extra).",
                local.Probe);
        }

        return new CodexBillingGuardResult(
            true,
            BillingBlockReason.None,
            $"Escudo Codex OK: {planInfo.PlanName} activo, sin OPENAI_API_KEY ni créditos extra.",
            local.Probe);
    }
}
