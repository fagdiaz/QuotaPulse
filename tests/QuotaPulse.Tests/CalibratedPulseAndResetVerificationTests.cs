using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Pulse;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using Xunit;

namespace QuotaPulse.Tests;

public sealed class CalibratedPulseAndResetVerificationTests
{
    private sealed class SequenceCodexRunner : ICodexCliRunner
    {
        private readonly Queue<CodexTelemetrySnapshot> _telemetry;
        public List<int> PulseSteps { get; } = [];

        public SequenceCodexRunner(IEnumerable<CodexTelemetrySnapshot> snapshots) =>
            _telemetry = new Queue<CodexTelemetrySnapshot>(snapshots);

        public Task<CodexTelemetrySnapshot> ReadTelemetryAsync(TimeSpan timeout, CancellationToken cancellationToken = default) =>
            Task.FromResult(_telemetry.Count > 1 ? _telemetry.Dequeue() : _telemetry.Peek());

        public Task<AgyCliResult> RunMinimalPulseAsync(string modelId, int timeoutSeconds, CancellationToken cancellationToken = default)
        {
            PulseSteps.Add(1);
            return Task.FromResult(new AgyCliResult(0, "{\"type\":\"turn.completed\"}", string.Empty, false, TimeSpan.FromMilliseconds(5)));
        }

        public Task<AgyCliResult> RunCalibratedPulseAsync(string modelId, int timeoutSeconds, int targetPercent, int stepIndex, CancellationToken cancellationToken = default)
        {
            PulseSteps.Add(stepIndex);
            return Task.FromResult(new AgyCliResult(0, "{\"type\":\"turn.completed\"}", string.Empty, false, TimeSpan.FromMilliseconds(5)));
        }
    }

    [Fact]
    public async Task Spec009_Antigravity101PercentDelta_SucceedsWithoutFalseCircuitBreakerTrip()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 15, 11, 50, 0, TimeSpan.Zero);
        var newReset = now.AddHours(5);
        var runner = new FakeAgyCliRunner();
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-101", totalTokens: 14229));
        runner.EnqueueSuccess("Deleted");
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.9899333119392395, newReset));

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var engine = new PulseEngine(runner, new BillingAndSubscriptionGuard(probe), new AppConfigStore(sandbox.DataDir), new PulseStateStore(sandbox.DataDir), new RotatedJsonlLedger(sandbox.DataDir), new FakeTimeProvider(now));

        var result = await engine.EvaluateAsync(target: PoolTarget.Gemini);

        Assert.Equal(PulseEngineStatus.PulsedSuccessfully, result.Status);
        Assert.False(result.GeminiState?.CircuitBreakerTripped);
        Assert.Equal(4, runner.Invocations.Count); // 1 solo paso calibrado alcanzó ~1.01%
        Assert.Equal(newReset.AddSeconds(35), result.NextCheckUtc);
    }

    [Fact]
    public async Task Spec009_AntigravityCalibration_RunsSecondStepUntilOnePercentReached_AndCleansBothChats()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var newReset = now.AddHours(5);
        var runner = new FakeAgyCliRunner();

        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        // Paso 1: solo consumió 0.40% -> necesita Paso 2 para llegar a ~1%
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-step-1", totalTokens: 6000));
        runner.EnqueueSuccess("Deleted 1");
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.996, newReset));
        // Paso 2: llega a 1.05% acumulado -> detiene calibración
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-step-2", totalTokens: 8500));
        runner.EnqueueSuccess("Deleted 2");
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.9895, newReset));

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var engine = new PulseEngine(runner, new BillingAndSubscriptionGuard(probe), new AppConfigStore(sandbox.DataDir), new PulseStateStore(sandbox.DataDir), new RotatedJsonlLedger(sandbox.DataDir), new FakeTimeProvider(now));

        var result = await engine.EvaluateAsync(target: PoolTarget.Gemini);

        Assert.Equal(PulseEngineStatus.PulsedSuccessfully, result.Status);
        Assert.Equal(14500, result.PulseTokens);
        Assert.True(result.CleanupSucceeded);
        Assert.Equal(7, runner.Invocations.Count);
        Assert.Contains(AgyCommandBuilder.MinimalPulsePrompt, runner.Invocations[1]);
        Assert.Contains(AgyCommandBuilder.CalibratedPulsePrompt, runner.Invocations[4]);
    }

    [Fact]
    public async Task Spec009_AntigravityClockNotStartedAfterMaxSteps_ReportsPulseFailedAndLogsUnverified()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var runner = new FakeAgyCliRunner();

        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        for (var i = 1; i <= 3; i++)
        {
            runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson($"conv-stuck-{i}", totalTokens: 100));
            runner.EnqueueSuccess("Deleted");
            runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null)); // sigue en 100% sin resetTime
        }

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var ledger = new RotatedJsonlLedger(sandbox.DataDir);
        var engine = new PulseEngine(runner, new BillingAndSubscriptionGuard(probe), new AppConfigStore(sandbox.DataDir), new PulseStateStore(sandbox.DataDir), ledger, new FakeTimeProvider(now));

        var result = await engine.EvaluateAsync(target: PoolTarget.Gemini);

        Assert.Equal(PulseEngineStatus.PulseFailed, result.Status);
        Assert.Equal("PULSE_RESET_NOT_VERIFIED", ledger.ReadRecent(1)[0].EventType);
    }

    [Fact]
    public async Task Spec009_AntigravityBillingLockFlipsMidCalibration_AbortsBeforeStepTwoFailClosed()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var newReset = now.AddHours(5);
        var runner = new FakeAgyCliRunner();

        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        runner.Enqueue(_ =>
        {
            // Simula que el usuario activa créditos pagos mientras corría el Paso 1
            File.WriteAllText(sandbox.IdeConfigPath, """{"userSettings":{"useAiCredits":true}}""");
            return new AgyCliResult(0, TempTestSandbox.BuildPulseJson("conv-mid-1", totalTokens: 500), string.Empty, false, TimeSpan.FromMilliseconds(5));
        });
        runner.EnqueueSuccess("Deleted");
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.997, newReset));

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var engine = new PulseEngine(runner, new BillingAndSubscriptionGuard(probe), new AppConfigStore(sandbox.DataDir), new PulseStateStore(sandbox.DataDir), new RotatedJsonlLedger(sandbox.DataDir), new FakeTimeProvider(now));

        var result = await engine.EvaluateAsync(target: PoolTarget.Gemini);

        Assert.Equal(PulseEngineStatus.PausedBilling, result.GeminiState?.LastStatus);
        Assert.Equal(4, runner.Invocations.Count); // Jamás ejecutó Paso 2 tras detectarse useAiCredits=true
    }

    [Fact]
    public async Task Spec009_CodexCalibration_StepsFromZeroToOnePercent_AndStopsOnceClockVerified()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var codexAuth = Path.Combine(sandbox.RootDir, "auth.json");
        File.WriteAllText(codexAuth, """{"auth_mode":"chatgpt","OPENAI_API_KEY":null}""");

        var idle = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 0, 300, now.AddMinutes(-1), 30, 10080, now.AddDays(4));
        var afterStep1StillZero = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 0, 300, now.AddHours(5), 30, 10080, now.AddDays(4));
        var afterStep2OnePct = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 1, 300, now.AddHours(5), 30, 10080, now.AddDays(4));

        var codexRunner = new SequenceCodexRunner([idle, afterStep1StillZero, afterStep2OnePct]);
        var agyRunner = new FakeAgyCliRunner();
        var agyGuard = new BillingAndSubscriptionGuard(new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null));
        var codexGuard = new CodexBillingGuard(new FileSystemCodexBillingProbe(codexAuth, _ => null));

        var engine = new PulseEngine(agyRunner, agyGuard, new AppConfigStore(sandbox.DataDir), new PulseStateStore(sandbox.DataDir), new RotatedJsonlLedger(sandbox.DataDir), new FakeTimeProvider(now), codexRunner, codexGuard);
        var result = await engine.EvaluateAsync(target: PoolTarget.Codex);

        Assert.Equal(PulseEngineStatus.PulsedSuccessfully, result.Status);
        Assert.Equal([1, 2], codexRunner.PulseSteps);
        Assert.Equal(0.01, result.MeasuredDeltaFraction);
    }

    [Fact]
    public async Task Spec009_CodexRemainsAtZeroAfterMaxSteps_ReportsResetNotVerifiedWithoutFalseSuccess()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var codexAuth = Path.Combine(sandbox.RootDir, "auth.json");
        File.WriteAllText(codexAuth, """{"auth_mode":"chatgpt","OPENAI_API_KEY":null}""");

        var stillZero = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 0, 300, now.AddHours(5), 30, 10080, now.AddDays(4));
        var codexRunner = new SequenceCodexRunner([stillZero, stillZero, stillZero, stillZero]);
        var ledger = new RotatedJsonlLedger(sandbox.DataDir);
        var agyGuard = new BillingAndSubscriptionGuard(new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null));
        var codexGuard = new CodexBillingGuard(new FileSystemCodexBillingProbe(codexAuth, _ => null));

        var engine = new PulseEngine(new FakeAgyCliRunner(), agyGuard, new AppConfigStore(sandbox.DataDir), new PulseStateStore(sandbox.DataDir), ledger, new FakeTimeProvider(now), codexRunner, codexGuard);
        var result = await engine.EvaluateAsync(target: PoolTarget.Codex);

        Assert.Equal(PulseEngineStatus.PulseFailed, result.Status);
        Assert.Equal([1, 2, 3], codexRunner.PulseSteps);
        Assert.Equal("CODEX_RESET_NOT_VERIFIED", ledger.ReadRecent(1)[0].EventType);
    }

    [Fact]
    public void Spec009_ConfigNormalize_ClampsCalibratedTargetsAndAlwaysKeepsBreakerAboveTarget()
    {
        var cfg = new QuotaPulseConfig
        {
            TargetPulseFraction = 0.025,
            MaxAllowedDeltaFraction = 0.01, // menor al target -> debe subirse automáticamente
            CodexTargetPulsePercent = 3,
            CodexMaxAllowedDeltaPercent = 2, // menor al target -> debe subirse a >= 4
            MaxCalibrationStepsPerPulse = 99
        }.Normalize();

        Assert.Equal(0.025, cfg.TargetPulseFraction, 4);
        Assert.True(cfg.MaxAllowedDeltaFraction >= 0.03);
        Assert.Equal(3, cfg.CodexTargetPulsePercent);
        Assert.True(cfg.CodexMaxAllowedDeltaPercent >= 4);
        Assert.Equal(QuotaPulseConfig.HardMaxCalibrationSteps, cfg.MaxCalibrationStepsPerPulse);
    }

    [Fact]
    public async Task Spec009_StepTwoTimeoutAfterPartialStepOne_RemeasuresAndTripsBreakerOrFailsClosed()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
        var newReset = now.AddHours(5);
        var runner = new FakeAgyCliRunner();

        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        // Paso 1: 0.40% -> sigue al Paso 2
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-p1-01", totalTokens: 6000));
        runner.EnqueueSuccess("Deleted 1");
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.996, newReset));
        // Paso 2: falla por timeout pero quemó 3.5% total -> debe re-medir y disparar disyuntor fail-closed
        runner.EnqueueFailure(exitCode: -1, stderr: "timeout", timedOut: true);
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.965, newReset));

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var engine = new PulseEngine(runner, new BillingAndSubscriptionGuard(probe), new AppConfigStore(sandbox.DataDir), new PulseStateStore(sandbox.DataDir), new RotatedJsonlLedger(sandbox.DataDir), new FakeTimeProvider(now));

        var result = await engine.EvaluateAsync(target: PoolTarget.Gemini);

        Assert.Equal(PulseEngineStatus.CircuitBreakerTripped, result.Status);
        Assert.True(result.GeminiState?.CircuitBreakerTripped);
    }

    [Fact]
    public void Spec009_GeminiDefaultUsesNeonLowAndTwelveSecondSettleDelay_ToAvoidTransientHoldRebound()
    {
        var cfg = new QuotaPulseConfig().Normalize();
        Assert.Equal("gemini-4-neon-low", cfg.GeminiPulseModelId);
        Assert.Equal(12000, cfg.PostPulseSettleDelayMs);

        var step1 = AgyCommandBuilder.BuildCalibratedPulseArgs(cfg.GeminiPulseModelId, 45, 0.01, stepIndex: 1);
        var step2 = AgyCommandBuilder.BuildCalibratedPulseArgs(cfg.GeminiPulseModelId, 45, 0.01, stepIndex: 2);
        Assert.Contains(AgyCommandBuilder.MinimalPulsePrompt, step1);
        Assert.Contains(AgyCommandBuilder.CalibratedPulsePrompt, step2);

        var claudeStep1 = AgyCommandBuilder.BuildCalibratedPulseArgs(cfg.ClaudePulseModelId, 45, 0.01, stepIndex: 1);
        Assert.Contains(AgyCommandBuilder.CalibratedPulsePrompt, claudeStep1);
    }
}
