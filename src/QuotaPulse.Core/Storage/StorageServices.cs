using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Quota;

namespace QuotaPulse.Core.Storage;

public sealed record QuotaPulseConfig
{
    public const double HardMinWeeklyReserveFloor = 0.05;
    public const double HardMinTargetPulseFraction = 0.001;
    public const double HardMaxTargetPulseFraction = 0.025;
    public const double HardMaxDeltaFraction = 0.05;
    public const int HardMaxCodexDeltaPercent = 5;
    public const int HardMaxCalibrationSteps = 3;
    public const string DefaultCodexPulseModel = "gpt-6.2-sol";

    public bool AutoPulseEnabled { get; init; } = true;
    public bool GeminiPoolEnabled { get; init; } = true;
    public bool ClaudePoolEnabled { get; init; } = true;
    public bool CodexPoolEnabled { get; init; } = true;
    public double WeeklyReserveFloor { get; init; } = 0.15;
    public double TargetPulseFraction { get; init; } = 0.01;
    public double MaxAllowedDeltaFraction { get; init; } = 0.03;
    public int CodexTargetPulsePercent { get; init; } = 1;
    public int CodexMaxAllowedDeltaPercent { get; init; } = 3;
    public int MaxCalibrationStepsPerPulse { get; init; } = 3;
    public int PostPulseSettleDelayMs { get; init; } = 12000;
    public int GraceBufferSeconds { get; init; } = 35;
    public string PulseModelId { get; init; } = Cli.AgyCommandBuilder.DefaultPulseModel;
    public string GeminiPulseModelId { get; init; } = Cli.AgyCommandBuilder.DefaultPulseModel;
    public string ClaudePulseModelId { get; init; } = Cli.AgyCommandBuilder.DefaultClaudePulseModel;
    public string CodexPulseModelId { get; init; } = DefaultCodexPulseModel;
    public string AntigravityPlanFallbackLabel { get; init; } = "Antigravity Pro";
    public int PulseTimeoutSeconds { get; init; } = 45;
    public bool UseActiveSchedule { get; init; } = false;
    public int ActiveStartHourLocal { get; init; } = 7;
    public int ActiveEndHourLocal { get; init; } = 23;
    public bool NotificationsEnabled { get; init; } = true;
    public int SweetSpotMinutesThreshold { get; init; } = 90;
    public List<string> WorkspaceRoots { get; init; } = [@"F:\08 - Desarrollo", @"F:\React"];

    // Identificador de modelo -> valida allowlist alfanumérica estricta sin metacaracteres -> booleano
    public static bool IsSafeModelIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.Trim();
        if (trimmed.Length > 100)
        {
            return false;
        }

        foreach (var ch in trimmed)
        {
            if (!(char.IsLetterOrDigit(ch) || ch is '.' or '_' or '-' or ':' or '/'))
            {
                return false;
            }
        }

        return true;
    }

    // Configuración recibida -> aplica límites constitucionales y allowlist de modelos -> copia sanitizada
    public QuotaPulseConfig Normalize()
    {
        var rawGemini = !string.IsNullOrWhiteSpace(GeminiPulseModelId) ? GeminiPulseModelId.Trim() : PulseModelId?.Trim();
        var resolvedGemini = IsSafeModelIdentifier(rawGemini) ? rawGemini! : Cli.AgyCommandBuilder.DefaultPulseModel;
        var resolvedClaude = IsSafeModelIdentifier(ClaudePulseModelId)
            ? ClaudePulseModelId.Trim()
            : Cli.AgyCommandBuilder.DefaultClaudePulseModel;
        var resolvedCodex = IsSafeModelIdentifier(CodexPulseModelId)
            ? CodexPulseModelId.Trim()
            : DefaultCodexPulseModel;
        var resolvedAgyPlanLabel = string.IsNullOrWhiteSpace(AntigravityPlanFallbackLabel)
            ? "Antigravity Pro"
            : AntigravityPlanFallbackLabel.Trim();

        var clampedTarget = Math.Clamp(TargetPulseFraction, HardMinTargetPulseFraction, HardMaxTargetPulseFraction);
        var minSafeCeiling = Math.Max(0.01, clampedTarget + 0.005);
        var clampedCodexTarget = Math.Clamp(CodexTargetPulsePercent, 1, 3);
        var minSafeCodexCeiling = Math.Max(2, clampedCodexTarget + 1);

        return this with
        {
            WeeklyReserveFloor = Math.Clamp(WeeklyReserveFloor, HardMinWeeklyReserveFloor, 0.90),
            TargetPulseFraction = clampedTarget,
            MaxAllowedDeltaFraction = Math.Clamp(MaxAllowedDeltaFraction, minSafeCeiling, HardMaxDeltaFraction),
            CodexTargetPulsePercent = clampedCodexTarget,
            CodexMaxAllowedDeltaPercent = Math.Clamp(CodexMaxAllowedDeltaPercent, minSafeCodexCeiling, HardMaxCodexDeltaPercent),
            MaxCalibrationStepsPerPulse = Math.Clamp(MaxCalibrationStepsPerPulse, 1, HardMaxCalibrationSteps),
            PostPulseSettleDelayMs = Math.Clamp(PostPulseSettleDelayMs, 0, 20_000),
            GraceBufferSeconds = Math.Clamp(GraceBufferSeconds, 10, 300),
            PulseTimeoutSeconds = Math.Clamp(PulseTimeoutSeconds, 10, 120),
            ActiveStartHourLocal = Math.Clamp(ActiveStartHourLocal, 0, 23),
            ActiveEndHourLocal = Math.Clamp(ActiveEndHourLocal, 0, 23),
            SweetSpotMinutesThreshold = Math.Clamp(SweetSpotMinutesThreshold, 15, 240),
            PulseModelId = resolvedGemini,
            GeminiPulseModelId = resolvedGemini,
            ClaudePulseModelId = resolvedClaude,
            CodexPulseModelId = resolvedCodex,
            AntigravityPlanFallbackLabel = resolvedAgyPlanLabel
        };
    }
}

public enum PulseEngineStatus
{
    Unknown = 0,
    WaitingForReset,
    PulsedSuccessfully,
    PausedManually,
    PausedAutoDisabled,
    PausedBilling,
    PausedSubscription,
    PausedWeeklyFloor,
    PausedSchedule,
    CircuitBreakerTripped,
    PulseFailed
}

public sealed record PoolRuntimeState
{
    public PulseEngineStatus LastStatus { get; init; } = PulseEngineStatus.Unknown;
    public string LastStatusMessage { get; init; } = "Sin evaluación aún.";
    public DateTimeOffset? LastPulseUtc { get; init; }
    public DateTimeOffset? NextScheduledCheckUtc { get; init; }
    public DateTimeOffset? PausedUntilUtc { get; init; }
    public bool CircuitBreakerTripped { get; init; }
    public string? CircuitBreakerReason { get; init; }
}

public sealed record QuotaPulseState
{
    public const int MaxOrphanIds = 50;

    public PulseEngineStatus LastStatus { get; init; } = PulseEngineStatus.Unknown;
    public string LastStatusMessage { get; init; } = "Inicializando motor Dual-Pool.";
    public DateTimeOffset? LastEvaluationUtc { get; init; }
    public DateTimeOffset? LastPulseUtc { get; init; }
    public DateTimeOffset? NextScheduledCheckUtc { get; init; }
    public DateTimeOffset? PausedUntilUtc { get; init; }
    public bool CircuitBreakerTripped { get; init; }
    public string? CircuitBreakerReason { get; init; }
    public BillingBlockReason LastBillingBlockReason { get; init; } = BillingBlockReason.None;
    public string LastBillingSummary { get; init; } = string.Empty;
    public BillingBlockReason LastCodexBillingBlockReason { get; init; } = BillingBlockReason.None;
    public string LastCodexBillingSummary { get; init; } = string.Empty;
    public ProviderPlanInfo? AntigravityPlan { get; init; }
    public ProviderPlanInfo? CodexPlan { get; init; }
    public QuotaSnapshot? LastQuotaSnapshot { get; init; }
    public List<string> OrphanConversationIds { get; init; } = [];
    public PoolRuntimeState? GeminiState { get; init; }
    public PoolRuntimeState? ClaudeState { get; init; }
    public PoolRuntimeState? CodexState { get; init; }

    // Estado heredado o v2.0 -> obtiene estado efectivo de Pool B Gemini sin valores nulos -> PoolRuntimeState
    public PoolRuntimeState GetEffectiveGeminiState() => GeminiState ?? new PoolRuntimeState
    {
        LastStatus = LastStatus,
        LastStatusMessage = LastStatusMessage,
        LastPulseUtc = LastPulseUtc,
        NextScheduledCheckUtc = NextScheduledCheckUtc,
        PausedUntilUtc = PausedUntilUtc,
        CircuitBreakerTripped = CircuitBreakerTripped,
        CircuitBreakerReason = CircuitBreakerReason
    };

    // Estado heredado o v2.0 -> obtiene estado efectivo de Pool C Claude sin valores nulos -> PoolRuntimeState
    public PoolRuntimeState GetEffectiveClaudeState() => ClaudeState ?? new PoolRuntimeState
    {
        LastStatus = PulseEngineStatus.Unknown,
        LastStatusMessage = "Pool C Claude aguardando evaluación."
    };

    // Estado heredado o v2.0 -> obtiene estado efectivo de Pool A Codex sin valores nulos -> PoolRuntimeState
    public PoolRuntimeState GetEffectiveCodexState() => CodexState ?? new PoolRuntimeState
    {
        LastStatus = PulseEngineStatus.Unknown,
        LastStatusMessage = "Pool A Codex aguardando evaluación."
    };
}

public sealed record PulseLedgerEntry(
    DateTimeOffset TimestampUtc,
    string EventType,
    PulseEngineStatus Status,
    string Message,
    BillingBlockReason BillingReason,
    double? FiveHourBeforeFraction,
    double? FiveHourAfterFraction,
    double? DeltaFraction,
    double? WeeklyRemainingFraction,
    int? TotalTokens,
    DateTimeOffset? NewResetTimeUtc,
    string? CleanedConversationId,
    bool? CleanupSucceeded,
    PoolTarget? Pool = null);

public static class QuotaPulsePaths
{
    // Perfil local de Windows -> resuelve carpeta acotada %LOCALAPPDATA%\QuotaPulse -> ruta absoluta
    public static string GetDefaultDataDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "QuotaPulse");

    // Perfil local de Windows -> resuelve carpeta heredada %LOCALAPPDATA%\AgyPulse -> ruta absoluta
    public static string GetLegacyDataDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgyPulse");

    // Migración única no destructiva -> copia config.json y state.json desde AgyPulse si faltan en QuotaPulse -> conteo copiado
    public static int MigrateLegacyDataIfNeeded(string targetDirectory, string? legacyDirectory = null)
    {
        var sourceDir = string.IsNullOrWhiteSpace(legacyDirectory) ? GetLegacyDataDirectory() : legacyDirectory;
        if (!Directory.Exists(sourceDir) ||
            string.Equals(Path.GetFullPath(sourceDir), Path.GetFullPath(targetDirectory), StringComparison.OrdinalIgnoreCase))
        {
            return 0;
        }

        var copied = 0;
        foreach (var fileName in new[] { "config.json", "state.json" })
        {
            var src = Path.Combine(sourceDir, fileName);
            var dst = Path.Combine(targetDirectory, fileName);
            if (File.Exists(src) && !File.Exists(dst))
            {
                try
                {
                    Directory.CreateDirectory(targetDirectory);
                    File.Copy(src, dst, overwrite: false);
                    copied++;
                }
                catch
                {
                    // Migración best-effort: no interrumpe el arranque si el archivo heredado está bloqueado.
                }
            }
        }

        return copied;
    }
}

internal static class JsonStoreHelper
{
    public static readonly JsonSerializerOptions PrettyOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public static readonly JsonSerializerOptions CompactOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    // Objeto serializable y ruta destino -> escribe archivo temporal y reemplaza atómicamente -> evita corrupción
    public static void WriteJsonAtomic<T>(string filePath, T value, JsonSerializerOptions options)
    {
        var dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmpPath = $"{filePath}.{Guid.NewGuid():N}.tmp";
        var json = JsonSerializer.Serialize(value, options);
        File.WriteAllText(tmpPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tmpPath, filePath, overwrite: true);
    }
}

public sealed class AppConfigStore
{
    private readonly string _configFilePath;

    public AppConfigStore(string? dataDirectory = null)
    {
        var usingDefault = string.IsNullOrWhiteSpace(dataDirectory);
        var root = usingDefault ? QuotaPulsePaths.GetDefaultDataDirectory() : dataDirectory!;
        if (usingDefault)
        {
            QuotaPulsePaths.MigrateLegacyDataIfNeeded(root);
        }

        _configFilePath = Path.Combine(root, "config.json");
    }

    public string ConfigFilePath => _configFilePath;

    // Archivo config.json -> carga preferencias locales o retorna valores seguros por defecto -> QuotaPulseConfig
    public QuotaPulseConfig Load()
    {
        if (!File.Exists(_configFilePath))
        {
            return new QuotaPulseConfig().Normalize();
        }

        try
        {
            var raw = File.ReadAllText(_configFilePath);
            var parsed = JsonSerializer.Deserialize<QuotaPulseConfig>(raw, JsonStoreHelper.PrettyOptions);
            return (parsed ?? new QuotaPulseConfig()).Normalize();
        }
        catch
        {
            return new QuotaPulseConfig().Normalize();
        }
    }

    // Configuración editada -> normaliza cotas constitucionales y guarda atómicamente -> config.json actualizado
    public QuotaPulseConfig Save(QuotaPulseConfig config)
    {
        var normalized = config.Normalize();
        JsonStoreHelper.WriteJsonAtomic(_configFilePath, normalized, JsonStoreHelper.PrettyOptions);
        return normalized;
    }
}

public sealed class PulseStateStore
{
    private readonly string _stateFilePath;

    public PulseStateStore(string? dataDirectory = null)
    {
        var usingDefault = string.IsNullOrWhiteSpace(dataDirectory);
        var root = usingDefault ? QuotaPulsePaths.GetDefaultDataDirectory() : dataDirectory!;
        if (usingDefault)
        {
            QuotaPulsePaths.MigrateLegacyDataIfNeeded(root);
        }

        _stateFilePath = Path.Combine(root, "state.json");
    }

    public string StateFilePath => _stateFilePath;

    // Archivo state.json -> recupera estado residente migrando sin rupturas el formato v1.0.0 -> QuotaPulseState
    public QuotaPulseState Load()
    {
        if (!File.Exists(_stateFilePath))
        {
            var initial = new QuotaPulseState();
            return initial with
            {
                GeminiState = initial.GetEffectiveGeminiState(),
                ClaudeState = initial.GetEffectiveClaudeState(),
                CodexState = initial.GetEffectiveCodexState()
            };
        }

        try
        {
            var raw = File.ReadAllText(_stateFilePath);
            var parsed = JsonSerializer.Deserialize<QuotaPulseState>(raw, JsonStoreHelper.PrettyOptions) ?? new QuotaPulseState();
            return parsed with
            {
                GeminiState = parsed.GetEffectiveGeminiState(),
                ClaudeState = parsed.GetEffectiveClaudeState(),
                CodexState = parsed.GetEffectiveCodexState()
            };
        }
        catch
        {
            var fallback = new QuotaPulseState();
            return fallback with
            {
                GeminiState = fallback.GetEffectiveGeminiState(),
                ClaudeState = fallback.GetEffectiveClaudeState(),
                CodexState = fallback.GetEffectiveCodexState()
            };
        }
    }

    // Estado actualizado -> acota huérfanos a 50 y persiste ambos pools atómicamente -> state.json
    public void Save(QuotaPulseState state)
    {
        var boundedOrphans = state.OrphanConversationIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .TakeLast(QuotaPulseState.MaxOrphanIds)
            .ToList();

        var cleanState = state with
        {
            OrphanConversationIds = boundedOrphans,
            GeminiState = state.GetEffectiveGeminiState(),
            ClaudeState = state.GetEffectiveClaudeState(),
            CodexState = state.GetEffectiveCodexState()
        };
        JsonStoreHelper.WriteJsonAtomic(_stateFilePath, cleanState, JsonStoreHelper.PrettyOptions);
    }
}

public sealed class RotatedJsonlLedger
{
    private readonly string _ledgerPath;
    private readonly long _maxFileBytes;
    private readonly int _maxArchivedFiles;
    private readonly object _sync = new();

    public RotatedJsonlLedger(
        string? dataDirectory = null,
        long maxFileBytes = 1_048_576,
        int maxArchivedFiles = 4)
    {
        var root = string.IsNullOrWhiteSpace(dataDirectory) ? QuotaPulsePaths.GetDefaultDataDirectory() : dataDirectory;
        _ledgerPath = Path.Combine(root, "logs", "pulse-ledger.jsonl");
        _maxFileBytes = Math.Max(1024, maxFileBytes);
        _maxArchivedFiles = Math.Clamp(maxArchivedFiles, 1, 10);
    }

    public string LedgerPath => _ledgerPath;

    // Evento de pulso/escudo -> rota si supera cuota de bytes y agrega línea JSONL -> registro auditado acotado
    public void Append(PulseLedgerEntry entry)
    {
        lock (_sync)
        {
            var dir = Path.GetDirectoryName(_ledgerPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            RotateIfNeeded();
            var line = JsonSerializer.Serialize(entry, JsonStoreHelper.CompactOptions);
            File.AppendAllText(_ledgerPath, line + "\n", new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
    }

    // Solicitud de historial -> lee el archivo activo y retorna últimas entradas ordenadas de más nueva a más vieja
    public IReadOnlyList<PulseLedgerEntry> ReadRecent(int maxCount = 100)
    {
        lock (_sync)
        {
            if (!File.Exists(_ledgerPath))
            {
                return [];
            }

            var lines = File.ReadAllLines(_ledgerPath, Encoding.UTF8);
            var results = new List<PulseLedgerEntry>(Math.Min(lines.Length, maxCount));

            for (var i = lines.Length - 1; i >= 0 && results.Count < maxCount; i--)
            {
                var line = lines[i];
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                try
                {
                    var item = JsonSerializer.Deserialize<PulseLedgerEntry>(line, JsonStoreHelper.CompactOptions);
                    if (item is not null)
                    {
                        results.Add(item);
                    }
                }
                catch
                {
                    // Ignora una línea truncada sin romper la lectura del resto del ledger.
                }
            }

            return results;
        }
    }

    // Tamaño del ledger activo -> desplaza backups .1..N eliminando el excedente -> disco acotado <= 5MB
    private void RotateIfNeeded()
    {
        if (!File.Exists(_ledgerPath))
        {
            return;
        }

        var info = new FileInfo(_ledgerPath);
        if (info.Length < _maxFileBytes)
        {
            return;
        }

        for (var i = _maxArchivedFiles; i >= 1; i--)
        {
            var src = i == 1 ? _ledgerPath : $"{_ledgerPath}.{i - 1}";
            var dst = $"{_ledgerPath}.{i}";
            if (File.Exists(src))
            {
                File.Move(src, dst, overwrite: true);
            }
        }
    }
}
