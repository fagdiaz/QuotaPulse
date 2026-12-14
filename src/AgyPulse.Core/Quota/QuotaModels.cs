using System.Globalization;
using System.Text.Json;

namespace AgyPulse.Core.Quota;

public sealed record QuotaBucket(
    string Id,
    string Name,
    string Window,
    double RemainingFraction,
    DateTimeOffset? ResetTimeUtc,
    bool Disabled,
    string Description)
{
    public double RemainingPercent => Math.Clamp(RemainingFraction, 0.0, 1.0) * 100.0;
}

public sealed record QuotaGroup(
    string Name,
    string Description,
    IReadOnlyList<QuotaBucket> Buckets);

public sealed record QuotaSnapshot(
    DateTimeOffset CapturedAtUtc,
    string Status,
    IReadOnlyList<QuotaGroup> Groups)
{
    // ID de bucket -> busca coincidencia exacta en todos los grupos -> QuotaBucket o null
    public QuotaBucket? FindBucket(string bucketId)
    {
        foreach (var group in Groups)
        {
            foreach (var bucket in group.Buckets)
            {
                if (string.Equals(bucket.Id, bucketId, StringComparison.OrdinalIgnoreCase))
                {
                    return bucket;
                }
            }
        }

        return null;
    }

    public QuotaBucket? GeminiFiveHour => FindBucket("gemini-5h");
    public QuotaBucket? GeminiWeekly => FindBucket("gemini-weekly");
    public QuotaBucket? ThirdPartyFiveHour => FindBucket("3p-5h");
    public QuotaBucket? ThirdPartyWeekly => FindBucket("3p-weekly");
}

public sealed record UsageParseResult(bool Success, QuotaSnapshot? Snapshot, string? ErrorMessage);

public sealed record PulseOutputParseResult(
    bool Success,
    string Status,
    string? ConversationId,
    int TotalTokens,
    string? ErrorMessage);

public sealed record SprintWindowAssessment(
    bool IsWindowTicking,
    bool IsWindowIdle,
    bool IsSweetSpot,
    bool IsCheckpointWarning,
    TimeSpan? TimeUntilReset,
    string Headline);

public static class AgyUsageParser
{
    // Salida JSON de agy usage --json -> extrae grupos, fracciones y reset_time UTC -> UsageParseResult
    public static UsageParseResult ParseUsageJson(string rawJson, DateTimeOffset capturedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return new UsageParseResult(false, null, "La salida de 'agy usage --json' está vacía.");
        }

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            var status = root.TryGetProperty("status", out var statusEl) ? statusEl.GetString() ?? string.Empty : string.Empty;

            if (!root.TryGetProperty("command", out var cmdEl) ||
                !cmdEl.TryGetProperty("data", out var dataEl) ||
                !dataEl.TryGetProperty("groups", out var groupsEl) ||
                groupsEl.ValueKind != JsonValueKind.Array)
            {
                return new UsageParseResult(false, null, "El JSON de 'agy usage' no contiene command.data.groups.");
            }

            var groups = new List<QuotaGroup>();
            foreach (var groupEl in groupsEl.EnumerateArray())
            {
                var groupName = GetString(groupEl, "name");
                var groupDesc = GetString(groupEl, "description");
                var buckets = new List<QuotaBucket>();

                if (groupEl.TryGetProperty("buckets", out var bucketsEl) && bucketsEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var bucketEl in bucketsEl.EnumerateArray())
                    {
                        var id = GetString(bucketEl, "id");
                        var name = GetString(bucketEl, "name");
                        var window = GetString(bucketEl, "window");
                        var desc = GetString(bucketEl, "description");
                        var disabled = bucketEl.TryGetProperty("disabled", out var disEl) && disEl.ValueKind == JsonValueKind.True;
                        var remaining = bucketEl.TryGetProperty("remaining_fraction", out var remEl) && remEl.TryGetDouble(out var remVal)
                            ? Math.Clamp(remVal, 0.0, 1.0)
                            : 0.0;

                        DateTimeOffset? resetUtc = null;
                        var resetRaw = GetString(bucketEl, "reset_time");
                        if (!string.IsNullOrWhiteSpace(resetRaw) &&
                            DateTimeOffset.TryParse(resetRaw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var parsedReset))
                        {
                            resetUtc = parsedReset;
                        }

                        buckets.Add(new QuotaBucket(id, name, window, remaining, resetUtc, disabled, desc));
                    }
                }

                groups.Add(new QuotaGroup(groupName, groupDesc, buckets));
            }

            return new UsageParseResult(true, new QuotaSnapshot(capturedAtUtc, status, groups), null);
        }
        catch (JsonException ex)
        {
            return new UsageParseResult(false, null, $"JSON inválido de 'agy usage': {ex.Message}");
        }
    }

    // Salida JSON de agy --print -> extrae conversation_id, status y total_tokens -> PulseOutputParseResult
    public static PulseOutputParseResult ParsePulseOutput(string rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return new PulseOutputParseResult(false, string.Empty, null, 0, "Salida vacía del pulso CLI.");
        }

        try
        {
            using var doc = JsonDocument.Parse(rawJson);
            var root = doc.RootElement;
            var status = GetString(root, "status");
            var convId = GetString(root, "conversation_id");
            var totalTokens = 0;

            if (root.TryGetProperty("usage", out var usageEl) &&
                usageEl.TryGetProperty("total_tokens", out var tokEl) &&
                tokEl.TryGetInt32(out var parsedTokens))
            {
                totalTokens = Math.Max(0, parsedTokens);
            }

            var ok = string.Equals(status, "SUCCESS", StringComparison.OrdinalIgnoreCase);
            return new PulseOutputParseResult(
                ok,
                status,
                string.IsNullOrWhiteSpace(convId) ? null : convId,
                totalTokens,
                ok ? null : $"Estado no exitoso del pulso: '{status}'.");
        }
        catch (JsonException ex)
        {
            return new PulseOutputParseResult(false, string.Empty, null, 0, $"JSON inválido del pulso: {ex.Message}");
        }
    }

    private static string GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String
            ? prop.GetString() ?? string.Empty
            : string.Empty;
}

public static class SprintWindowAdvisor
{
    public const double IdleFractionThreshold = 0.9999;
    public const double CheckpointWarningThreshold = 0.10;

    // Bucket 5h y hora UTC -> clasifica ventana activa, ociosa, dulce o alerta <=10% -> SprintWindowAssessment
    public static SprintWindowAssessment Assess(
        QuotaBucket? fiveHourBucket,
        DateTimeOffset nowUtc,
        int sweetSpotMinutesThreshold = 90)
    {
        if (fiveHourBucket is null || fiveHourBucket.Disabled)
        {
            return new SprintWindowAssessment(false, false, false, false, null, "Ventana de 5h deshabilitada o no disponible.");
        }

        var remaining = fiveHourBucket.RemainingFraction;
        var hasFutureReset = fiveHourBucket.ResetTimeUtc.HasValue && fiveHourBucket.ResetTimeUtc.Value > nowUtc;
        var timeUntilReset = hasFutureReset ? fiveHourBucket.ResetTimeUtc!.Value - nowUtc : (TimeSpan?)null;

        var isTicking = remaining < IdleFractionThreshold && hasFutureReset;
        var isIdle = !isTicking && (remaining >= IdleFractionThreshold || !hasFutureReset);
        var isSweetSpot = isTicking && remaining >= 0.90 && timeUntilReset!.Value <= TimeSpan.FromMinutes(Math.Clamp(sweetSpotMinutesThreshold, 15, 240));
        var isCheckpoint = remaining <= CheckpointWarningThreshold;

        string headline;
        if (isCheckpoint)
        {
            headline = $"Cuota 5h crítica ({remaining:P1}): guardar checkpoint en prompt.txt.";
        }
        else if (isSweetSpot)
        {
            headline = $"Ventana dulce: {remaining:P1} disponible y reinicia en {FormatDuration(timeUntilReset!.Value)}.";
        }
        else if (isTicking)
        {
            headline = $"Reloj activo ({remaining:P1}): reinicia en {FormatDuration(timeUntilReset!.Value)}.";
        }
        else
        {
            headline = "Ventana en reposo (100%): lista para iniciar reloj de 5h.";
        }

        return new SprintWindowAssessment(isTicking, isIdle, isSweetSpot, isCheckpoint, timeUntilReset, headline);
    }

    // Duración positiva -> formatea horas y minutos legibles -> texto breve para bandeja y HUD
    public static string FormatDuration(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
        {
            return "0m";
        }

        var totalHours = (int)duration.TotalHours;
        return totalHours > 0 ? $"{totalHours}h {duration.Minutes:D2}m" : $"{duration.Minutes}m {duration.Seconds:D2}s";
    }
}
