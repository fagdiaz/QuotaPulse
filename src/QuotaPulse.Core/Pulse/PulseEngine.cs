using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;

namespace QuotaPulse.Core.Pulse;

public sealed record PoolStepResult(
    PoolTarget Pool,
    PulseEngineStatus Status,
    string Message,
    bool PulseFired,
    DateTimeOffset NextCheckUtc,
    PoolRuntimeState UpdatedPoolState,
    SprintWindowAssessment? Assessment,
    double? MeasuredDeltaFraction,
    int? PulseTokens,
    string? CleanedConversationId,
    bool? CleanupSucceeded,
    QuotaSnapshot LatestSnapshot);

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
    int RemainingOrphans,
    PoolRuntimeState? GeminiState = null,
    PoolRuntimeState? ClaudeState = null,
    PoolRuntimeState? CodexState = null,
    CodexBillingGuardResult? CodexBillingResult = null);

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

        if (orphans.Count > QuotaPulseState.MaxOrphanIds)
        {
            orphans = orphans.TakeLast(QuotaPulseState.MaxOrphanIds).ToList();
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

        return remaining.TakeLast(QuotaPulseState.MaxOrphanIds).ToList();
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
    private readonly ICodexCliRunner? _codexRunner;
    private readonly CodexBillingGuard? _codexBillingGuard;
    private readonly SemaphoreSlim _evalLock = new(1, 1);

    public PulseEngine(
        IAgyCliRunner cliRunner,
        BillingAndSubscriptionGuard billingGuard,
        AppConfigStore configStore,
        PulseStateStore stateStore,
        RotatedJsonlLedger ledger,
        TimeProvider? timeProvider = null,
        ICodexCliRunner? codexRunner = null,
        CodexBillingGuard? codexBillingGuard = null)
    {
        _cliRunner = cliRunner;
        _billingGuard = billingGuard;
        _configStore = configStore;
        _stateStore = stateStore;
        _ledger = ledger;
        _cleaner = new OrphanConversationCleaner(cliRunner);
        _timeProvider = timeProvider ?? TimeProvider.System;
        _codexRunner = codexRunner;
        _codexBillingGuard = codexBillingGuard;
    }

    // Invocación programada o manual -> serializa evaluación multi-proveedor con candados fail-closed -> resultado
    public async Task<PulseEvaluationResult> EvaluateAsync(
        bool forceManualPulse = false,
        bool queryOnly = false,
        CancellationToken cancellationToken = default,
        PoolTarget target = PoolTarget.All)
    {
        await _evalLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await EvaluateCoreAsync(forceManualPulse, queryOnly, target, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _evalLock.Release();
        }
    }

    // Solicitud del usuario -> pausa el pool indicado (o todos) por N minutos y persiste -> QuotaPulseState
    public async Task<QuotaPulseState> PauseAsync(
        TimeSpan duration,
        CancellationToken cancellationToken = default,
        PoolTarget target = PoolTarget.All)
    {
        await _evalLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var nowUtc = _timeProvider.GetUtcNow();
            var untilUtc = nowUtc + (duration <= TimeSpan.Zero ? TimeSpan.FromHours(1) : duration);
            var msg = $"Pausado manualmente hasta {untilUtc.ToLocalTime():HH:mm}.";
            var current = _stateStore.Load();

            var gState = current.GetEffectiveGeminiState();
            var cState = current.GetEffectiveClaudeState();
            var xState = current.GetEffectiveCodexState();

            if (target is PoolTarget.Gemini or PoolTarget.All)
            {
                gState = gState with { LastStatus = PulseEngineStatus.PausedManually, LastStatusMessage = msg, PausedUntilUtc = untilUtc, NextScheduledCheckUtc = untilUtc };
            }

            if (target is PoolTarget.Claude or PoolTarget.All)
            {
                cState = cState with { LastStatus = PulseEngineStatus.PausedManually, LastStatusMessage = msg, PausedUntilUtc = untilUtc, NextScheduledCheckUtc = untilUtc };
            }

            if (target is PoolTarget.Codex or PoolTarget.All)
            {
                xState = xState with { LastStatus = PulseEngineStatus.PausedManually, LastStatusMessage = msg, PausedUntilUtc = untilUtc, NextScheduledCheckUtc = untilUtc };
            }

            var updated = current with
            {
                LastStatus = target == PoolTarget.All ? PulseEngineStatus.PausedManually : current.LastStatus,
                LastStatusMessage = msg,
                PausedUntilUtc = target == PoolTarget.All ? untilUtc : current.PausedUntilUtc,
                NextScheduledCheckUtc = untilUtc,
                GeminiState = gState,
                ClaudeState = cState,
                CodexState = xState
            };
            _stateStore.Save(updated);
            return updated;
        }
        finally
        {
            _evalLock.Release();
        }
    }

    // Solicitud del usuario -> levanta pausa manual y disyuntor en el pool indicado -> QuotaPulseState
    public async Task<QuotaPulseState> ResumeAsync(
        bool resetCircuitBreaker = true,
        CancellationToken cancellationToken = default,
        PoolTarget target = PoolTarget.All)
    {
        await _evalLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var nowUtc = _timeProvider.GetUtcNow();
            var current = _stateStore.Load();
            var gState = current.GetEffectiveGeminiState();
            var cState = current.GetEffectiveClaudeState();
            var xState = current.GetEffectiveCodexState();

            if (target is PoolTarget.Gemini or PoolTarget.All)
            {
                gState = gState with
                {
                    PausedUntilUtc = null,
                    CircuitBreakerTripped = resetCircuitBreaker ? false : gState.CircuitBreakerTripped,
                    CircuitBreakerReason = resetCircuitBreaker ? null : gState.CircuitBreakerReason,
                    LastStatusMessage = "Reanudado por el usuario.",
                    NextScheduledCheckUtc = nowUtc
                };
            }

            if (target is PoolTarget.Claude or PoolTarget.All)
            {
                cState = cState with
                {
                    PausedUntilUtc = null,
                    CircuitBreakerTripped = resetCircuitBreaker ? false : cState.CircuitBreakerTripped,
                    CircuitBreakerReason = resetCircuitBreaker ? null : cState.CircuitBreakerReason,
                    LastStatusMessage = "Reanudado por el usuario.",
                    NextScheduledCheckUtc = nowUtc
                };
            }

            if (target is PoolTarget.Codex or PoolTarget.All)
            {
                xState = xState with
                {
                    PausedUntilUtc = null,
                    CircuitBreakerTripped = resetCircuitBreaker ? false : xState.CircuitBreakerTripped,
                    CircuitBreakerReason = resetCircuitBreaker ? null : xState.CircuitBreakerReason,
                    LastStatusMessage = "Reanudado por el usuario.",
                    NextScheduledCheckUtc = nowUtc
                };
            }

            var updated = current with
            {
                PausedUntilUtc = target == PoolTarget.All ? null : current.PausedUntilUtc,
                CircuitBreakerTripped = gState.CircuitBreakerTripped || cState.CircuitBreakerTripped || xState.CircuitBreakerTripped,
                CircuitBreakerReason = gState.CircuitBreakerReason ?? cState.CircuitBreakerReason ?? xState.CircuitBreakerReason,
                LastStatusMessage = "Reanudado por el usuario.",
                NextScheduledCheckUtc = nowUtc,
                GeminiState = gState,
                ClaudeState = cState,
                CodexState = xState
            };
            _stateStore.Save(updated);
            return updated;
        }
        finally
        {
            _evalLock.Release();
        }
    }

    // Evaluación multi-proveedor aislada -> ejecuta Antigravity (Gemini+Claude) y Codex (ChatGPT Plus) sin contención
    private async Task<PulseEvaluationResult> EvaluateCoreAsync(
        bool forceManualPulse,
        bool queryOnly,
        PoolTarget target,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var config = _configStore.Load();
        var state = _stateStore.Load();
        var geminiState = state.GetEffectiveGeminiState();
        var claudeState = state.GetEffectiveClaudeState();
        var codexState = state.GetEffectiveCodexState();
        var orphans = new List<string>(state.OrphanConversationIds);

        var runAntigravity = target is PoolTarget.Gemini or PoolTarget.Claude or PoolTarget.All;
        var runCodex = (target is PoolTarget.Codex or PoolTarget.All) &&
                       _codexRunner is not null &&
                       _codexBillingGuard is not null;

        BillingGuardResult agyBilling = _billingGuard.EvaluateLocalBillingLock();
        QuotaSnapshot? agySnapshot = null;
        PoolStepResult? geminiResult = null;
        PoolStepResult? claudeResult = null;

        if (runAntigravity)
        {
            if (!agyBilling.IsAllowed)
            {
                var nextCheck = nowUtc + PassiveBackoff;
                geminiState = geminiState with { LastStatus = PulseEngineStatus.PausedBilling, LastStatusMessage = agyBilling.Summary, NextScheduledCheckUtc = nextCheck };
                claudeState = claudeState with { LastStatus = PulseEngineStatus.PausedBilling, LastStatusMessage = agyBilling.Summary, NextScheduledCheckUtc = nextCheck };
                geminiResult = new PoolStepResult(PoolTarget.Gemini, PulseEngineStatus.PausedBilling, agyBilling.Summary, false, nextCheck, geminiState, null, null, null, null, null, state.LastQuotaSnapshot ?? new QuotaSnapshot(nowUtc, "BLOCKED", []));
                claudeResult = new PoolStepResult(PoolTarget.Claude, PulseEngineStatus.PausedBilling, agyBilling.Summary, false, nextCheck, claudeState, null, null, null, null, null, geminiResult.LatestSnapshot);
                AppendLedger(nowUtc, "BILLING_BLOCKED", PulseEngineStatus.PausedBilling, agyBilling.Summary, agyBilling.Reason, state.LastQuotaSnapshot?.GeminiFiveHour?.RemainingFraction, state.LastQuotaSnapshot?.GeminiFiveHour?.RemainingFraction, null, state.LastQuotaSnapshot?.GeminiWeekly?.RemainingFraction, null, state.LastQuotaSnapshot?.GeminiFiveHour?.ResetTimeUtc, null, null, PoolTarget.All);
            }
            else
            {
                var (fetchedSnap, usageError) = await FetchUsageAsync(nowUtc, config.AntigravityPlanFallbackLabel, cancellationToken).ConfigureAwait(false);
                agyBilling = _billingGuard.EvaluateWithQuota(fetchedSnap, usageError);

                if (!agyBilling.IsAllowed)
                {
                    var nextCheck = nowUtc + PassiveBackoff;
                    agySnapshot = fetchedSnap;
                    geminiState = geminiState with { LastStatus = PulseEngineStatus.PausedSubscription, LastStatusMessage = agyBilling.Summary, NextScheduledCheckUtc = nextCheck };
                    claudeState = claudeState with { LastStatus = PulseEngineStatus.PausedSubscription, LastStatusMessage = agyBilling.Summary, NextScheduledCheckUtc = nextCheck };
                    var snapForResult = fetchedSnap ?? state.LastQuotaSnapshot ?? new QuotaSnapshot(nowUtc, "INACTIVE", []);
                    geminiResult = new PoolStepResult(PoolTarget.Gemini, PulseEngineStatus.PausedSubscription, agyBilling.Summary, false, nextCheck, geminiState, null, null, null, null, null, snapForResult);
                    claudeResult = new PoolStepResult(PoolTarget.Claude, PulseEngineStatus.PausedSubscription, agyBilling.Summary, false, nextCheck, claudeState, null, null, null, null, null, snapForResult);
                    AppendLedger(nowUtc, "SUBSCRIPTION_BLOCKED", PulseEngineStatus.PausedSubscription, agyBilling.Summary, agyBilling.Reason, fetchedSnap?.GeminiFiveHour?.RemainingFraction, fetchedSnap?.GeminiFiveHour?.RemainingFraction, null, fetchedSnap?.GeminiWeekly?.RemainingFraction, null, fetchedSnap?.GeminiFiveHour?.ResetTimeUtc, null, null, PoolTarget.All);
                }
                else
                {
                    if (orphans.Count > 0)
                    {
                        orphans = await _cleaner.SweepPendingAsync(orphans, cancellationToken).ConfigureAwait(false);
                    }

                    agySnapshot = fetchedSnap!;
                    if (target is PoolTarget.Gemini or PoolTarget.All)
                    {
                        geminiResult = await EvaluateSingleAgyPoolAsync(
                            PoolTarget.Gemini,
                            agySnapshot,
                            geminiState,
                            config,
                            agyBilling,
                            forceManualPulse,
                            queryOnly,
                            orphans,
                            cancellationToken).ConfigureAwait(false);
                        agySnapshot = geminiResult.LatestSnapshot;
                        geminiState = geminiResult.UpdatedPoolState;
                    }

                    if (target is PoolTarget.Claude or PoolTarget.All)
                    {
                        claudeResult = await EvaluateSingleAgyPoolAsync(
                            PoolTarget.Claude,
                            agySnapshot,
                            claudeState,
                            config,
                            agyBilling,
                            forceManualPulse,
                            queryOnly,
                            orphans,
                            cancellationToken).ConfigureAwait(false);
                        agySnapshot = claudeResult.LatestSnapshot;
                        claudeState = claudeResult.UpdatedPoolState;
                    }
                }
            }
        }

        // Proveedor Codex (OpenAI / ChatGPT Plus) — completamente aislado de fallos de Antigravity
        CodexBillingGuardResult? codexBilling = null;
        CodexTelemetrySnapshot? codexTelemetry = null;
        PoolStepResult? codexResult = null;

        if (runCodex)
        {
            (codexResult, codexBilling, codexTelemetry) = await EvaluateCodexProviderAsync(
                codexState,
                config,
                forceManualPulse,
                queryOnly,
                state.LastQuotaSnapshot,
                cancellationToken).ConfigureAwait(false);
            codexState = codexResult.UpdatedPoolState;
        }
        else if (target == PoolTarget.Codex)
        {
            var next = nowUtc + PassiveBackoff;
            var msg = "Proveedor Codex no configurado en esta instancia.";
            codexState = codexState with { LastStatus = PulseEngineStatus.PausedSubscription, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            codexResult = new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PausedSubscription, msg, false, next, codexState, null, null, null, null, null, state.LastQuotaSnapshot ?? new QuotaSnapshot(nowUtc, "UNCONFIGURED", []));
            codexBilling = new CodexBillingGuardResult(false, BillingBlockReason.BlockedCodexCliUnavailable, msg, new CodexBillingProbeSnapshot(false, false, null, false, [], string.Empty));
        }

        var mergedSnapshot = MergeQuotaSnapshots(agySnapshot, codexTelemetry, codexBilling, state.LastQuotaSnapshot, nowUtc);
        var nextGlobalCheck = ComputeNextGlobalCheck(geminiState, claudeState, codexState, config, target, runCodex, nowUtc);
        var anyPulseFired = (geminiResult?.PulseFired ?? false) || (claudeResult?.PulseFired ?? false) || (codexResult?.PulseFired ?? false);
        var finalUtc = _timeProvider.GetUtcNow();

        var aggregateStatus = ResolveAggregateStatus(target, geminiResult, claudeResult, codexResult, runCodex);
        var aggregateMessage = BuildAggregateMessage(target, geminiResult, claudeResult, codexResult, runCodex);

        var updatedState = state with
        {
            LastStatus = aggregateStatus,
            LastStatusMessage = aggregateMessage,
            LastEvaluationUtc = finalUtc,
            LastPulseUtc = anyPulseFired ? finalUtc : state.LastPulseUtc,
            NextScheduledCheckUtc = nextGlobalCheck,
            CircuitBreakerTripped = geminiState.CircuitBreakerTripped || claudeState.CircuitBreakerTripped || codexState.CircuitBreakerTripped,
            CircuitBreakerReason = geminiState.CircuitBreakerReason ?? claudeState.CircuitBreakerReason ?? codexState.CircuitBreakerReason,
            LastBillingBlockReason = runAntigravity ? agyBilling.Reason : state.LastBillingBlockReason,
            LastBillingSummary = runAntigravity ? agyBilling.Summary : state.LastBillingSummary,
            LastCodexBillingBlockReason = codexBilling is not null ? codexBilling.Reason : state.LastCodexBillingBlockReason,
            LastCodexBillingSummary = codexBilling is not null ? codexBilling.Summary : state.LastCodexBillingSummary,
            AntigravityPlan = mergedSnapshot?.AntigravityPlan ?? state.AntigravityPlan,
            CodexPlan = mergedSnapshot?.CodexPlan ?? state.CodexPlan,
            LastQuotaSnapshot = mergedSnapshot ?? state.LastQuotaSnapshot,
            OrphanConversationIds = orphans,
            GeminiState = geminiState,
            ClaudeState = claudeState,
            CodexState = codexState
        };
        _stateStore.Save(updatedState);

        var primary = target switch
        {
            PoolTarget.Codex => codexResult!,
            PoolTarget.Claude => claudeResult!,
            _ => geminiResult ?? claudeResult ?? codexResult!
        };

        var reportedPulse = target switch
        {
            PoolTarget.Codex => codexResult,
            PoolTarget.Claude => claudeResult,
            _ => geminiResult?.PulseFired == true ? geminiResult
                : claudeResult?.PulseFired == true ? claudeResult
                : codexResult?.PulseFired == true ? codexResult
                : primary
        };

        var codexHasBillingHazard = codexBilling is { IsAllowed: false } &&
            codexBilling.Reason is BillingBlockReason.BlockedCodexApiKeyEnvDetected
                or BillingBlockReason.BlockedCodexAuthCorrupted
                or BillingBlockReason.BlockedCodexPaidCreditsOverage;

        var effectiveBilling = target == PoolTarget.Codex && codexBilling is not null
            ? new BillingGuardResult(codexBilling.IsAllowed, codexBilling.Reason, codexBilling.Summary, agyBilling.Probe)
            : (!agyBilling.IsAllowed
                ? agyBilling
                : (codexHasBillingHazard
                    ? new BillingGuardResult(false, codexBilling!.Reason, codexBilling.Summary, agyBilling.Probe)
                    : agyBilling));

        return new PulseEvaluationResult(
            aggregateStatus,
            aggregateMessage,
            anyPulseFired,
            finalUtc,
            nextGlobalCheck,
            effectiveBilling,
            mergedSnapshot,
            primary.Assessment,
            reportedPulse?.MeasuredDeltaFraction,
            reportedPulse?.PulseTokens,
            reportedPulse?.CleanedConversationId,
            reportedPulse?.CleanupSucceeded,
            orphans.Count,
            geminiState,
            claudeState,
            codexState,
            codexBilling);
    }

    // Proveedor Codex -> valida Cuádruple Candado, lee 5h/semanal con 0 tokens y ejecuta pulso --ephemeral si procede
    private async Task<(PoolStepResult Step, CodexBillingGuardResult Billing, CodexTelemetrySnapshot? Telemetry)> EvaluateCodexProviderAsync(
        PoolRuntimeState codexState,
        QuotaPulseConfig config,
        bool forceManualPulse,
        bool queryOnly,
        QuotaSnapshot? existingSnapshot,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var fallbackSnap = existingSnapshot ?? new QuotaSnapshot(nowUtc, "CODEX", []);

        // Candados 1 y 2 locales de Codex (OPENAI_API_KEY y ~/.codex/auth.json)
        var localLock = _codexBillingGuard!.EvaluateLocalLock();
        if (!localLock.IsAllowed)
        {
            var next = nowUtc + PassiveBackoff;
            var blockStatus = localLock.Reason is BillingBlockReason.BlockedCodexApiKeyEnvDetected or BillingBlockReason.BlockedCodexAuthCorrupted
                ? PulseEngineStatus.PausedBilling
                : PulseEngineStatus.PausedSubscription;
            var st = codexState with { LastStatus = blockStatus, LastStatusMessage = localLock.Summary, NextScheduledCheckUtc = next };
            if (!queryOnly && codexState.LastStatus != blockStatus)
            {
                AppendLedger(nowUtc, "CODEX_BILLING_BLOCKED", blockStatus, localLock.Summary, localLock.Reason, null, null, null, null, null, null, null, null, PoolTarget.Codex);
            }

            return (new PoolStepResult(PoolTarget.Codex, blockStatus, localLock.Summary, false, next, st, null, null, null, null, null, fallbackSnap), localLock, null);
        }

        // Candados 3 y 4: lectura en vivo de 0 tokens vía codex app-server --stdio
        var telemetry = await _codexRunner!.ReadTelemetryAsync(UsageTimeout, cancellationToken).ConfigureAwait(false);
        var fullBilling = _codexBillingGuard.EvaluateWithTelemetry(telemetry, telemetry.ErrorMessage);
        if (!fullBilling.IsAllowed)
        {
            var next = nowUtc + PassiveBackoff;
            var blockStatus = fullBilling.Reason == BillingBlockReason.BlockedCodexPaidCreditsOverage
                ? PulseEngineStatus.PausedBilling
                : PulseEngineStatus.PausedSubscription;
            var blockMsg = fullBilling.Summary;

            // Si no hay créditos pagos/ilimitados ni spend control y una ventana llegó al 100%, programar su reset exacto sin pulsar
            var noPaidFallback = !telemetry.HasPaidCredits && !telemetry.CreditsUnlimited && !telemetry.SpendControlReached;
            if (fullBilling.Reason == BillingBlockReason.BlockedCodexPaidCreditsOverage && noPaidFallback && telemetry.RateLimitsReadSucceeded)
            {
                if ((telemetry.SecondaryUsedPercent ?? 0) >= 100 && telemetry.SecondaryResetTimeUtc.HasValue && telemetry.SecondaryResetTimeUtc.Value > nowUtc)
                {
                    blockStatus = PulseEngineStatus.PausedWeeklyFloor;
                    next = telemetry.SecondaryResetTimeUtc.Value.AddSeconds(config.GraceBufferSeconds);
                    blockMsg = $"Codex: límite semanal agotado (0%). Desbloqueo el {telemetry.SecondaryResetTimeUtc.Value.ToLocalTime():dd/MM HH:mm}.";
                }
                else if ((telemetry.PrimaryUsedPercent ?? 0) >= 100 && telemetry.PrimaryResetTimeUtc.HasValue && telemetry.PrimaryResetTimeUtc.Value > nowUtc)
                {
                    blockStatus = PulseEngineStatus.WaitingForReset;
                    next = telemetry.PrimaryResetTimeUtc.Value.AddSeconds(config.GraceBufferSeconds);
                    blockMsg = $"Codex: ventana 5h agotada (0%). Reinicia el {telemetry.PrimaryResetTimeUtc.Value.ToLocalTime():dd/MM HH:mm}.";
                }
            }

            var st = codexState with { LastStatus = blockStatus, LastStatusMessage = blockMsg, NextScheduledCheckUtc = next };
            if (!queryOnly && codexState.LastStatus != blockStatus)
            {
                AppendLedger(nowUtc, "CODEX_SUBSCRIPTION_BLOCKED", blockStatus, blockMsg, fullBilling.Reason, telemetry.ToFiveHourBucket()?.RemainingFraction, telemetry.ToFiveHourBucket()?.RemainingFraction, null, telemetry.ToWeeklyBucket()?.RemainingFraction, null, telemetry.PrimaryResetTimeUtc, null, null, PoolTarget.Codex);
            }

            return (new PoolStepResult(PoolTarget.Codex, blockStatus, blockMsg, false, next, st, null, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        var fiveHour = telemetry.ToFiveHourBucket();
        var weekly = telemetry.ToWeeklyBucket();
        if (fiveHour is null || weekly is null)
        {
            var next = nowUtc + PassiveBackoff;
            var msg = "Codex: ventanas 5h o semanal no reportadas por app-server.";
            var st = codexState with { LastStatus = PulseEngineStatus.PausedSubscription, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PausedSubscription, msg, false, next, st, null, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        var assessment = SprintWindowAdvisor.Assess(fiveHour, nowUtc, config.SweetSpotMinutesThreshold);

        if (weekly.Disabled || weekly.RemainingFraction <= config.WeeklyReserveFloor)
        {
            var weeklyResetNext = weekly.ResetTimeUtc.HasValue && weekly.ResetTimeUtc.Value > nowUtc
                ? weekly.ResetTimeUtc.Value.AddSeconds(config.GraceBufferSeconds)
                : nowUtc + PassiveBackoff;
            var msg = weekly.RemainingFraction <= 0.0001
                ? $"Codex: límite semanal agotado (0%). Desbloqueo el {weekly.ResetTimeUtc?.ToLocalTime().ToString("dd/MM HH:mm") ?? "N/D"}."
                : $"Codex: pausado por piso semanal ({weekly.RemainingFraction:P0} <= {config.WeeklyReserveFloor:P0}).";
            var st = codexState with { LastStatus = PulseEngineStatus.PausedWeeklyFloor, LastStatusMessage = msg, NextScheduledCheckUtc = weeklyResetNext };
            if (!queryOnly && codexState.LastStatus != PulseEngineStatus.PausedWeeklyFloor)
            {
                AppendLedger(nowUtc, "CODEX_WEEKLY_FLOOR_PAUSE", PulseEngineStatus.PausedWeeklyFloor, msg, fullBilling.Reason, fiveHour.RemainingFraction, fiveHour.RemainingFraction, null, weekly.RemainingFraction, null, weekly.ResetTimeUtc, null, null, PoolTarget.Codex);
            }

            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PausedWeeklyFloor, msg, false, weeklyResetNext, st, assessment, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        if (fiveHour.Disabled)
        {
            var next = ComputeNextCheckFromWindow(fiveHour, config, nowUtc);
            var msg = $"Codex: ventana 5h deshabilitada hasta {fiveHour.ResetTimeUtc?.ToLocalTime().ToString("dd/MM HH:mm") ?? "próximo reset"}.";
            var st = codexState with { LastStatus = PulseEngineStatus.WaitingForReset, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.WaitingForReset, msg, false, next, st, assessment, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        if (queryOnly)
        {
            var next = ComputeNextCheckFromWindow(fiveHour, config, nowUtc);
            var viewStatus = DeterminePassiveStatus(codexState, config, config.CodexPoolEnabled, assessment, nowUtc);
            var st = codexState with { LastStatus = viewStatus, LastStatusMessage = assessment.Headline, NextScheduledCheckUtc = next };
            return (new PoolStepResult(PoolTarget.Codex, viewStatus, assessment.Headline, false, next, st, assessment, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        if (!forceManualPulse && codexState.CircuitBreakerTripped)
        {
            var next = nowUtc + PassiveBackoff;
            var msg = codexState.CircuitBreakerReason ?? $"Codex: disyuntor activo (> {config.CodexMaxAllowedDeltaPercent}%). Requiere reanudación manual.";
            var st = codexState with { LastStatus = PulseEngineStatus.CircuitBreakerTripped, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.CircuitBreakerTripped, msg, false, next, st, assessment, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        if (!forceManualPulse && codexState.PausedUntilUtc.HasValue && codexState.PausedUntilUtc.Value > nowUtc)
        {
            var next = codexState.PausedUntilUtc.Value;
            var msg = $"Codex: pausado manualmente hasta {next.ToLocalTime():HH:mm}.";
            var st = codexState with { LastStatus = PulseEngineStatus.PausedManually, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PausedManually, msg, false, next, st, assessment, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        if (!forceManualPulse && (!config.AutoPulseEnabled || !config.CodexPoolEnabled))
        {
            var next = nowUtc + MaxWaitPollInterval;
            var msg = "Codex: autopulso desactivado en configuración.";
            var st = codexState with { LastStatus = PulseEngineStatus.PausedAutoDisabled, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PausedAutoDisabled, msg, false, next, st, assessment, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        // Evitar bucle de re-pulsos si Codex redondeó el consumo micro-pulso a usedPercent=0 dentro de la ventana de 5h
        if (!forceManualPulse && (assessment.IsWindowTicking || IsCodexPulseCooldownActive(codexState, fiveHour, nowUtc)))
        {
            var next = fiveHour.ResetTimeUtc.HasValue && fiveHour.ResetTimeUtc.Value > nowUtc
                ? fiveHour.ResetTimeUtc.Value.AddSeconds(config.GraceBufferSeconds)
                : (codexState.LastPulseUtc.HasValue
                    ? codexState.LastPulseUtc.Value.AddHours(5).AddSeconds(config.GraceBufferSeconds)
                    : ComputeNextCheckFromWindow(fiveHour, config, nowUtc));
            var msg = assessment.IsWindowTicking
                ? assessment.Headline
                : $"Codex: ciclo 5h ya iniciado (pulso reciente); esperando reinicio ({next.ToLocalTime():HH:mm}).";
            var st = codexState with { LastStatus = PulseEngineStatus.WaitingForReset, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.WaitingForReset, msg, false, next, st, assessment, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        if (!forceManualPulse && config.UseActiveSchedule && !IsWithinLocalSchedule(nowUtc, config))
        {
            var next = nowUtc + TimeSpan.FromMinutes(15);
            var msg = $"Codex: fuera de franja activa ({config.ActiveStartHourLocal:D2}:00–{config.ActiveEndHourLocal:D2}:00).";
            var st = codexState with { LastStatus = PulseEngineStatus.PausedSchedule, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PausedSchedule, msg, false, next, st, assessment, null, null, null, null, fallbackSnap), fullBilling, telemetry);
        }

        // Ejecutar pulso calibrado ~1% --ephemeral con pasos acotados y verificación real de reloj 5h
        var beforeUsed = telemetry.PrimaryUsedPercent ?? 0;
        var beforeFraction = fiveHour.RemainingFraction;
        var maxSteps = Math.Clamp(config.MaxCalibrationStepsPerPulse, 1, QuotaPulseConfig.HardMaxCalibrationSteps);
        var targetPercent = Math.Clamp(config.CodexTargetPulsePercent, 1, 3);
        var latestTelemetry = telemetry;
        var afterFiveHour = fiveHour;
        var afterWeekly = weekly;
        var afterUtc = nowUtc;
        var deltaPercent = 0;
        var clockStarted = false;
        var stepsExecuted = 0;

        for (var step = 1; step <= maxSteps; step++)
        {
            if (step > 1)
            {
                var stepLocal = _codexBillingGuard!.EvaluateLocalLock();
                var stepFull = stepLocal.IsAllowed
                    ? _codexBillingGuard.EvaluateWithTelemetry(latestTelemetry)
                    : stepLocal;
                if (!stepFull.IsAllowed)
                {
                    var blkStatus = stepFull.Reason is BillingBlockReason.BlockedCodexApiKeyEnvDetected
                        or BillingBlockReason.BlockedCodexAuthCorrupted
                        or BillingBlockReason.BlockedCodexPaidCreditsOverage
                        ? PulseEngineStatus.PausedBilling
                        : PulseEngineStatus.PausedSubscription;
                    var blkNext = _timeProvider.GetUtcNow() + PassiveBackoff;
                    var blkSt = codexState with { LastStatus = blkStatus, LastStatusMessage = stepFull.Summary, NextScheduledCheckUtc = blkNext };
                    AppendLedger(_timeProvider.GetUtcNow(), "CODEX_CALIBRATION_ABORTED_LOCK", blkStatus, stepFull.Summary, stepFull.Reason, beforeFraction, afterFiveHour.RemainingFraction, deltaPercent / 100.0, afterWeekly?.RemainingFraction, null, afterFiveHour.ResetTimeUtc, "ephemeral", true, PoolTarget.Codex);
                    return (new PoolStepResult(PoolTarget.Codex, blkStatus, stepFull.Summary, stepsExecuted > 0, blkNext, blkSt, assessment, deltaPercent / 100.0, null, "ephemeral", true, fallbackSnap), stepFull, latestTelemetry);
                }
            }

            var pulseCli = await _codexRunner.RunCalibratedPulseAsync(
                config.CodexPulseModelId,
                config.PulseTimeoutSeconds + 15,
                targetPercent,
                step,
                cancellationToken).ConfigureAwait(false);

            if (!pulseCli.Succeeded)
            {
                var failUtc = _timeProvider.GetUtcNow();
                var err = pulseCli.TimedOut ? "Codex: timeout ejecutando pulso --ephemeral." : $"Codex: fallo pulso CLI (exit {pulseCli.ExitCode}).";

                if (stepsExecuted > 0)
                {
                    // Re-medición fail-closed tras fallo parcial en paso > 1 para verificar disyuntor
                    var checkAfterFail = await _codexRunner.ReadTelemetryAsync(UsageTimeout, cancellationToken).ConfigureAwait(false);
                    var failFiveHour = checkAfterFail.ToFiveHourBucket();
                    if (checkAfterFail.RateLimitsReadSucceeded && failFiveHour is not null)
                    {
                        latestTelemetry = checkAfterFail;
                        afterFiveHour = failFiveHour;
                        afterWeekly = checkAfterFail.ToWeeklyBucket();
                        deltaPercent = Math.Max(0, (checkAfterFail.PrimaryUsedPercent ?? beforeUsed) - beforeUsed);
                        if (deltaPercent > config.CodexMaxAllowedDeltaPercent)
                        {
                            var cbReason = $"Codex: disyuntor activado tras fallo parcial ({deltaPercent}% > {config.CodexMaxAllowedDeltaPercent}%).";
                            var cbNext = failUtc + PassiveBackoff;
                            var cbSt = codexState with { LastStatus = PulseEngineStatus.CircuitBreakerTripped, LastStatusMessage = cbReason, LastPulseUtc = failUtc, NextScheduledCheckUtc = cbNext, CircuitBreakerTripped = true, CircuitBreakerReason = cbReason };
                            AppendLedger(failUtc, "CODEX_CIRCUIT_BREAKER_TRIPPED", PulseEngineStatus.CircuitBreakerTripped, cbReason, fullBilling.Reason, beforeFraction, afterFiveHour.RemainingFraction, deltaPercent / 100.0, afterWeekly?.RemainingFraction, null, afterFiveHour.ResetTimeUtc, "ephemeral", true, PoolTarget.Codex);
                            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.CircuitBreakerTripped, cbReason, true, cbNext, cbSt, SprintWindowAdvisor.Assess(afterFiveHour, failUtc, config.SweetSpotMinutesThreshold), deltaPercent / 100.0, null, "ephemeral", true, fallbackSnap), fullBilling, latestTelemetry);
                        }
                    }
                }

                var next = failUtc + PassiveBackoff;
                var st = codexState with { LastStatus = PulseEngineStatus.PulseFailed, LastStatusMessage = err, LastPulseUtc = stepsExecuted > 0 ? failUtc : codexState.LastPulseUtc, NextScheduledCheckUtc = next };
                AppendLedger(failUtc, stepsExecuted > 0 ? "CODEX_CALIBRATION_STEP_FAILED" : "CODEX_PULSE_FAILED", PulseEngineStatus.PulseFailed, err, fullBilling.Reason, beforeFraction, afterFiveHour.RemainingFraction, stepsExecuted > 0 ? deltaPercent / 100.0 : null, afterWeekly?.RemainingFraction ?? weekly.RemainingFraction, null, afterFiveHour.ResetTimeUtc, "ephemeral", true, PoolTarget.Codex);
                return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PulseFailed, err, true, next, st, assessment, stepsExecuted > 0 ? deltaPercent / 100.0 : null, null, "ephemeral", true, fallbackSnap), fullBilling, latestTelemetry);
            }

            stepsExecuted++;
            if (config.PostPulseSettleDelayMs > 0 && ReferenceEquals(_timeProvider, TimeProvider.System))
            {
                await Task.Delay(Math.Min(config.PostPulseSettleDelayMs, 2000), cancellationToken).ConfigureAwait(false);
            }

            afterUtc = _timeProvider.GetUtcNow();
            var readAfter = await _codexRunner.ReadTelemetryAsync(UsageTimeout, cancellationToken).ConfigureAwait(false);
            var readFiveHour = readAfter.ToFiveHourBucket();
            var readWeekly = readAfter.ToWeeklyBucket();

            if (!readAfter.RateLimitsReadSucceeded || readFiveHour is null)
            {
                var next = afterUtc + PassiveBackoff;
                var errMsg = $"Codex: pulso ejecutado, pero falló medición post-pulso (fail-closed): {readAfter.ErrorMessage ?? "ventana ausente"}.";
                var st = codexState with { LastStatus = PulseEngineStatus.PulseFailed, LastStatusMessage = errMsg, LastPulseUtc = afterUtc, NextScheduledCheckUtc = next };
                AppendLedger(afterUtc, "CODEX_POST_PULSE_VERIFY_FAILED", PulseEngineStatus.PulseFailed, errMsg, fullBilling.Reason, beforeFraction, null, null, weekly.RemainingFraction, null, null, "ephemeral", true, PoolTarget.Codex);
                return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PulseFailed, errMsg, true, next, st, assessment, null, null, "ephemeral", true, fallbackSnap), fullBilling, latestTelemetry);
            }

            latestTelemetry = readAfter;
            afterFiveHour = readFiveHour;
            afterWeekly = readWeekly;
            var afterUsed = readAfter.PrimaryUsedPercent ?? beforeUsed;
            deltaPercent = Math.Max(0, afterUsed - beforeUsed);
            clockStarted = afterFiveHour.ResetTimeUtc.HasValue && afterFiveHour.ResetTimeUtc.Value > afterUtc;

            if (deltaPercent > config.CodexMaxAllowedDeltaPercent)
            {
                var next = afterUtc + PassiveBackoff;
                var reason = $"Codex: disyuntor activado por consumo {deltaPercent}% (> tope {config.CodexMaxAllowedDeltaPercent}%).";
                var st = codexState with
                {
                    LastStatus = PulseEngineStatus.CircuitBreakerTripped,
                    LastStatusMessage = reason,
                    LastPulseUtc = afterUtc,
                    NextScheduledCheckUtc = next,
                    CircuitBreakerTripped = true,
                    CircuitBreakerReason = reason
                };
                AppendLedger(afterUtc, "CODEX_CIRCUIT_BREAKER_TRIPPED", PulseEngineStatus.CircuitBreakerTripped, reason, fullBilling.Reason, beforeFraction, afterFiveHour.RemainingFraction, deltaPercent / 100.0, afterWeekly?.RemainingFraction, null, afterFiveHour.ResetTimeUtc, "ephemeral", true, PoolTarget.Codex);
                return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.CircuitBreakerTripped, reason, true, next, st, SprintWindowAdvisor.Assess(afterFiveHour, afterUtc, config.SweetSpotMinutesThreshold), deltaPercent / 100.0, null, "ephemeral", true, fallbackSnap), fullBilling, latestTelemetry);
            }

            if (clockStarted && deltaPercent >= targetPercent)
            {
                break;
            }
        }

        var deltaFraction = deltaPercent / 100.0;
        var afterAssessment = SprintWindowAdvisor.Assess(afterFiveHour, afterUtc, config.SweetSpotMinutesThreshold);

        if (!clockStarted || deltaPercent < 1)
        {
            var next = afterUtc + PassiveBackoff;
            var unverifiedMsg = $"Codex: pulso ejecutado ({stepsExecuted}p), pero el contador 5h siguió en {deltaPercent}% sin reinicio verificado.";
            var failState = codexState with
            {
                LastStatus = PulseEngineStatus.PulseFailed,
                LastStatusMessage = unverifiedMsg,
                LastPulseUtc = afterUtc,
                NextScheduledCheckUtc = next
            };
            AppendLedger(afterUtc, "CODEX_RESET_NOT_VERIFIED", PulseEngineStatus.PulseFailed, unverifiedMsg, fullBilling.Reason, beforeFraction, afterFiveHour.RemainingFraction, deltaFraction, afterWeekly?.RemainingFraction, null, afterFiveHour.ResetTimeUtc, "ephemeral", true, PoolTarget.Codex);
            return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PulseFailed, unverifiedMsg, true, next, failState, afterAssessment, deltaFraction, null, "ephemeral", true, fallbackSnap), fullBilling, latestTelemetry);
        }

        var nextSchedule = ComputeNextCheckFromWindow(afterFiveHour, config, afterUtc);
        var successMsg = $"Codex ({latestTelemetry.ToPlanInfo().PlanName}): pulso calibrado OK (delta {deltaPercent}%, {stepsExecuted}p). {afterAssessment.Headline}";
        var okState = codexState with
        {
            LastStatus = PulseEngineStatus.PulsedSuccessfully,
            LastStatusMessage = successMsg,
            LastPulseUtc = afterUtc,
            NextScheduledCheckUtc = nextSchedule,
            CircuitBreakerTripped = false,
            CircuitBreakerReason = null
        };
        AppendLedger(afterUtc, "CODEX_PULSE_SUCCEEDED", PulseEngineStatus.PulsedSuccessfully, successMsg, fullBilling.Reason, beforeFraction, afterFiveHour.RemainingFraction, deltaFraction, afterWeekly?.RemainingFraction, null, afterFiveHour.ResetTimeUtc, "ephemeral", true, PoolTarget.Codex);
        return (new PoolStepResult(PoolTarget.Codex, PulseEngineStatus.PulsedSuccessfully, successMsg, true, nextSchedule, okState, afterAssessment, deltaFraction, null, "ephemeral", true, fallbackSnap), fullBilling, latestTelemetry);
    }

    // Pool individual de Antigravity (Gemini o Claude) -> aplica compuertas propias, pulsa si corresponde y limpia -> PoolStepResult
    private async Task<PoolStepResult> EvaluateSingleAgyPoolAsync(
        PoolTarget pool,
        QuotaSnapshot currentSnapshot,
        PoolRuntimeState poolState,
        QuotaPulseConfig config,
        BillingGuardResult billing,
        bool forceManualPulse,
        bool queryOnly,
        List<string> sharedOrphans,
        CancellationToken cancellationToken)
    {
        var nowUtc = _timeProvider.GetUtcNow();
        var fiveHour = pool == PoolTarget.Gemini ? currentSnapshot.GeminiFiveHour : currentSnapshot.ThirdPartyFiveHour;
        var weekly = pool == PoolTarget.Gemini ? currentSnapshot.GeminiWeekly : currentSnapshot.ThirdPartyWeekly;
        var poolEnabled = pool == PoolTarget.Gemini ? config.GeminiPoolEnabled : config.ClaudePoolEnabled;
        var modelId = pool == PoolTarget.Gemini ? config.GeminiPulseModelId : config.ClaudePulseModelId;
        var label = pool == PoolTarget.Gemini ? "Gemini" : "Claude";

        if (weekly is null || fiveHour is null)
        {
            var next = nowUtc + PassiveBackoff;
            var msg = $"Buckets de {label} no disponibles en la cuenta.";
            var st = poolState with { LastStatus = PulseEngineStatus.PausedSubscription, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return new PoolStepResult(pool, PulseEngineStatus.PausedSubscription, msg, false, next, st, null, null, null, null, null, currentSnapshot);
        }

        var assessment = SprintWindowAdvisor.Assess(fiveHour, nowUtc, config.SweetSpotMinutesThreshold);

        if (fiveHour.Disabled || weekly.Disabled || weekly.RemainingFraction <= config.WeeklyReserveFloor)
        {
            var weeklyResetNext = weekly.ResetTimeUtc.HasValue && weekly.ResetTimeUtc.Value > nowUtc
                ? weekly.ResetTimeUtc.Value.AddSeconds(config.GraceBufferSeconds)
                : nowUtc + PassiveBackoff;
            var msg = weekly.RemainingFraction <= 0.0001
                ? $"{label}: límite semanal agotado (0%). Desbloqueo automático el {weekly.ResetTimeUtc?.ToLocalTime().ToString("dd/MM HH:mm") ?? "N/D"}."
                : $"{label}: pausado por piso semanal ({weekly.RemainingFraction:P1} <= {config.WeeklyReserveFloor:P0}).";

            var st = poolState with
            {
                LastStatus = PulseEngineStatus.PausedWeeklyFloor,
                LastStatusMessage = msg,
                NextScheduledCheckUtc = weeklyResetNext
            };
            if (!queryOnly && poolState.LastStatus != PulseEngineStatus.PausedWeeklyFloor)
            {
                AppendLedger(nowUtc, "WEEKLY_FLOOR_PAUSE", PulseEngineStatus.PausedWeeklyFloor, msg, billing.Reason, fiveHour.RemainingFraction, fiveHour.RemainingFraction, null, weekly.RemainingFraction, null, weekly.ResetTimeUtc, null, null, pool);
            }

            return new PoolStepResult(pool, PulseEngineStatus.PausedWeeklyFloor, msg, false, weeklyResetNext, st, assessment, null, null, null, null, currentSnapshot);
        }

        if (queryOnly)
        {
            var next = ComputeNextCheckFromWindow(fiveHour, config, nowUtc);
            var viewStatus = DeterminePassiveStatus(poolState, config, poolEnabled, assessment, nowUtc);
            var st = poolState with { LastStatus = viewStatus, LastStatusMessage = assessment.Headline, NextScheduledCheckUtc = next };
            return new PoolStepResult(pool, viewStatus, assessment.Headline, false, next, st, assessment, null, null, null, null, currentSnapshot);
        }

        if (!forceManualPulse && poolState.CircuitBreakerTripped)
        {
            var next = nowUtc + PassiveBackoff;
            var msg = poolState.CircuitBreakerReason ?? $"{label}: disyuntor activo (> {config.MaxAllowedDeltaFraction:P1}). Requiere reanudación manual.";
            var st = poolState with { LastStatus = PulseEngineStatus.CircuitBreakerTripped, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return new PoolStepResult(pool, PulseEngineStatus.CircuitBreakerTripped, msg, false, next, st, assessment, null, null, null, null, currentSnapshot);
        }

        if (!forceManualPulse && poolState.PausedUntilUtc.HasValue && poolState.PausedUntilUtc.Value > nowUtc)
        {
            var next = poolState.PausedUntilUtc.Value;
            var msg = $"{label}: pausado manualmente hasta {next.ToLocalTime():HH:mm}.";
            var st = poolState with { LastStatus = PulseEngineStatus.PausedManually, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return new PoolStepResult(pool, PulseEngineStatus.PausedManually, msg, false, next, st, assessment, null, null, null, null, currentSnapshot);
        }

        if (!forceManualPulse && (!config.AutoPulseEnabled || !poolEnabled))
        {
            var next = nowUtc + MaxWaitPollInterval;
            var msg = $"{label}: autopulso desactivado en configuración.";
            var st = poolState with { LastStatus = PulseEngineStatus.PausedAutoDisabled, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return new PoolStepResult(pool, PulseEngineStatus.PausedAutoDisabled, msg, false, next, st, assessment, null, null, null, null, currentSnapshot);
        }

        if (!forceManualPulse && assessment.IsWindowTicking)
        {
            var next = ComputeNextCheckFromWindow(fiveHour, config, nowUtc);
            var st = poolState with { LastStatus = PulseEngineStatus.WaitingForReset, LastStatusMessage = assessment.Headline, NextScheduledCheckUtc = next };
            return new PoolStepResult(pool, PulseEngineStatus.WaitingForReset, assessment.Headline, false, next, st, assessment, null, null, null, null, currentSnapshot);
        }

        if (!forceManualPulse && config.UseActiveSchedule && !IsWithinLocalSchedule(nowUtc, config))
        {
            var next = nowUtc + TimeSpan.FromMinutes(15);
            var msg = $"{label}: fuera de franja activa ({config.ActiveStartHourLocal:D2}:00–{config.ActiveEndHourLocal:D2}:00).";
            var st = poolState with { LastStatus = PulseEngineStatus.PausedSchedule, LastStatusMessage = msg, NextScheduledCheckUtc = next };
            return new PoolStepResult(pool, PulseEngineStatus.PausedSchedule, msg, false, next, st, assessment, null, null, null, null, currentSnapshot);
        }

        // Gate 6: Ejecutar pulso calibrado ~1% con candado --settings {"useG1Credits":false} y verificación de reloj 5h
        var beforeFraction = fiveHour.RemainingFraction;
        var maxSteps = Math.Clamp(config.MaxCalibrationStepsPerPulse, 1, QuotaPulseConfig.HardMaxCalibrationSteps);
        var targetTolerance = Math.Max(0.0005, config.TargetPulseFraction - 0.0005);
        var latestSnapshot = currentSnapshot;
        var afterFiveHour = fiveHour;
        var afterWeekly = weekly;
        var afterUtc = nowUtc;
        var cumulativeTokens = 0;
        var stepsExecuted = 0;
        var allCleanupsOk = true;
        string? lastCleanedId = null;
        var delta = 0.0;
        var clockStarted = false;

        for (var step = 1; step <= maxSteps; step++)
        {
            if (step > 1)
            {
                var stepLock = _billingGuard.EvaluateLocalBillingLock();
                if (!stepLock.IsAllowed)
                {
                    var blkNext = _timeProvider.GetUtcNow() + PassiveBackoff;
                    var blkSt = poolState with { LastStatus = PulseEngineStatus.PausedBilling, LastStatusMessage = stepLock.Summary, NextScheduledCheckUtc = blkNext };
                    AppendLedger(_timeProvider.GetUtcNow(), "CALIBRATION_ABORTED_BILLING_LOCK", PulseEngineStatus.PausedBilling, stepLock.Summary, stepLock.Reason, beforeFraction, afterFiveHour.RemainingFraction, delta, afterWeekly?.RemainingFraction, cumulativeTokens, afterFiveHour.ResetTimeUtc, lastCleanedId, allCleanupsOk, pool);
                    return new PoolStepResult(pool, PulseEngineStatus.PausedBilling, stepLock.Summary, stepsExecuted > 0, blkNext, blkSt, assessment, delta, cumulativeTokens, lastCleanedId, allCleanupsOk, latestSnapshot);
                }
            }

            var pulseArgs = AgyCommandBuilder.BuildCalibratedPulseArgs(modelId, config.PulseTimeoutSeconds, config.TargetPulseFraction, step);
            var pulseCli = await _cliRunner.RunAsync(
                pulseArgs,
                TimeSpan.FromSeconds(config.PulseTimeoutSeconds + 15),
                cancellationToken).ConfigureAwait(false);

            if (!pulseCli.Succeeded)
            {
                var failUtc = _timeProvider.GetUtcNow();
                var err = pulseCli.TimedOut ? $"{label}: timeout ejecutando pulso CLI." : $"{label}: fallo pulso CLI (exit {pulseCli.ExitCode}).";

                if (stepsExecuted > 0)
                {
                    var (failSnap, _) = await FetchUsageAsync(failUtc, config.AntigravityPlanFallbackLabel, cancellationToken).ConfigureAwait(false);
                    var failFiveHour = pool == PoolTarget.Gemini ? failSnap?.GeminiFiveHour : failSnap?.ThirdPartyFiveHour;
                    var failWeekly = pool == PoolTarget.Gemini ? failSnap?.GeminiWeekly : failSnap?.ThirdPartyWeekly;
                    if (failSnap is not null && failFiveHour is not null)
                    {
                        latestSnapshot = failSnap;
                        afterFiveHour = failFiveHour;
                        afterWeekly = failWeekly;
                        delta = Math.Max(0.0, beforeFraction - failFiveHour.RemainingFraction);
                        if (delta > config.MaxAllowedDeltaFraction)
                        {
                            var cbReason = $"{label}: disyuntor activado tras fallo parcial ({delta:P2} > {config.MaxAllowedDeltaFraction:P2}).";
                            var cbNext = failUtc + PassiveBackoff;
                            var cbSt = poolState with { LastStatus = PulseEngineStatus.CircuitBreakerTripped, LastStatusMessage = cbReason, LastPulseUtc = failUtc, NextScheduledCheckUtc = cbNext, CircuitBreakerTripped = true, CircuitBreakerReason = cbReason };
                            AppendLedger(failUtc, "CIRCUIT_BREAKER_TRIPPED", PulseEngineStatus.CircuitBreakerTripped, cbReason, billing.Reason, beforeFraction, afterFiveHour.RemainingFraction, delta, afterWeekly?.RemainingFraction, cumulativeTokens, afterFiveHour.ResetTimeUtc, lastCleanedId, allCleanupsOk, pool);
                            return new PoolStepResult(pool, PulseEngineStatus.CircuitBreakerTripped, cbReason, true, cbNext, cbSt, SprintWindowAdvisor.Assess(afterFiveHour, failUtc, config.SweetSpotMinutesThreshold), delta, cumulativeTokens, lastCleanedId, allCleanupsOk, latestSnapshot);
                        }
                    }
                }

                var next = failUtc + PassiveBackoff;
                var st = poolState with { LastStatus = PulseEngineStatus.PulseFailed, LastStatusMessage = err, LastPulseUtc = stepsExecuted > 0 ? failUtc : poolState.LastPulseUtc, NextScheduledCheckUtc = next };
                AppendLedger(failUtc, stepsExecuted > 0 ? "CALIBRATION_STEP_FAILED" : "PULSE_FAILED", PulseEngineStatus.PulseFailed, err, billing.Reason, beforeFraction, afterFiveHour.RemainingFraction, stepsExecuted > 0 ? delta : null, afterWeekly?.RemainingFraction ?? weekly.RemainingFraction, stepsExecuted > 0 ? cumulativeTokens : null, afterFiveHour.ResetTimeUtc, lastCleanedId, stepsExecuted > 0 ? allCleanupsOk : null, pool);
                return new PoolStepResult(pool, PulseEngineStatus.PulseFailed, err, true, next, st, assessment, stepsExecuted > 0 ? delta : null, stepsExecuted > 0 ? cumulativeTokens : null, lastCleanedId, stepsExecuted > 0 ? allCleanupsOk : null, latestSnapshot);
            }

            var pulseParsed = AgyUsageParser.ParsePulseOutput(pulseCli.StandardOutput);
            var (cleaned, updatedOrphans) = await _cleaner.CleanSingleAsync(pulseParsed.ConversationId, sharedOrphans, cancellationToken).ConfigureAwait(false);
            sharedOrphans.Clear();
            sharedOrphans.AddRange(updatedOrphans);
            allCleanupsOk &= cleaned;
            lastCleanedId = pulseParsed.ConversationId ?? lastCleanedId;

            if (!pulseParsed.Success)
            {
                var failUtc = _timeProvider.GetUtcNow();
                var msg = $"{label}: {pulseParsed.ErrorMessage ?? "el pulso CLI devolvió estado no exitoso."}";
                var next = failUtc + PassiveBackoff;
                var st = poolState with { LastStatus = PulseEngineStatus.PulseFailed, LastStatusMessage = msg, LastPulseUtc = stepsExecuted > 0 ? failUtc : poolState.LastPulseUtc, NextScheduledCheckUtc = next };
                AppendLedger(failUtc, stepsExecuted > 0 ? "CALIBRATION_STEP_INVALID_OUTPUT" : "PULSE_INVALID_OUTPUT", PulseEngineStatus.PulseFailed, msg, billing.Reason, beforeFraction, afterFiveHour.RemainingFraction, stepsExecuted > 0 ? delta : null, afterWeekly?.RemainingFraction ?? weekly.RemainingFraction, cumulativeTokens + pulseParsed.TotalTokens, afterFiveHour.ResetTimeUtc, lastCleanedId, allCleanupsOk, pool);
                return new PoolStepResult(pool, PulseEngineStatus.PulseFailed, msg, true, next, st, assessment, stepsExecuted > 0 ? delta : null, cumulativeTokens + pulseParsed.TotalTokens, lastCleanedId, allCleanupsOk, latestSnapshot);
            }

            cumulativeTokens += pulseParsed.TotalTokens;

            stepsExecuted++;
            if (config.PostPulseSettleDelayMs > 0 && ReferenceEquals(_timeProvider, TimeProvider.System))
            {
                await Task.Delay(config.PostPulseSettleDelayMs, cancellationToken).ConfigureAwait(false);
            }

            // Re-leer agy usage --json (fail-closed si falla la medición post-pulso)
            afterUtc = _timeProvider.GetUtcNow();
            var (readSnap, afterUsageErr) = await FetchUsageAsync(afterUtc, config.AntigravityPlanFallbackLabel, cancellationToken).ConfigureAwait(false);
            var readFiveHour = pool == PoolTarget.Gemini ? readSnap?.GeminiFiveHour : readSnap?.ThirdPartyFiveHour;
            var readWeekly = pool == PoolTarget.Gemini ? readSnap?.GeminiWeekly : readSnap?.ThirdPartyWeekly;

            if (readSnap is null || readFiveHour is null)
            {
                var next = afterUtc + PassiveBackoff;
                var errMsg = $"{label}: pulso ejecutado, pero falló medición post-pulso (fail-closed): {afterUsageErr ?? "bucket ausente"}.";
                var st = poolState with { LastStatus = PulseEngineStatus.PulseFailed, LastStatusMessage = errMsg, LastPulseUtc = afterUtc, NextScheduledCheckUtc = next };
                AppendLedger(afterUtc, "POST_PULSE_VERIFY_FAILED", PulseEngineStatus.PulseFailed, errMsg, billing.Reason, beforeFraction, null, null, weekly.RemainingFraction, cumulativeTokens, null, lastCleanedId, allCleanupsOk, pool);
                return new PoolStepResult(pool, PulseEngineStatus.PulseFailed, errMsg, true, next, st, assessment, null, cumulativeTokens, lastCleanedId, allCleanupsOk, latestSnapshot);
            }

            latestSnapshot = readSnap;
            afterFiveHour = readFiveHour;
            afterWeekly = readWeekly;
            delta = Math.Max(0.0, beforeFraction - afterFiveHour.RemainingFraction);
            clockStarted = afterFiveHour.ResetTimeUtc.HasValue && afterFiveHour.ResetTimeUtc.Value > afterUtc;

            if (delta > config.MaxAllowedDeltaFraction)
            {
                var next = afterUtc + PassiveBackoff;
                var reason = $"{label}: disyuntor activado por consumo {delta:P2} (> tope {config.MaxAllowedDeltaFraction:P2}).";
                var st = poolState with
                {
                    LastStatus = PulseEngineStatus.CircuitBreakerTripped,
                    LastStatusMessage = reason,
                    LastPulseUtc = afterUtc,
                    NextScheduledCheckUtc = next,
                    CircuitBreakerTripped = true,
                    CircuitBreakerReason = reason
                };
                AppendLedger(afterUtc, "CIRCUIT_BREAKER_TRIPPED", PulseEngineStatus.CircuitBreakerTripped, reason, billing.Reason, beforeFraction, afterFiveHour.RemainingFraction, delta, afterWeekly?.RemainingFraction, cumulativeTokens, afterFiveHour.ResetTimeUtc, lastCleanedId, allCleanupsOk, pool);
                return new PoolStepResult(pool, PulseEngineStatus.CircuitBreakerTripped, reason, true, next, st, SprintWindowAdvisor.Assess(afterFiveHour, afterUtc, config.SweetSpotMinutesThreshold), delta, cumulativeTokens, lastCleanedId, allCleanupsOk, latestSnapshot);
            }

            if (clockStarted && delta >= targetTolerance)
            {
                break;
            }
        }

        var afterAssessment = SprintWindowAdvisor.Assess(afterFiveHour, afterUtc, config.SweetSpotMinutesThreshold);

        if (!clockStarted || delta <= 0.00005)
        {
            var next = afterUtc + PassiveBackoff;
            var unverifiedMsg = $"{label}: pulso ejecutado ({stepsExecuted}p, {cumulativeTokens} tok), pero el contador 5h no confirmó arranque (delta {delta:P2}).";
            var failState = poolState with
            {
                LastStatus = PulseEngineStatus.PulseFailed,
                LastStatusMessage = unverifiedMsg,
                LastPulseUtc = afterUtc,
                NextScheduledCheckUtc = next
            };
            AppendLedger(afterUtc, "PULSE_RESET_NOT_VERIFIED", PulseEngineStatus.PulseFailed, unverifiedMsg, billing.Reason, beforeFraction, afterFiveHour.RemainingFraction, delta, afterWeekly?.RemainingFraction, cumulativeTokens, afterFiveHour.ResetTimeUtc, lastCleanedId, allCleanupsOk, pool);
            return new PoolStepResult(pool, PulseEngineStatus.PulseFailed, unverifiedMsg, true, next, failState, afterAssessment, delta, cumulativeTokens, lastCleanedId, allCleanupsOk, latestSnapshot);
        }

        var nextSchedule = ComputeNextCheckFromWindow(afterFiveHour, config, afterUtc);
        var successMsg = $"{label}: pulso calibrado OK ({delta:P2}, {stepsExecuted}p, {cumulativeTokens} tok). {afterAssessment.Headline}";
        var okState = poolState with
        {
            LastStatus = PulseEngineStatus.PulsedSuccessfully,
            LastStatusMessage = successMsg,
            LastPulseUtc = afterUtc,
            NextScheduledCheckUtc = nextSchedule,
            CircuitBreakerTripped = false,
            CircuitBreakerReason = null
        };
        AppendLedger(afterUtc, "PULSE_SUCCEEDED", PulseEngineStatus.PulsedSuccessfully, successMsg, billing.Reason, beforeFraction, afterFiveHour.RemainingFraction, delta, afterWeekly?.RemainingFraction, cumulativeTokens, afterFiveHour.ResetTimeUtc, lastCleanedId, allCleanupsOk, pool);
        return new PoolStepResult(pool, PulseEngineStatus.PulsedSuccessfully, successMsg, true, nextSchedule, okState, afterAssessment, delta, cumulativeTokens, lastCleanedId, allCleanupsOk, latestSnapshot);
    }

    // Snapshots parciales -> fusiona grupos Antigravity + Codex y planes sin conservar planes obsoletos -> snapshot
    private static QuotaSnapshot? MergeQuotaSnapshots(
        QuotaSnapshot? agySnapshot,
        CodexTelemetrySnapshot? codexTelemetry,
        CodexBillingGuardResult? codexBilling,
        QuotaSnapshot? previousSnapshot,
        DateTimeOffset nowUtc)
    {
        var groups = new List<QuotaGroup>();

        if (agySnapshot is not null)
        {
            groups.AddRange(agySnapshot.Groups.Where(g => !IsCodexGroup(g)));
        }
        else if (previousSnapshot is not null)
        {
            groups.AddRange(previousSnapshot.Groups.Where(g => !IsCodexGroup(g)));
        }

        if (codexTelemetry is not null && codexTelemetry.RateLimitsReadSucceeded)
        {
            var codexBuckets = new List<QuotaBucket>();
            if (codexTelemetry.ToFiveHourBucket() is { } c5) codexBuckets.Add(c5);
            if (codexTelemetry.ToWeeklyBucket() is { } cw) codexBuckets.Add(cw);
            if (codexBuckets.Count > 0)
            {
                groups.Add(new QuotaGroup("Codex (OpenAI)", $"Plan {codexTelemetry.ToPlanInfo().PlanName}", codexBuckets));
            }
        }
        else if (codexBilling is not { IsAllowed: false } && previousSnapshot is not null)
        {
            groups.AddRange(previousSnapshot.Groups.Where(IsCodexGroup));
        }

        var agyPlan = agySnapshot?.AntigravityPlan ?? previousSnapshot?.AntigravityPlan;
        ProviderPlanInfo? codexPlan;
        if (codexTelemetry is not null)
        {
            codexPlan = codexTelemetry.ToPlanInfo();
        }
        else if (codexBilling is { IsAllowed: false })
        {
            codexPlan = new ProviderPlanInfo(
                ProviderKind.Codex,
                "Codex (OpenAI)",
                codexBilling.Reason == BillingBlockReason.BlockedCodexApiKeyEnvDetected ? "API Key (Bloqueado)" : "Sin sesión / Bloqueado",
                "blocked",
                IsActiveSubscription: false,
                IsAutoDetected: true,
                "CodexBillingGuard");
        }
        else
        {
            codexPlan = previousSnapshot?.CodexPlan;
        }

        if (groups.Count == 0 && agyPlan is null && codexPlan is null)
        {
            return null;
        }

        var status = agySnapshot?.Status ?? (codexTelemetry?.RateLimitsReadSucceeded == true ? "SUCCESS" : previousSnapshot?.Status ?? "SUCCESS");
        return new QuotaSnapshot(nowUtc, status, groups, agyPlan, codexPlan);
    }

    // Estado previo Codex y bucket 5h -> detecta cooldown de 5h solo tras pulso exitoso -> booleano
    private static bool IsCodexPulseCooldownActive(PoolRuntimeState codexState, QuotaBucket fiveHour, DateTimeOffset nowUtc)
    {
        if (!codexState.LastPulseUtc.HasValue ||
            codexState.LastStatus is not (PulseEngineStatus.PulsedSuccessfully or PulseEngineStatus.WaitingForReset))
        {
            return false;
        }

        var elapsed = nowUtc - codexState.LastPulseUtc.Value;
        if (elapsed < TimeSpan.Zero || elapsed >= TimeSpan.FromHours(5))
        {
            return false;
        }

        return !fiveHour.ResetTimeUtc.HasValue || fiveHour.ResetTimeUtc.Value > nowUtc;
    }

    private static bool IsCodexGroup(QuotaGroup group) =>
        group.Buckets.Any(b => b.Id.StartsWith("codex-", StringComparison.OrdinalIgnoreCase));

    private void AppendLedger(
        DateTimeOffset timestampUtc,
        string eventType,
        PulseEngineStatus status,
        string message,
        BillingBlockReason billingReason,
        double? beforeFraction,
        double? afterFraction,
        double? deltaFraction,
        double? weeklyFraction,
        int? totalTokens,
        DateTimeOffset? resetUtc,
        string? cleanedId,
        bool? cleanupOk,
        PoolTarget pool)
    {
        _ledger.Append(new PulseLedgerEntry(
            timestampUtc,
            eventType,
            status,
            message,
            billingReason,
            beforeFraction,
            afterFraction,
            deltaFraction,
            weeklyFraction,
            totalTokens,
            resetUtc,
            cleanedId,
            cleanupOk,
            pool));
    }

    private async Task<(QuotaSnapshot? Snapshot, string? Error)> FetchUsageAsync(
        DateTimeOffset nowUtc,
        string fallbackPlanLabel,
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

        var parsed = AgyUsageParser.ParseUsageJson(cliResult.StandardOutput, nowUtc, fallbackPlanLabel);
        return parsed.Success ? (parsed.Snapshot, null) : (null, parsed.ErrorMessage);
    }

    private static DateTimeOffset ComputeNextGlobalCheck(
        PoolRuntimeState geminiState,
        PoolRuntimeState claudeState,
        PoolRuntimeState codexState,
        QuotaPulseConfig config,
        PoolTarget target,
        bool codexActive,
        DateTimeOffset nowUtc)
    {
        var candidates = new List<DateTimeOffset>();
        if ((target is PoolTarget.Gemini or PoolTarget.All) && config.GeminiPoolEnabled && geminiState.NextScheduledCheckUtc.HasValue)
        {
            candidates.Add(geminiState.NextScheduledCheckUtc.Value);
        }

        if ((target is PoolTarget.Claude or PoolTarget.All) && config.ClaudePoolEnabled && claudeState.NextScheduledCheckUtc.HasValue)
        {
            candidates.Add(claudeState.NextScheduledCheckUtc.Value);
        }

        if (codexActive && (target is PoolTarget.Codex or PoolTarget.All) && config.CodexPoolEnabled && codexState.NextScheduledCheckUtc.HasValue)
        {
            candidates.Add(codexState.NextScheduledCheckUtc.Value);
        }

        return candidates.Count > 0 ? candidates.Min() : nowUtc + PassiveBackoff;
    }

    // Resultados de todos los pools -> calcula estado agregado priorizando seguridad y pulsos -> PulseEngineStatus
    private static PulseEngineStatus ResolveAggregateStatus(
        PoolTarget target,
        PoolStepResult? gemini,
        PoolStepResult? claude,
        PoolStepResult? codex,
        bool codexActive)
    {
        if (target == PoolTarget.Codex && codex is not null) return codex.Status;
        if (target == PoolTarget.Claude && claude is not null) return claude.Status;
        if (target == PoolTarget.Gemini && gemini is not null) return gemini.Status;

        var active = new[] { gemini, claude, codexActive ? codex : null }.Where(x => x is not null).Cast<PoolStepResult>().ToList();
        if (active.Count == 0) return PulseEngineStatus.Unknown;

        if (active.Any(r => r.Status == PulseEngineStatus.CircuitBreakerTripped)) return PulseEngineStatus.CircuitBreakerTripped;
        if (active.Any(r => r.Status == PulseEngineStatus.PulsedSuccessfully)) return PulseEngineStatus.PulsedSuccessfully;
        if (active.Any(r => r.Status == PulseEngineStatus.PausedBilling)) return PulseEngineStatus.PausedBilling;
        if (active.All(r => r.Status == PulseEngineStatus.PausedSubscription)) return PulseEngineStatus.PausedSubscription;
        if (active.Any(r => r.Status == PulseEngineStatus.PulseFailed)) return PulseEngineStatus.PulseFailed;

        return gemini?.Status ?? claude?.Status ?? codex?.Status ?? PulseEngineStatus.Unknown;
    }

    // Resultados por pool -> arma mensaje resumen legible para UI/CLI -> texto agregado
    private static string BuildAggregateMessage(
        PoolTarget target,
        PoolStepResult? gemini,
        PoolStepResult? claude,
        PoolStepResult? codex,
        bool codexActive)
    {
        if (target == PoolTarget.Codex && codex is not null) return codex.Message;
        if (target == PoolTarget.Claude && claude is not null) return claude.Message;
        if (target == PoolTarget.Gemini && gemini is not null) return gemini.Message;

        var active = new[] { gemini, claude, codexActive ? codex : null }.Where(x => x is not null).Cast<PoolStepResult>().ToList();
        if (active.Count > 0 && active.All(r => r.Status == PulseEngineStatus.PausedBilling))
        {
            return active[0].Message;
        }

        if (active.Count > 0 && active.All(r => r.Status == PulseEngineStatus.PausedSubscription))
        {
            return active[0].Message;
        }

        var parts = new List<string>();
        if (gemini is not null) parts.Add($"Gemini: {gemini.Status}");
        if (claude is not null) parts.Add($"Claude: {claude.Status}");
        if (codexActive && codex is not null) parts.Add($"Codex: {codex.Status}");

        return parts.Count > 0 ? string.Join(" | ", parts) : "Evaluación completada.";
    }

    private static DateTimeOffset ComputeNextCheckFromWindow(
        QuotaBucket fiveHour,
        QuotaPulseConfig config,
        DateTimeOffset nowUtc)
    {
        if (fiveHour.ResetTimeUtc.HasValue && fiveHour.ResetTimeUtc.Value > nowUtc)
        {
            return fiveHour.ResetTimeUtc.Value.AddSeconds(config.GraceBufferSeconds);
        }

        return nowUtc + TimeSpan.FromMinutes(5);
    }

    private static PulseEngineStatus DeterminePassiveStatus(
        PoolRuntimeState state,
        QuotaPulseConfig config,
        bool poolEnabled,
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

        if (!config.AutoPulseEnabled || !poolEnabled)
        {
            return PulseEngineStatus.PausedAutoDisabled;
        }

        return assessment.IsWindowTicking ? PulseEngineStatus.WaitingForReset : state.LastStatus;
    }

    // Hora local actual y configuración -> evalúa franja horaria (incluso cruce de medianoche) -> booleano
    public static bool IsWithinLocalSchedule(DateTimeOffset nowUtc, QuotaPulseConfig config)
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
}
