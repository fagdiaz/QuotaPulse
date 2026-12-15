using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Pulse;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using QuotaPulse.Core.Workspaces;
using Xunit;

namespace QuotaPulse.Tests;

public sealed class AuditRemediationRegressionTests
{
    [Fact]
    public async Task AUD01_PostPulseUsageFailure_FailsClosedWithoutClearingCircuitBreaker()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var stateStore = new PulseStateStore(sandbox.DataDir);
        stateStore.Save(new QuotaPulseState { CircuitBreakerTripped = true, CircuitBreakerReason = "Prior trip" });

        var runner = new FakeAgyCliRunner();
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(1.0, null));
        runner.EnqueueSuccess(TempTestSandbox.BuildPulseJson("conv-postfail-1", totalTokens: 30));
        runner.EnqueueSuccess("Deleted");
        runner.EnqueueFailure(exitCode: 1, stderr: "network drop"); // Post-pulse usage fails

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var engine = new PulseEngine(
            runner,
            new BillingAndSubscriptionGuard(probe),
            new AppConfigStore(sandbox.DataDir),
            stateStore,
            new RotatedJsonlLedger(sandbox.DataDir),
            new FakeTimeProvider(now));

        var result = await engine.EvaluateAsync(forceManualPulse: true);

        Assert.Equal(PulseEngineStatus.PulseFailed, result.Status);
        Assert.Null(result.MeasuredDeltaFraction);
        Assert.True(stateStore.Load().CircuitBreakerTripped); // Jamás se limpia ante medición fallida
    }

    [Fact]
    public async Task AUD02_QueryOnlyRefresh_DoesNotWakeSchedulerToFireExtraPulse()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 14, 16, 0, 0, TimeSpan.Zero);
        var runner = new FakeAgyCliRunner();
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.95, now.AddHours(3)));
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.95, now.AddHours(3)));

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var engine = new PulseEngine(
            runner,
            new BillingAndSubscriptionGuard(probe),
            new AppConfigStore(sandbox.DataDir),
            new PulseStateStore(sandbox.DataDir),
            new RotatedJsonlLedger(sandbox.DataDir),
            new FakeTimeProvider(now));

        await using var host = new PulseSchedulerHost(engine, new FakeTimeProvider(now));
        host.Start();
        await Task.Delay(120);
        await host.RunNowAsync(forceManualPulse: false, queryOnly: true);
        await Task.Delay(150);

        Assert.Equal(2, runner.Invocations.Count); // Exactamente 1 inicial + 1 queryOnly, cero re-disparo extra
    }

    [Fact]
    public void AUD04_MultiPoolPowerShellCommand_UsesSingleQuotedSettingsForPs51()
    {
        var rec = MultiPoolCommandBuilder.Recommend(
            AgentWorkloadKind.ArchitectureAndSecurityAudit,
            null,
            @"F:\08 - Desarrollo\QuotaPulse",
            "GOB-20261214-06");

        Assert.Contains("--settings '{\\\"useG1Credits\\\":false}'", rec.PowerShellCommand);
    }

    [Fact]
    public async Task AUD05_NonObjectUserSettingsInIdeConfig_FailsClosedAsCorrupted()
    {
        using var sandbox = new TempTestSandbox();
        File.WriteAllText(sandbox.IdeConfigPath, """{"userSettings":null}""");

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var guard = new BillingAndSubscriptionGuard(probe);
        var result = guard.EvaluateLocalBillingLock();

        Assert.False(result.IsAllowed);
        Assert.Equal(BillingBlockReason.BlockedIdeConfigCorrupted, result.Reason);
        await Task.CompletedTask;
    }
}
