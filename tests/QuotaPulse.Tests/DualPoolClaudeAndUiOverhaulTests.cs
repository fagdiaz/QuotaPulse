using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Pulse;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using Xunit;

namespace QuotaPulse.Tests;

public sealed class DualPoolClaudeAndUiOverhaulTests
{
    private static string BuildDualPoolUsageJson(
        double g5Frac,
        DateTimeOffset? g5Reset,
        double gWeeklyFrac,
        DateTimeOffset gWeeklyReset,
        double c5Frac,
        DateTimeOffset? c5Reset,
        bool c5Disabled,
        double cWeeklyFrac,
        DateTimeOffset cWeeklyReset)
    {
        var inv = System.Globalization.CultureInfo.InvariantCulture;
        var g5ResetProp = g5Reset.HasValue ? $"\"reset_time\":\"{g5Reset.Value:O}\"," : string.Empty;
        var c5ResetProp = c5Reset.HasValue ? $"\"reset_time\":\"{c5Reset.Value:O}\"," : string.Empty;
        var c5DisabledProp = c5Disabled ? "\"disabled\":true," : string.Empty;

        return $$"""
        {
          "status": "SUCCESS",
          "command": {
            "name": "usage",
            "data": {
              "groups": [
                {
                  "name": "Gemini Models",
                  "description": "Gemini 4",
                  "buckets": [
                    {"id":"gemini-weekly","name":"Weekly","window":"weekly","remaining_fraction":{{gWeeklyFrac.ToString(inv)}},"reset_time":"{{gWeeklyReset:O}}","description":"gw"},
                    {"id":"gemini-5h","name":"5h","window":"5h",{{g5ResetProp}}"remaining_fraction":{{g5Frac.ToString(inv)}},"description":"g5"}
                  ]
                },
                {
                  "name": "Claude and GPT models",
                  "description": "Claude",
                  "buckets": [
                    {"id":"3p-weekly","name":"Weekly","window":"weekly","remaining_fraction":{{cWeeklyFrac.ToString(inv)}},"reset_time":"{{cWeeklyReset:O}}","description":"cw"},
                    {"id":"3p-5h","name":"5h","window":"5h",{{c5DisabledProp}}{{c5ResetProp}}"remaining_fraction":{{c5Frac.ToString(inv)}},"description":"c5"}
                  ]
                }
              ]
            }
          }
        }
        """;
    }

    [Fact]
    public async Task DualPool_WhenGeminiTickingAndClaudeIdle_PulsesOnlyClaudeWithSonnetLowAndNoCreditsLock()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 17, 3, 0, 0, TimeSpan.Zero);
        var gReset = now.AddHours(4);
        var cNewReset = now.AddHours(5);

        var runner = new FakeAgyCliRunner();
        runner.EnqueueSuccess(BuildDualPoolUsageJson(0.95, gReset, 0.90, now.AddDays(5), 1.0, null, false, 0.95, now.AddDays(7)));
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-claude-01", totalTokens: 28));
        runner.EnqueueSuccess("Deleted 1 conversation.");
        runner.EnqueueSuccess(BuildDualPoolUsageJson(0.95, gReset, 0.90, now.AddDays(5), 0.9895, cNewReset, false, 0.95, now.AddDays(7)));

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var ledger = new RotatedJsonlLedger(sandbox.DataDir);
        var engine = new PulseEngine(runner, new BillingAndSubscriptionGuard(probe), new AppConfigStore(sandbox.DataDir), new PulseStateStore(sandbox.DataDir), ledger, new FakeTimeProvider(now));

        var result = await engine.EvaluateAsync();

        Assert.Equal(PulseEngineStatus.PulsedSuccessfully, result.Status);
        Assert.True(result.PulseFired);
        Assert.Equal(PulseEngineStatus.WaitingForReset, result.GeminiState?.LastStatus);
        Assert.Equal(PulseEngineStatus.PulsedSuccessfully, result.ClaudeState?.LastStatus);
        Assert.Equal(4, runner.Invocations.Count); // 1 usage + 1 claude pulse + 1 clean + 1 post-usage
        Assert.Contains(AgyCommandBuilder.DefaultClaudePulseModel, runner.Invocations[1]);
        Assert.Contains(AgyCommandBuilder.HardLockedNoCreditsSettingsJson, runner.Invocations[1]);
        Assert.Equal(PoolTarget.Claude, ledger.ReadRecent(1)[0].Pool);
    }

    [Fact]
    public async Task DualPool_WhenClaudeWeeklyUnlockIsSoonerThanGemini_SchedulesExactClaudeWeeklyWakeup()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 17, 2, 0, 0, TimeSpan.Zero);
        var gReset = now.AddHours(4);
        var cWeeklyReset = now.AddMinutes(50); // Claude se desbloquea ANTES que Gemini

        var runner = new FakeAgyCliRunner();
        runner.EnqueueSuccess(BuildDualPoolUsageJson(0.90, gReset, 0.85, now.AddDays(5), 1.0, null, true, 0.0, cWeeklyReset));

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var engine = new PulseEngine(runner, new BillingAndSubscriptionGuard(probe), new AppConfigStore(sandbox.DataDir), new PulseStateStore(sandbox.DataDir), new RotatedJsonlLedger(sandbox.DataDir), new FakeTimeProvider(now));

        var result = await engine.EvaluateAsync();

        Assert.False(result.PulseFired);
        Assert.Equal(PulseEngineStatus.PausedWeeklyFloor, result.ClaudeState?.LastStatus);
        Assert.Equal(cWeeklyReset.AddSeconds(35), result.NextCheckUtc); // Despierta exacto al desbloqueo semanal de Claude
    }

    [Fact]
    public async Task DualPool_IndependentCircuitBreakers_ClaudeTripDoesNotBlockGemini()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 17, 3, 0, 0, TimeSpan.Zero);

        var runner = new FakeAgyCliRunner();
        // 1ra pasada: Gemini activo (skip), Claude idle pero consume 4.0% (> 3.0%) -> dispara disyuntor solo en Claude
        runner.EnqueueSuccess(BuildDualPoolUsageJson(0.90, now.AddHours(3), 0.90, now.AddDays(5), 1.0, null, false, 0.95, now.AddDays(7)));
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-claude-heavy", totalTokens: 4000));
        runner.EnqueueSuccess("Deleted");
        runner.EnqueueSuccess(BuildDualPoolUsageJson(0.90, now.AddHours(3), 0.90, now.AddDays(5), 0.96, now.AddHours(5), false, 0.95, now.AddDays(7)));

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var stateStore = new PulseStateStore(sandbox.DataDir);
        var engine = new PulseEngine(runner, new BillingAndSubscriptionGuard(probe), new AppConfigStore(sandbox.DataDir), stateStore, new RotatedJsonlLedger(sandbox.DataDir), new FakeTimeProvider(now));

        var first = await engine.EvaluateAsync();
        Assert.True(first.ClaudeState?.CircuitBreakerTripped);
        Assert.False(first.GeminiState?.CircuitBreakerTripped);

        // 2da pasada: Gemini queda idle y SÍ puede pulsar aunque el disyuntor de Claude siga abierto
        runner.EnqueueSuccess(BuildDualPoolUsageJson(1.0, null, 0.90, now.AddDays(5), 1.0, null, false, 0.95, now.AddDays(7)));
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-gem-ok", totalTokens: 25));
        runner.EnqueueSuccess("Deleted");
        runner.EnqueueSuccess(BuildDualPoolUsageJson(0.9899, now.AddHours(5), 0.90, now.AddDays(5), 1.0, null, false, 0.95, now.AddDays(7)));

        var second = await engine.EvaluateAsync();
        Assert.Equal(PulseEngineStatus.PulsedSuccessfully, second.GeminiState?.LastStatus);
        Assert.Equal(PulseEngineStatus.CircuitBreakerTripped, second.ClaudeState?.LastStatus);
    }

    [Fact]
    public void LegacyV100StateAndConfig_MigrateCleanlyWithoutBreakage()
    {
        using var sandbox = new TempTestSandbox();
        var cfgStore = new AppConfigStore(sandbox.DataDir);
        var stateStore = new PulseStateStore(sandbox.DataDir);
        Directory.CreateDirectory(sandbox.DataDir);

        File.WriteAllText(cfgStore.ConfigFilePath, """{"autoPulseEnabled":true,"pulseModelId":"gemini-4-hydrogen-low"}""");
        File.WriteAllText(stateStore.StateFilePath, """{"lastStatus":"CircuitBreakerTripped","circuitBreakerTripped":true,"circuitBreakerReason":"Legacy trip","orphanConversationIds":["old-1"]}""");

        var cfg = cfgStore.Load();
        var st = stateStore.Load();

        Assert.True(cfg.GeminiPoolEnabled);
        Assert.True(cfg.ClaudePoolEnabled);
        Assert.Equal(AgyCommandBuilder.DefaultPulseModel, cfg.GeminiPulseModelId);
        Assert.Equal(AgyCommandBuilder.DefaultClaudePulseModel, cfg.ClaudePulseModelId);
        Assert.True(st.GetEffectiveGeminiState().CircuitBreakerTripped);
        Assert.False(st.GetEffectiveClaudeState().CircuitBreakerTripped);
        Assert.Contains("old-1", st.OrphanConversationIds);
    }
}
