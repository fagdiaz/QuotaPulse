using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Pulse;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using Xunit;

namespace QuotaPulse.Tests;

internal sealed class FakeTimeProvider : TimeProvider
{
    private DateTimeOffset _utcNow;

    public FakeTimeProvider(DateTimeOffset initialUtc) => _utcNow = initialUtc;

    public override DateTimeOffset GetUtcNow() => _utcNow;

    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
}

internal sealed class FakeAgyCliRunner : IAgyCliRunner
{
    private readonly Queue<Func<IReadOnlyList<string>, AgyCliResult>> _handlers = new();
    public List<IReadOnlyList<string>> Invocations { get; } = [];

    public void Enqueue(Func<IReadOnlyList<string>, AgyCliResult> handler) => _handlers.Enqueue(handler);

    public void EnqueueSuccess(string stdout) =>
        _handlers.Enqueue(_ => new AgyCliResult(0, stdout, string.Empty, false, TimeSpan.FromMilliseconds(5)));

    public void EnqueueFailure(int exitCode = 1, string stderr = "error", bool timedOut = false) =>
        _handlers.Enqueue(_ => new AgyCliResult(exitCode, string.Empty, stderr, timedOut, TimeSpan.FromMilliseconds(5)));

    public Task<AgyCliResult> RunAsync(
        IReadOnlyList<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        Invocations.Add(arguments);
        if (_handlers.Count == 0)
        {
            throw new InvalidOperationException($"Unexpected CLI call: {string.Join(' ', arguments)}");
        }

        return Task.FromResult(_handlers.Dequeue()(arguments));
    }
}

internal sealed class TempTestSandbox : IDisposable
{
    public string RootDir { get; }
    public string IdeConfigPath { get; }
    public string CliSettingsPath { get; }
    public string DataDir { get; }

    public TempTestSandbox()
    {
        RootDir = Path.Combine(Path.GetTempPath(), $"QuotaPulse.Tests.{Guid.NewGuid():N}");
        Directory.CreateDirectory(RootDir);
        IdeConfigPath = Path.Combine(RootDir, "ide_config.json");
        CliSettingsPath = Path.Combine(RootDir, "cli_settings.json");
        DataDir = Path.Combine(RootDir, "appdata");
        WriteSafeConfigs();
    }

    public void WriteSafeConfigs()
    {
        File.WriteAllText(IdeConfigPath, """{"userSettings":{"useAiCredits":false}}""");
        File.WriteAllText(CliSettingsPath, """{"useG1Credits":false}""");
    }

    public static string BuildUsageJson(
        double fiveHourFraction,
        DateTimeOffset? fiveHourResetUtc,
        double weeklyFraction = 0.95,
        DateTimeOffset? weeklyResetUtc = null,
        bool fiveHourDisabled = false,
        string status = "SUCCESS")
    {
        var reset5h = fiveHourResetUtc.HasValue ? $"\"reset_time\":\"{fiveHourResetUtc.Value:O}\"," : string.Empty;
        var resetW = (weeklyResetUtc ?? DateTimeOffset.UtcNow.AddDays(6)).ToString("O");
        var disabledProp = fiveHourDisabled ? "\"disabled\":true," : string.Empty;

        return $$"""
        {
          "status": "{{status}}",
          "command": {
            "name": "usage",
            "data": {
              "groups": [
                {
                  "name": "Gemini Models",
                  "description": "Gemini 4 family",
                  "buckets": [
                    {
                      "id": "gemini-weekly",
                      "name": "Weekly Limit Remaining",
                      "window": "weekly",
                      "remaining_fraction": {{weeklyFraction.ToString(System.Globalization.CultureInfo.InvariantCulture)}},
                      "reset_time": "{{resetW}}",
                      "description": "weekly"
                    },
                    {
                      "id": "gemini-5h",
                      "name": "Five Hour Limit Remaining",
                      "window": "5h",
                      {{disabledProp}}
                      {{reset5h}}
                      "remaining_fraction": {{fiveHourFraction.ToString(System.Globalization.CultureInfo.InvariantCulture)}},
                      "description": "5h"
                    }
                  ]
                },
                {
                  "name": "Claude and GPT models",
                  "description": "3P family",
                  "buckets": [
                    {
                      "id": "3p-weekly",
                      "name": "Weekly Limit Remaining",
                      "window": "weekly",
                      "remaining_fraction": 0,
                      "reset_time": "{{resetW}}",
                      "description": "0%"
                    },
                    {
                      "id": "3p-5h",
                      "name": "Five Hour Limit Remaining",
                      "window": "5h",
                      "disabled": true,
                      "remaining_fraction": 1,
                      "description": "disabled"
                    }
                  ]
                }
              ]
            }
          }
        }
        """;
    }

    public static string BuildPulseJson(string conversationId, int totalTokens = 42, string status = "SUCCESS") =>
        "{\"conversation_id\":\"" + conversationId + "\",\"status\":\"" + status + "\",\"response\":\"OK\",\"usage\":{\"total_tokens\":" + totalTokens + "}}";

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(RootDir))
            {
                Directory.Delete(RootDir, recursive: true);
            }
        }
        catch
        {
            // Limpieza best-effort en directorio temporal.
        }
    }
}

public sealed class PulseEngineAndBillingGuardTests
{
    [Fact]
    public async Task AC01_ActiveFiveHourWindow_DoesNotFirePulseAndSchedulesResetPlusBuffer()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var reset = now.AddHours(4);
        var runner = new FakeAgyCliRunner();
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.97, reset));

        var engine = CreateEngine(sandbox, runner, now);
        var result = await engine.EvaluateAsync();

        Assert.Equal(PulseEngineStatus.WaitingForReset, result.Status);
        Assert.False(result.PulseFired);
        Assert.Single(runner.Invocations); // Solo 'agy usage --json', cero '--print'
        Assert.Equal(reset.AddSeconds(35), result.NextCheckUtc);
    }

    [Theory]
    [InlineData("""{"userSettings":{"useAiCredits":true}}""", """{"useG1Credits":false}""", null, BillingBlockReason.BlockedIdePaidCreditsEnabled)]
    [InlineData("""{"userSettings":{"useAiCredits":false}}""", """{"useG1Credits":true}""", null, BillingBlockReason.BlockedCliPaidCreditsEnabled)]
    [InlineData("{corrupt-json", """{"useG1Credits":false}""", null, BillingBlockReason.BlockedIdeConfigCorrupted)]
    [InlineData("""{"userSettings":{"useAiCredits":false}}""", "{corrupt-json", null, BillingBlockReason.BlockedCliSettingsCorrupted)]
    [InlineData("""{"userSettings":{"useAiCredits":false}}""", """{"useG1Credits":false}""", "GEMINI_API_KEY", BillingBlockReason.BlockedPaidApiKeyEnvDetected)]
    public async Task AC02_PaidCreditsOrCorruptConfigOrApiKey_FailsClosedWithZeroCliCalls(
        string ideJson,
        string cliJson,
        string? activeEnvVar,
        BillingBlockReason expectedReason)
    {
        using var sandbox = new TempTestSandbox();
        File.WriteAllText(sandbox.IdeConfigPath, ideJson);
        File.WriteAllText(sandbox.CliSettingsPath, cliJson);

        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var runner = new FakeAgyCliRunner();
        var engine = CreateEngine(
            sandbox,
            runner,
            now,
            envReader: key => string.Equals(key, activeEnvVar, StringComparison.Ordinal) ? "dummy-flag" : null);

        // Incluso forceManualPulse = true JAMÁS puede saltarse el escudo de créditos pagos
        var result = await engine.EvaluateAsync(forceManualPulse: true);

        Assert.Equal(PulseEngineStatus.PausedBilling, result.Status);
        Assert.Equal(expectedReason, result.BillingResult.Reason);
        Assert.False(result.PulseFired);
        Assert.Empty(runner.Invocations);
    }

    [Fact]
    public async Task AC03_InactiveOrDisabledSubscription_PausesWithoutPulsing()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var runner = new FakeAgyCliRunner();
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null, fiveHourDisabled: true));

        var engine = CreateEngine(sandbox, runner, now);
        var result = await engine.EvaluateAsync();

        Assert.Equal(PulseEngineStatus.PausedSubscription, result.Status);
        Assert.Equal(BillingBlockReason.BlockedSubscriptionInactive, result.BillingResult.Reason);
        Assert.False(result.PulseFired);
        Assert.Single(runner.Invocations);
    }

    [Fact]
    public async Task AC04_WeeklyQuotaAtOrBelowReserveFloor_PausesWithoutPulsing()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var runner = new FakeAgyCliRunner();
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null, weeklyFraction: 0.14));

        var engine = CreateEngine(sandbox, runner, now);
        var result = await engine.EvaluateAsync();

        Assert.Equal(PulseEngineStatus.PausedWeeklyFloor, result.Status);
        Assert.False(result.PulseFired);
        Assert.Single(runner.Invocations);
    }

    [Fact]
    public async Task AC05_IdleWindow_FiresMinimalPulseWithNoCreditsHardlockAndCleansConversation()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var newReset = now.AddHours(5);
        var runner = new FakeAgyCliRunner();

        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-pulse-001", totalTokens: 38));
        runner.EnqueueSuccess("Deleted 1 conversation.");
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.9899, newReset));

        var engine = CreateEngine(sandbox, runner, now);
        var result = await engine.EvaluateAsync();

        Assert.Equal(PulseEngineStatus.PulsedSuccessfully, result.Status);
        Assert.True(result.PulseFired);
        Assert.True(result.CleanupSucceeded);
        Assert.Equal("conv-pulse-001", result.CleanedConversationId);
        Assert.Equal(38, result.PulseTokens);
        Assert.NotNull(result.MeasuredDeltaFraction);
        Assert.InRange(result.MeasuredDeltaFraction!.Value, 0.0095, 0.03);
        Assert.Equal(newReset.AddSeconds(35), result.NextCheckUtc);

        // Verificar que la llamada #2 inyectó el candado duro --settings {"useG1Credits":false}
        Assert.Equal(4, runner.Invocations.Count);
        var pulseArgs = runner.Invocations[1];
        Assert.Contains("--settings", pulseArgs);
        Assert.Contains(AgyCommandBuilder.HardLockedNoCreditsSettingsJson, pulseArgs);
        Assert.Contains("gemini-4-hydrogen-low", pulseArgs);
        Assert.Equal(["conversations", "clean", "-y", "conv-pulse-001"], runner.Invocations[2]);
    }

    [Fact]
    public async Task AC06_PulseConsumingOverHalfPercent_TripsCircuitBreakerAndBlocksSubsequentAutoRuns()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var runner = new FakeAgyCliRunner();

        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-heavy-001", totalTokens: 5000));
        runner.EnqueueSuccess("Deleted");
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.96, now.AddHours(5))); // 4.0% delta > 3.0%

        var engine = CreateEngine(sandbox, runner, now);
        var first = await engine.EvaluateAsync();

        Assert.Equal(PulseEngineStatus.CircuitBreakerTripped, first.Status);
        Assert.True(first.PulseFired);
        Assert.True(first.MeasuredDeltaFraction > 0.03);

        // Siguiente ciclo automático queda retenido por el disyuntor sin pulsar
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        var second = await engine.EvaluateAsync();
        Assert.Equal(PulseEngineStatus.CircuitBreakerTripped, second.Status);
        Assert.False(second.PulseFired);
    }

    [Fact]
    public async Task AC07_FailedConversationCleanup_QueuesOrphanAndSweepsOnNextCycle()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var newReset = now.AddHours(5);
        var runner = new FakeAgyCliRunner();

        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-orphan-99"));
        runner.EnqueueFailure(exitCode: 1, stderr: "locked");
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.9899, newReset));

        var engine = CreateEngine(sandbox, runner, now);
        var first = await engine.EvaluateAsync();

        Assert.Equal(PulseEngineStatus.PulsedSuccessfully, first.Status);
        Assert.False(first.CleanupSucceeded);
        Assert.Equal(1, first.RemainingOrphans);

        // En el siguiente ciclo (ventana activa), barre el huérfano automáticamente con 0 tokens
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.9899, newReset));
        runner.EnqueueSuccess("Cleaned on retry");
        var second = await engine.EvaluateAsync();

        Assert.Equal(PulseEngineStatus.WaitingForReset, second.Status);
        Assert.Equal(0, second.RemainingOrphans);
    }

    [Fact]
    public void AC08_RotatedJsonlLedger_RotatesCleanlyWhenThresholdExceeded()
    {
        using var sandbox = new TempTestSandbox();
        var ledger = new RotatedJsonlLedger(sandbox.DataDir, maxFileBytes: 1024, maxArchivedFiles: 3);
        var now = DateTimeOffset.UtcNow;

        for (var i = 0; i < 30; i++)
        {
            ledger.Append(new PulseLedgerEntry(
                now.AddMinutes(i),
                "TEST_EVENT",
                PulseEngineStatus.PulsedSuccessfully,
                $"Entrada de prueba número {i} con texto suficiente para forzar rotación acotada.",
                BillingBlockReason.None,
                1.0,
                0.999,
                0.001,
                0.95,
                40,
                now.AddHours(5),
                $"conv-{i}",
                true));
        }

        Assert.True(File.Exists(ledger.LedgerPath));
        Assert.True(File.Exists($"{ledger.LedgerPath}.1"));
        Assert.False(File.Exists($"{ledger.LedgerPath}.4")); // Respetó tope maxArchivedFiles=3
        Assert.NotEmpty(ledger.ReadRecent(10));
    }

    [Fact]
    public void SprintWindowAdvisor_DetectsSweetSpotAndTenPercentCheckpoint()
    {
        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var sweetBucket = new QuotaBucket("gemini-5h", "5h", "5h", 0.99, now.AddMinutes(55), false, "desc");
        var sweet = SprintWindowAdvisor.Assess(sweetBucket, now, sweetSpotMinutesThreshold: 90);
        Assert.True(sweet.IsSweetSpot);
        Assert.True(sweet.IsWindowTicking);
        Assert.False(sweet.IsCheckpointWarning);

        var criticalBucket = new QuotaBucket("gemini-5h", "5h", "5h", 0.08, now.AddHours(2), false, "desc");
        var critical = SprintWindowAdvisor.Assess(criticalBucket, now);
        Assert.True(critical.IsCheckpointWarning);
    }

    private static PulseEngine CreateEngine(
        TempTestSandbox sandbox,
        IAgyCliRunner runner,
        DateTimeOffset initialUtc,
        Func<string, string?>? envReader = null)
    {
        var probe = new FileSystemBillingProbe(
            sandbox.IdeConfigPath,
            sandbox.CliSettingsPath,
            envReader ?? (_ => null));
        var guard = new BillingAndSubscriptionGuard(probe);
        var configStore = new AppConfigStore(sandbox.DataDir);
        var stateStore = new PulseStateStore(sandbox.DataDir);
        var ledger = new RotatedJsonlLedger(sandbox.DataDir);
        return new PulseEngine(runner, guard, configStore, stateStore, ledger, new FakeTimeProvider(initialUtc));
    }
}
