using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AgyPulse.Core.Billing;
using AgyPulse.Core.Quota;

namespace AgyPulse.Core.Storage;

public sealed record AgyPulseConfig
{
    public const double HardMinWeeklyReserveFloor = 0.05;
    public const double HardMaxDeltaFraction = 0.005;

    public bool AutoPulseEnabled { get; init; } = true;
    public double WeeklyReserveFloor { get; init; } = 0.15;
    public double MaxAllowedDeltaFraction { get; init; } = 0.005;
    public int GraceBufferSeconds { get; init; } = 35;
    public string PulseModelId { get; init; } = Cli.AgyCommandBuilder.DefaultPulseModel;
    public int PulseTimeoutSeconds { get; init; } = 45;
    public bool UseActiveSchedule { get; init; } = false;
    public int ActiveStartHourLocal { get; init; } = 7;
    public int ActiveEndHourLocal { get; init; } = 23;
    public bool NotificationsEnabled { get; init; } = true;
    public int SweetSpotMinutesThreshold { get; init; } = 90;
    public List<string> WorkspaceRoots { get; init; } = [@"F:\08 - Desarrollo", @"F:\React"];

    // Configuración recibida -> aplica límites constitucionales inmutables -> copia sanitizada segura
    public AgyPulseConfig Normalize() => this with
    {
        WeeklyReserveFloor = Math.Clamp(WeeklyReserveFloor, HardMinWeeklyReserveFloor, 0.90),
        MaxAllowedDeltaFraction = Math.Clamp(MaxAllowedDeltaFraction, 0.0005, HardMaxDeltaFraction),
        GraceBufferSeconds = Math.Clamp(GraceBufferSeconds, 10, 300),
        PulseTimeoutSeconds = Math.Clamp(PulseTimeoutSeconds, 10, 120),
        ActiveStartHourLocal = Math.Clamp(ActiveStartHourLocal, 0, 23),
        ActiveEndHourLocal = Math.Clamp(ActiveEndHourLocal, 0, 23),
        SweetSpotMinutesThreshold = Math.Clamp(SweetSpotMinutesThreshold, 15, 240),
        PulseModelId = string.IsNullOrWhiteSpace(PulseModelId) ? Cli.AgyCommandBuilder.DefaultPulseModel : PulseModelId.Trim()
    };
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

public sealed record AgyPulseState
{
    public const int MaxOrphanIds = 50;

    public PulseEngineStatus LastStatus { get; init; } = PulseEngineStatus.Unknown;
    public string LastStatusMessage { get; init; } = "Inicializando motor de pulso.";
    public DateTimeOffset? LastEvaluationUtc { get; init; }
    public DateTimeOffset? LastPulseUtc { get; init; }
    public DateTimeOffset? NextScheduledCheckUtc { get; init; }
    public DateTimeOffset? PausedUntilUtc { get; init; }
    public bool CircuitBreakerTripped { get; init; }
    public string? CircuitBreakerReason { get; init; }
    public BillingBlockReason LastBillingBlockReason { get; init; } = BillingBlockReason.None;
    public string LastBillingSummary { get; init; } = string.Empty;
    public QuotaSnapshot? LastQuotaSnapshot { get; init; }
    public List<string> OrphanConversationIds { get; init; } = [];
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
    bool? CleanupSucceeded);

public static class AgyPulsePaths
{
    // Perfil local de Windows -> resuelve carpeta acotada %LOCALAPPDATA%\AgyPulse -> ruta absoluta
    public static string GetDefaultDataDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgyPulse");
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
        var root = string.IsNullOrWhiteSpace(dataDirectory) ? AgyPulsePaths.GetDefaultDataDirectory() : dataDirectory;
        _configFilePath = Path.Combine(root, "config.json");
    }

    public string ConfigFilePath => _configFilePath;

    // Archivo config.json -> carga preferencias locales o retorna valores seguros por defecto -> AgyPulseConfig
    public AgyPulseConfig Load()
    {
        if (!File.Exists(_configFilePath))
        {
            return new AgyPulseConfig().Normalize();
        }

        try
        {
            var raw = File.ReadAllText(_configFilePath);
            var parsed = JsonSerializer.Deserialize<AgyPulseConfig>(raw, JsonStoreHelper.PrettyOptions);
            return (parsed ?? new AgyPulseConfig()).Normalize();
        }
        catch
        {
            return new AgyPulseConfig().Normalize();
        }
    }

    // Configuración editada -> normaliza cotas constitucionales y guarda atómicamente -> config.json actualizado
    public AgyPulseConfig Save(AgyPulseConfig config)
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
        var root = string.IsNullOrWhiteSpace(dataDirectory) ? AgyPulsePaths.GetDefaultDataDirectory() : dataDirectory;
        _stateFilePath = Path.Combine(root, "state.json");
    }

    public string StateFilePath => _stateFilePath;

    // Archivo state.json -> recupera estado residente y cola acotada de huérfanos -> AgyPulseState
    public AgyPulseState Load()
    {
        if (!File.Exists(_stateFilePath))
        {
            return new AgyPulseState();
        }

        try
        {
            var raw = File.ReadAllText(_stateFilePath);
            return JsonSerializer.Deserialize<AgyPulseState>(raw, JsonStoreHelper.PrettyOptions) ?? new AgyPulseState();
        }
        catch
        {
            return new AgyPulseState();
        }
    }

    // Estado actualizado -> acota huérfanos a 50 y persiste atómicamente -> state.json
    public void Save(AgyPulseState state)
    {
        var boundedOrphans = state.OrphanConversationIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .TakeLast(AgyPulseState.MaxOrphanIds)
            .ToList();

        var cleanState = state with { OrphanConversationIds = boundedOrphans };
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
        var root = string.IsNullOrWhiteSpace(dataDirectory) ? AgyPulsePaths.GetDefaultDataDirectory() : dataDirectory;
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
