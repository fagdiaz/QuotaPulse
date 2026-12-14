using AgyPulse.Core.Billing;
using AgyPulse.Core.Cli;
using AgyPulse.Core.Quota;
using AgyPulse.Core.Storage;

namespace AgyPulse.Core.Pulse;

public sealed record PulseEvaluationResult(
    PulseEngineStatus Status,
    string Message,
    bool PulseFired,
    DateTimeOffset EvaluatedAtUtc,
    DateTimeOffset NextCheckUtc,
    BillingGuardResult BillingResult,
    QuotaSnapshot? QuotaSnapshot,
    SprintWindowAssessment? SprintAssessment,
    double? MeasuredDeltaFraction,
    int? PulseTokens,
    string? CleanedConversationId,
    bool? CleanupSucceeded,
    int RemainingOrphans);

public sealed class OrphanConversationCleaner
{
    private static readonly TimeSpan CleanTimeout = TimeSpan.FromSeconds(20);
    private readonly IAgyCliRunner _cliRunner;

    public OrphanConversationCleaner(IAgyCliRunner cliRunner)
    {
        _cliRunner = cliRunner;
    }

    // ID recién creado -> ejecuta agy conversations clean -y <id> -> true si borró o lo encola si falla
    public async Task<(bool Cleaned, List<string> UpdatedOrphans)> CleanSingleAsync(
        string? conversationId,
        IEnumerable<string> existingOrphans,
        CancellationToken cancellationToken = default)
    {
        var orphans = existingOrphans
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (string.IsNullOrWhiteSpace(conversationId))
        {
            return (false, orphans);
        }

        var result = await _cliRunner.RunAsync(
            AgyCommandBuilder.BuildConversationCleanArgs(conversationId),
            CleanTimeout,
            cancellationToken).ConfigureAwait(false);

        if (result.Succeeded)
        {
            orphans.RemoveAll(id => string.Equals(id, conversationId, StringComparison.OrdinalIgnoreCase));
            return (true, orphans);
        }

        if (!orphans.Contains(conversationId, StringComparer.OrdinalIgnoreCase))
        {
            orphans.Add(conversationId);
        }

        if (orphans.Count > AgyPulseState.MaxOrphanIds)
        {
            orphans = orphans.TakeLast(AgyPulseState.MaxOrphanIds).ToList();
        }

        return (false, orphans);
    }

    // Cola de huérfanos pendientes -> reintenta limpieza sin consumir tokens -> devuelve remanentes
    public async Task<List<string>> SweepPendingAsync(
        IEnumerable<string> pendingOrphans,
        CancellationToken cancellationToken = default)
    {
        var remaining = new List<string>();
        foreach (var id in pendingOrphans.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var result = await _cliRunner.RunAsync(
                AgyCommandBuilder.BuildConversationCleanArgs(id),
                CleanTimeout,
                cancellationToken).ConfigureAwait(false);

            if (!result.Succeeded)
            {
                remaining.Add(id);
            }
        }

        return remaining.TakeLast(AgyPulseState.MaxOrphanIds).ToList();
    }
}

public sealed class PulseEngine
{
    private static readonly TimeSpan UsageTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan PassiveBackoff = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan MaxWaitPollInterval = TimeSpan.FromMinutes(30);

    private readonly IAgyCliRunner _cliRunner;
    private readonly BillingAndSubscriptionGuard _billingGuard;
    private readonly AppConfigStore _configStore;
    private readonly PulseStateStore _stateStore;
    private readonly RotatedJsonlLedger _ledger;
    private readonly OrphanConversationCleaner _cleaner;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _evalLock = new(1, 1);

    public PulseEngine(
        IAgyCliRunner cliRunner,
        BillingAndSubscriptionGuard billingGuard,
        AppConfigStore configStore,
        PulseStateStore stateStore,
        RotatedJsonlLedger ledger,
        TimeProvider? timeProvider = null)
    {
        _cliRunner = cliRunner;
        _billingGuard = billingGuard;
        _configStore = configStore;
        _stateStore = stateStore;
        _ledger = ledger;
        _cleaner = new OrphanConversationCleaner(cliRunner);
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    // Invocación programada o manual -> serializa evaluación con las 6 compuertas fail-closed -> PulseEvaluationResult
    public async Task<PulseEvaluationResult> EvaluateAsync(
        bool forceManualPulse = false,
        bool queryOnly = false,
        CancellationToken cancellationToken = default)
    {
        await _evalLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await EvaluateCoreAsync(forceManualPulse, queryOnly, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _evalLock.Release();
        }
    }

    // Solicitud del usuario -> pausa pulsos automáticos por N minutos y persiste estado -> AgyPulseState
    public async Task<AgyPulseState> PauseAsync(TimeSpan duration, CancellationToken cancellationToken = default)
    {
        await _evalLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var nowUtc = _timeProvider.GetUtcNow();
            var untilUtc = nowUtc + (duration <= TimeSpan.Zero ? TimeSpan.FromHours(1) : duration);
            var current = _stateStore.Load();
            var updated = current with
            {
                LastStatus = PulseEngineStatus.PausedManually,
                LastStatusMessage = $"Pausado manualmente hasta {untilUtc.ToLocalTime():HH:mm}.",
                PausedUntilUtc = untilUtc,
                NextScheduledCheckUtc = untilUtc
            };
            _stateStore.Save(updated);
            return updated;
        }
        finally
        {
            _evalLock.Release();
        }
    }

    // Solicitud del usuario -> levanta pausa manual y disyuntor para reanudar -> AgyPulseState
    public async Task<AgyPulseState> ResumeAsync(bool resetCircuitBreaker = true, CancellationToken cancellationToken = default)
    {
        await _evalLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var nowUtc = _timeProvider.GetUtcNow();
            var current = _stateStore.Load();
            var updated = current with
            {
                PausedUntilUtc = null,
                CircuitBreakerTripped = resetCircuitBreaker ? false : current.CircuitBreakerTripped,
                CircuitBreakerReason = resetCircuitBreaker ? null : current.CircuitBreakerReason,
                LastStatusMessage = "Reanudado por el usuario.",
                NextScheduledCheckUtc = nowUtc
            };
            _stateStore.Save(updated);
            return updated;
        }
        finally
        {
            _evalLock.Release();
        }
    }

    // Configuración y estado actual -> recorre candados de pago, cuota y horario antes de pulsar -> resultado final
    private async Task<PulseEvaluationResult> EvaluateCoreAsync(
        bool forceManualPulse,
        bool queryOnly,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var config = _configStore.Load();
        var state = _stateStore.Load();

        // Gate 1 & 2: Triple Candado local ANTES de cualquier interacción con tokens (incluso en modo manual)
        var localBilling = _billingGuard.EvaluateLocalBillingLock();
        if (!localBilling.IsAllowed)
        {
            var nextCheck = nowUtc + PassiveBackoff;
            return CommitOutcome(
                state,
                PulseEngineStatus.PausedBilling,
                localBilling.Summary,
                pulseFired: false,
                nowUtc,
                nextCheck,
                localBilling,
                state.LastQuotaSnapshot,
                null,
                null,
                null,
                null,
                null,
                state.OrphanConversationIds,
                eventType: "BILLING_BLOCKED");
        }

        // Gate 3: Lectura oficial agy usage --json (0 tokens) y verificación de suscripción activa
        var (snapshot, usageError) = await FetchUsageAsync(nowUtc, cancellationToken).ConfigureAwait(false);
        var fullBilling = _billingGuard.EvaluateWithQuota(snapshot, usageError);
        if (!fullBilling.IsAllowed)
        {
            var nextCheck = nowUtc + PassiveBackoff;
            return CommitOutcome(
                state,
                PulseEngineStatus.PausedSubscription,
                fullBilling.Summary,
                pulseFired: false,
                nowUtc,
                nextCheck,
                fullBilling,
                snapshot,
                null,
                null,
                null,
                null,
                null,
                state.OrphanConversationIds,
                eventType: "SUBSCRIPTION_BLOCKED");
        }

        var fiveHour = snapshot!.GeminiFiveHour!;
        var weekly = snapshot.GeminiWeekly!;
        var assessment = SprintWindowAdvisor.Assess(fiveHour, nowUtc, config.SweetSpotMinutesThreshold);

        // Higiene en segundo plano (0 tokens): barrer conversaciones huérfanas previas si existen
        var orphans = state.OrphanConversationIds.Count > 0
            ? await _cleaner.SweepPendingAsync(state.OrphanConversationIds, cancellationToken).ConfigureAwait(false)
            : state.OrphanConversationIds;

        // Modo solo lectura (UI / status): actualiza snapshot sin disparar pulso
        if (queryOnly)
        {
            var nextCheck = ComputeNextCheckFromWindow(fiveHour, config, nowUtc);
            var viewStatus = DeterminePassiveStatus(state, config, assessment, nowUtc);
            return CommitOutcome(
                state,
                viewStatus,
                assessment.Headline,
                pulseFired: false,
                nowUtc,
                nextCheck,
                fullBilling,
                snapshot,
                assessment,
                null,
                null,
                null,
                null,
                orphans,
                eventType: "USAGE_REFRESH",
                writeLedger: false);
        }

        // Disyuntor previo (bloquea automáticos hasta reconocimiento humano)
        if (!forceManualPulse && state.CircuitBreakerTripped)
        {
            return CommitOutcome(
                state,
                PulseEngineStatus.CircuitBreakerTripped,
                state.CircuitBreakerReason ?? "Disyuntor activo por consumo > 0.5%. Requiere reanudación manual.",
                pulseFired: false,
                nowUtc,
                nowUtc + PassiveBackoff,
                fullBilling,
                snapshot,
                assessment,
                null,
                null,
                null,
                null,
                orphans,
                eventType: "CIRCUIT_BREAKER_HOLD",
                writeLedger: false);
        }

        // Pausa manual temporal o autopulso apagado
        if (!forceManualPulse && state.PausedUntilUtc.HasValue && state.PausedUntilUtc.Value > nowUtc)
        {
            return CommitOutcome(
                state,
                PulseEngineStatus.PausedManually,
                $"Pausado manualmente hasta {state.PausedUntilUtc.Value.ToLocalTime():HH:mm}.",
                pulseFired: false,
                nowUtc,
                state.PausedUntilUtc.Value,
                fullBilling,
                snapshot,
                assessment,
                null,
                null,
                null,
                null,
                orphans,
                eventType: "MANUAL_PAUSE",
                writeLedger: false);
        }

        if (!forceManualPulse && !config.AutoPulseEnabled)
        {
            return CommitOutcome(
                state,
                PulseEngineStatus.PausedAutoDisabled,
                "Autopulso desactivado en configuración.",
                pulseFired: false,
                nowUtc,
                nowUtc + MaxWaitPollInterval,
                fullBilling,
                snapshot,
                assessment,
                null,
                null,
                null,
                null,
                orphans,
                eventType: "AUTO_DISABLED",
                writeLedger: false);
        }

        // No-op constitucional: si el reloj de 5h ya está corriendo, no pulsar
        if (!forceManualPulse && assessment.IsWindowTicking)
        {
            var nextCheck = ComputeNextCheckFromWindow(fiveHour, config, nowUtc);
            return CommitOutcome(
                state,
                PulseEngineStatus.WaitingForReset,
                assessment.Headline,
                pulseFired: false,
                nowUtc,
                nextCheck,
                fullBilling,
                snapshot,
                assessment,
                null,
                null,
                null,
                null,
                orphans,
                eventType: "WINDOW_ACTIVE_WAIT",
                writeLedger: false);
        }

        // Gate 4: Piso de reserva semanal
        if (weekly.RemainingFraction <= config.WeeklyReserveFloor)
        {
            var weeklyNext = weekly.ResetTimeUtc.HasValue && weekly.ResetTimeUtc.Value > nowUtc
                ? MinDateTime(weekly.ResetTimeUtc.Value.AddSeconds(config.GraceBufferSeconds), nowUtc + MaxWaitPollInterval)
                : nowUtc + PassiveBackoff;
            return CommitOutcome(
                state,
                PulseEngineStatus.PausedWeeklyFloor,
                $"Pausado por piso de reserva semanal ({weekly.RemainingFraction:P1} <= {config.WeeklyReserveFloor:P0}).",
                pulseFired: false,
                nowUtc,
                weeklyNext,
                fullBilling,
                snapshot,
                assessment,
                null,
                null,
                null,
                null,
                orphans,
                eventType: "WEEKLY_FLOOR_PAUSE");
        }

        // Gate 5: Franja horaria activa opcional (Smart Schedule vs 24/7)
        if (!forceManualPulse && config.UseActiveSchedule && !IsWithinLocalSchedule(nowUtc, config))
        {
            return CommitOutcome(
                state,
                PulseEngineStatus.PausedSchedule,
                $"Fuera de franja activa ({config.ActiveStartHourLocal:D2}:00–{config.ActiveEndHourLocal:D2}:00).",
                pulseFired: false,
                nowUtc,
                nowUtc + TimeSpan.FromMinutes(15),
                fullBilling,
                snapshot,
                assessment,
                null,
                null,
                null,
                null,
                orphans,
                eventType: "SCHEDULE_PAUSE",
                writeLedger: false);
        }

        // Gate 6: Disparar micro-pulso con candado motor --settings {"useG1Credits":false}
        var beforeFraction = fiveHour.RemainingFraction;
        var pulseArgs = AgyCommandBuilder.BuildMinimalPulseArgs(config.PulseModelId, config.PulseTimeoutSeconds);
        var pulseCli = await _cliRunner.RunAsync(
            pulseArgs,
            TimeSpan.FromSeconds(config.PulseTimeoutSeconds + 15),
            cancellationToken).ConfigureAwait(false);

        if (!pulseCli.Succeeded)
        {
            var errDetail = pulseCli.TimedOut ? "Timeout ejecutando pulso CLI." : $"Fallo pulso CLI (exit {pulseCli.ExitCode}).";
            return CommitOutcome(
                state,
                PulseEngineStatus.PulseFailed,
                errDetail,
                pulseFired: true,
                nowUtc,
                nowUtc + PassiveBackoff,
                fullBilling,
                snapshot,
                assessment,
                null,
                null,
                null,
                null,
                orphans,
                eventType: "PULSE_FAILED");
        }

        var pulseParsed = AgyUsageParser.ParsePulseOutput(pulseCli.StandardOutput);
        var (cleaned, updatedOrphans) = await _cleaner.CleanSingleAsync(
            pulseParsed.ConversationId,
            orphans,
            cancellationToken).ConfigureAwait(false);

        if (!pulseParsed.Success)
        {
            return CommitOutcome(
                state,
                PulseEngineStatus.PulseFailed,
                pulseParsed.ErrorMessage ?? "El pulso CLI devolvió estado JSON no exitoso.",
                pulseFired: true,
                _timeProvider.GetUtcNow(),
                _timeProvider.GetUtcNow() + PassiveBackoff,
                fullBilling,
                snapshot,
                assessment,
                null,
                pulseParsed.TotalTokens,
                pulseParsed.ConversationId,
                cleaned,
                updatedOrphans,
                eventType: "PULSE_INVALID_OUTPUT",
                beforeFractionOverride: beforeFraction);
        }

        // Re-leer agy usage --json para medir delta real y obtener nuevo reset_time (fail-closed si falla)
        var afterUtc = _timeProvider.GetUtcNow();
        var (afterSnapshot, afterUsageErr) = await FetchUsageAsync(afterUtc, cancellationToken).ConfigureAwait(false);
        if (afterSnapshot?.GeminiFiveHour is null)
        {
            var errMsg = $"Pulso ejecutado, pero falló la medición post-pulso (fail-closed): {afterUsageErr ?? "sin bucket gemini-5h"}.";
            return CommitOutcome(
                state with { LastPulseUtc = afterUtc },
                PulseEngineStatus.PulseFailed,
                errMsg,
                pulseFired: true,
                afterUtc,
                afterUtc + PassiveBackoff,
                fullBilling,
                snapshot,
                assessment,
                null,
                pulseParsed.TotalTokens,
                pulseParsed.ConversationId,
                cleaned,
                updatedOrphans,
                eventType: "POST_PULSE_VERIFY_FAILED",
                beforeFractionOverride: beforeFraction);
        }

        var finalSnapshot = afterSnapshot;
        var afterFiveHour = finalSnapshot.GeminiFiveHour;
        var delta = Math.Max(0.0, beforeFraction - afterFiveHour.RemainingFraction);
        var afterAssessment = SprintWindowAdvisor.Assess(afterFiveHour, afterUtc, config.SweetSpotMinutesThreshold);

        if (delta > config.MaxAllowedDeltaFraction)
        {
            var reason = $"Disyuntor activado: el pulso consumió {delta:P2} (> tope {config.MaxAllowedDeltaFraction:P2}).";
            var trippedState = state with
            {
                CircuitBreakerTripped = true,
                CircuitBreakerReason = reason,
                LastPulseUtc = afterUtc
            };
            return CommitOutcome(
                trippedState,
                PulseEngineStatus.CircuitBreakerTripped,
                reason,
                pulseFired: true,
                afterUtc,
                afterUtc + PassiveBackoff,
                fullBilling,
                finalSnapshot,
                afterAssessment,
                delta,
                pulseParsed.TotalTokens,
                pulseParsed.ConversationId,
                cleaned,
                updatedOrphans,
                eventType: "CIRCUIT_BREAKER_TRIPPED",
                beforeFractionOverride: beforeFraction);
        }

        var nextSchedule = ComputeNextCheckFromWindow(afterFiveHour, config, afterUtc);
        var successMsg = $"Pulso completado ({delta:P2}, {pulseParsed.TotalTokens} tokens). {afterAssessment.Headline}";
        var pulsedState = state with { LastPulseUtc = afterUtc, CircuitBreakerTripped = false, CircuitBreakerReason = null };

        return CommitOutcome(
            pulsedState,
            PulseEngineStatus.PulsedSuccessfully,
            successMsg,
            pulseFired: true,
            afterUtc,
            nextSchedule,
            fullBilling,
            finalSnapshot,
            afterAssessment,
            delta,
            pulseParsed.TotalTokens,
            pulseParsed.ConversationId,
            cleaned,
            updatedOrphans,
            eventType: "PULSE_SUCCEEDED",
            beforeFractionOverride: beforeFraction);
    }

    // Invocación agy usage --json -> parsea snapshot de cuota con 0 tokens -> tupla resultado/error
    private async Task<(QuotaSnapshot? Snapshot, string? Error)> FetchUsageAsync(
        DateTimeOffset nowUtc,
        CancellationToken cancellationToken)
    {
        var cliResult = await _cliRunner.RunAsync(
            AgyCommandBuilder.BuildUsageJsonArgs(),
            UsageTimeout,
            cancellationToken).ConfigureAwait(false);

        if (!cliResult.Succeeded)
        {
            var msg = cliResult.TimedOut
                ? "Timeout al consultar 'agy usage --json'."
                : $"Error al ejecutar 'agy usage --json' (exit {cliResult.ExitCode}).";
            return (null, msg);
        }

        var parsed = AgyUsageParser.ParseUsageJson(cliResult.StandardOutput, nowUtc);
        return parsed.Success ? (parsed.Snapshot, null) : (null, parsed.ErrorMessage);
    }

    // Resultado de evaluación -> persiste state.json y agrega línea JSONL si aplica -> PulseEvaluationResult
    private PulseEvaluationResult CommitOutcome(
        AgyPulseState baseState,
        PulseEngineStatus status,
        string message,
        bool pulseFired,
        DateTimeOffset evaluatedAtUtc,
        DateTimeOffset nextCheckUtc,
        BillingGuardResult billingResult,
        QuotaSnapshot? snapshot,
        SprintWindowAssessment? assessment,
        double? deltaFraction,
        int? pulseTokens,
        string? cleanedConversationId,
        bool? cleanupSucceeded,
        List<string> orphans,
        string eventType,
        bool writeLedger = true,
        double? beforeFractionOverride = null)
    {
        var updatedState = baseState with
        {
            LastStatus = status,
            LastStatusMessage = message,
            LastEvaluationUtc = evaluatedAtUtc,
            NextScheduledCheckUtc = nextCheckUtc,
            LastBillingBlockReason = billingResult.Reason,
            LastBillingSummary = billingResult.Summary,
            LastQuotaSnapshot = snapshot ?? baseState.LastQuotaSnapshot,
            OrphanConversationIds = orphans
        };
        _stateStore.Save(updatedState);

        if (writeLedger)
        {
            var fiveHourAfter = snapshot?.GeminiFiveHour?.RemainingFraction;
            var entry = new PulseLedgerEntry(
                evaluatedAtUtc,
                eventType,
                status,
                message,
                billingResult.Reason,
                beforeFractionOverride ?? fiveHourAfter,
                fiveHourAfter,
                deltaFraction,
                snapshot?.GeminiWeekly?.RemainingFraction,
                pulseTokens,
                snapshot?.GeminiFiveHour?.ResetTimeUtc,
                cleanedConversationId,
                cleanupSucceeded);
            _ledger.Append(entry);
        }

        return new PulseEvaluationResult(
            status,
            message,
            pulseFired,
            evaluatedAtUtc,
            nextCheckUtc,
            billingResult,
            snapshot,
            assessment,
            deltaFraction,
            pulseTokens,
            cleanedConversationId,
            cleanupSucceeded,
            orphans.Count);
    }

    // Bucket 5h y buffer -> calcula próxima evaluación sin polling innecesario -> DateTimeOffset UTC
    private static DateTimeOffset ComputeNextCheckFromWindow(
        QuotaBucket fiveHour,
        AgyPulseConfig config,
        DateTimeOffset nowUtc)
    {
        if (fiveHour.ResetTimeUtc.HasValue && fiveHour.ResetTimeUtc.Value > nowUtc)
        {
            return fiveHour.ResetTimeUtc.Value.AddSeconds(config.GraceBufferSeconds);
        }

        return nowUtc + TimeSpan.FromMinutes(5);
    }

    // Estado guardado y modo solo lectura -> determina estado informativo visible en UI -> PulseEngineStatus
    private static PulseEngineStatus DeterminePassiveStatus(
        AgyPulseState state,
        AgyPulseConfig config,
        SprintWindowAssessment assessment,
        DateTimeOffset nowUtc)
    {
        if (state.CircuitBreakerTripped)
        {
            return PulseEngineStatus.CircuitBreakerTripped;
        }

        if (state.PausedUntilUtc.HasValue && state.PausedUntilUtc.Value > nowUtc)
        {
            return PulseEngineStatus.PausedManually;
        }

        if (!config.AutoPulseEnabled)
        {
            return PulseEngineStatus.PausedAutoDisabled;
        }

        return assessment.IsWindowTicking ? PulseEngineStatus.WaitingForReset : state.LastStatus;
    }

    // Hora local actual y configuración -> evalúa franja horaria (incluso cruce de medianoche) -> booleano
    public static bool IsWithinLocalSchedule(DateTimeOffset nowUtc, AgyPulseConfig config)
    {
        var localHour = nowUtc.ToLocalTime().Hour;
        var start = config.ActiveStartHourLocal;
        var end = config.ActiveEndHourLocal;
        if (start == end)
        {
            return true;
        }

        return start < end
            ? localHour >= start && localHour < end
            : localHour >= start || localHour < end;
    }

    private static DateTimeOffset MinDateTime(DateTimeOffset a, DateTimeOffset b) => a <= b ? a : b;
}
