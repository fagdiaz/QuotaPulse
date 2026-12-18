using System.Runtime.InteropServices;
using QuotaPulse.App.Forms;
using QuotaPulse.App.Tray;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Pulse;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using Xunit;

namespace QuotaPulse.Tests;

public sealed class CodexProviderAndPlanTelemetryTests
{
    private sealed class FixedTimeProvider(DateTimeOffset nowUtc) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => nowUtc;
    }

    private sealed class StubAgyRunner(string usageJson) : IAgyCliRunner
    {
        public int CallCount { get; private set; }
        public Task<AgyCliResult> RunAsync(IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(new AgyCliResult(0, usageJson, string.Empty, false, TimeSpan.FromMilliseconds(5)));
        }
    }

    private sealed class StubCodexRunner(Queue<CodexTelemetrySnapshot> reads, AgyCliResult? pulseResult = null) : ICodexCliRunner
    {
        public int ReadCalls { get; private set; }
        public int PulseCalls { get; private set; }
        public string? LastPulseModel { get; private set; }

        public Task<CodexTelemetrySnapshot> ReadTelemetryAsync(TimeSpan timeout, CancellationToken cancellationToken = default)
        {
            ReadCalls++;
            var snap = reads.Count > 1 ? reads.Dequeue() : reads.Peek();
            return Task.FromResult(snap);
        }

        public Task<AgyCliResult> RunMinimalPulseAsync(string modelId, int timeoutSeconds, CancellationToken cancellationToken = default)
        {
            PulseCalls++;
            LastPulseModel = modelId;
            return Task.FromResult(pulseResult ?? new AgyCliResult(0, "{\"type\":\"turn.completed\"}", string.Empty, false, TimeSpan.FromMilliseconds(15)));
        }
    }

    private static string BuildValidAgyUsageJson(DateTimeOffset now) =>
        """
        {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Gemini Models","description":"","buckets":[{"id":"gemini-5h","name":"5h","window":"5h","remaining_fraction":0.85,"reset_time":"__G5__","disabled":false},{"id":"gemini-weekly","name":"w","window":"weekly","remaining_fraction":0.70,"reset_time":"__GW__","disabled":false}]},{"name":"Claude","description":"","buckets":[{"id":"3p-5h","name":"5h","window":"5h","remaining_fraction":1.0,"disabled":true},{"id":"3p-weekly","name":"w","window":"weekly","remaining_fraction":0.0,"reset_time":"__CW__","disabled":false}]}]}}}
        """
        .Replace("__G5__", now.AddHours(3).ToString("O"))
        .Replace("__GW__", now.AddDays(5).ToString("O"))
        .Replace("__CW__", now.AddDays(2).ToString("O"));

    [Fact]
    public void CodexJsonRpcParser_ParsesRealAppServerSchemaAndDetectsChatGptPlus()
    {
        var now = new DateTimeOffset(2026, 12, 15, 2, 0, 0, TimeSpan.Zero);
        var accountJson = """{"id":2,"result":{"account":{"type":"chatgpt","email":"redacted@example.com","planType":"plus","workspaceName":null},"requiresOpenaiAuth":true}}""";
        var limitsJson = """{"id":3,"result":{"ordinaryUsageAllowed":true,"rateLimits":{"limitId":"codex","primary":{"usedPercent":12,"windowDurationMins":300,"resetsAt":1797310000},"secondary":{"usedPercent":40,"windowDurationMins":10080,"resetsAt":1797701399},"credits":{"hasCredits":false,"unlimited":false,"balance":"0"},"spendControlReached":false,"planType":"plus"}}}""";

        var parsed = CodexJsonRpcParser.ParseAppServerResponses(accountJson, limitsJson, now);

        Assert.True(parsed.AccountReadSucceeded);
        Assert.True(parsed.RateLimitsReadSucceeded);
        Assert.Equal("chatgpt", parsed.AccountType);
        Assert.Equal("plus", parsed.PlanType);
        Assert.True(parsed.OrdinaryUsageAllowed);
        Assert.Equal(12, parsed.PrimaryUsedPercent);
        Assert.Equal(40, parsed.SecondaryUsedPercent);

        var plan = parsed.ToPlanInfo();
        Assert.Equal("ChatGPT Plus", plan.PlanName);
        Assert.True(plan.IsActiveSubscription);
        Assert.True(plan.IsAutoDetected);

        var b5 = parsed.ToFiveHourBucket();
        var bw = parsed.ToWeeklyBucket();
        Assert.NotNull(b5);
        Assert.NotNull(bw);
        Assert.Equal(88.0, b5!.RemainingPercent, 1);
        Assert.Equal(60.0, bw!.RemainingPercent, 1);
    }

    [Fact]
    public void CodexBillingGuard_BlocksApiKeyEnv_CorruptAuth_FreePlan_AndPaidOverage()
    {
        var root = Path.Combine(Path.GetTempPath(), "qp-codex-guard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var authPath = Path.Combine(root, "auth.json");
            File.WriteAllText(authPath, """{"auth_mode":"chatgpt","OPENAI_API_KEY":null}""");

            // 1. Env OPENAI_API_KEY -> Blocked
            var guardEnv = new CodexBillingGuard(new FileSystemCodexBillingProbe(authPath, name => name == "OPENAI_API_KEY" ? "sk-test" : null));
            Assert.Equal(BillingBlockReason.BlockedCodexApiKeyEnvDetected, guardEnv.EvaluateLocalLock().Reason);

            // 2. Stored OPENAI_API_KEY -> Blocked
            var authWithKey = Path.Combine(root, "auth-key.json");
            File.WriteAllText(authWithKey, """{"auth_mode":"chatgpt","OPENAI_API_KEY":"sk-stored"}""");
            var guardStored = new CodexBillingGuard(new FileSystemCodexBillingProbe(authWithKey, _ => null));
            Assert.Equal(BillingBlockReason.BlockedCodexApiKeyEnvDetected, guardStored.EvaluateLocalLock().Reason);

            // 3. Corrupt auth.json -> Blocked fail-closed
            var authBad = Path.Combine(root, "auth-bad.json");
            File.WriteAllText(authBad, "{ broken json");
            var guardBad = new CodexBillingGuard(new FileSystemCodexBillingProbe(authBad, _ => null));
            Assert.Equal(BillingBlockReason.BlockedCodexAuthCorrupted, guardBad.EvaluateLocalLock().Reason);

            // 4. Free plan -> Blocked
            var now = DateTimeOffset.UtcNow;
            var guardClean = new CodexBillingGuard(new FileSystemCodexBillingProbe(authPath, _ => null));
            var freeTel = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "free", true, false, false, false, "0", 0, 300, now.AddHours(5), 10, 10080, now.AddDays(5));
            Assert.Equal(BillingBlockReason.BlockedCodexPlanNotEligible, guardClean.EvaluateWithTelemetry(freeTel).Reason);

            // 5. Paid credits overage when 5h exhausted -> Blocked
            var overageTel = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, true, false, "15.00", 100, 300, now.AddHours(2), 50, 10080, now.AddDays(5));
            Assert.Equal(BillingBlockReason.BlockedCodexPaidCreditsOverage, guardClean.EvaluateWithTelemetry(overageTel).Reason);

            // 6. Clean ChatGPT Plus -> Allowed
            var okTel = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 0, 300, now.AddHours(5), 35, 10080, now.AddDays(5));
            var okRes = guardClean.EvaluateWithTelemetry(okTel);
            Assert.True(okRes.IsAllowed);
            Assert.Contains("ChatGPT Plus", okRes.Summary);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PulseEngine_CodexNoOpWhenTicking_PulsesEphemeralWhenIdle_AndTripsIndependentBreaker()
    {
        var now = new DateTimeOffset(2026, 12, 15, 2, 0, 0, TimeSpan.Zero);
        var root = Path.Combine(Path.GetTempPath(), "qp-codex-eng-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var ideCfg = Path.Combine(root, "config.json");
            var cliCfg = Path.Combine(root, "settings.json");
            var codexAuth = Path.Combine(root, "auth.json");
            File.WriteAllText(ideCfg, """{"userSettings":{"useAiCredits":false}}""");
            File.WriteAllText(cliCfg, """{"useG1Credits":false}""");
            File.WriteAllText(codexAuth, """{"auth_mode":"chatgpt","OPENAI_API_KEY":null}""");

            var agyGuard = new BillingAndSubscriptionGuard(new FileSystemBillingProbe(ideCfg, cliCfg, _ => null));
            var codexGuard = new CodexBillingGuard(new FileSystemCodexBillingProbe(codexAuth, _ => null));
            var agyRunner = new StubAgyRunner(BuildValidAgyUsageJson(now));

            // Case A: Codex ticking (15% used, reset in 2h) -> NO-OP
            var tickingSnap = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 15, 300, now.AddHours(2), 40, 10080, now.AddDays(4));
            var runnerA = new StubCodexRunner(new Queue<CodexTelemetrySnapshot>([tickingSnap]));
            var engineA = new PulseEngine(agyRunner, agyGuard, new AppConfigStore(root), new PulseStateStore(root), new RotatedJsonlLedger(root), new FixedTimeProvider(now), runnerA, codexGuard);
            var evalA = await engineA.EvaluateAsync(target: PoolTarget.Codex);
            Assert.Equal(PulseEngineStatus.WaitingForReset, evalA.Status);
            Assert.Equal(0, runnerA.PulseCalls);
            Assert.Equal(now.AddHours(2).AddSeconds(35), evalA.CodexState?.NextScheduledCheckUtc);

            // Case B: Codex idle (0% used) -> pulses --ephemeral, delta 1% <= 2% -> PulsedSuccessfully
            var idleSnap = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 0, 300, now.AddMinutes(-1), 40, 10080, now.AddDays(4));
            var afterOkSnap = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 1, 300, now.AddHours(5), 40, 10080, now.AddDays(4));
            var runnerB = new StubCodexRunner(new Queue<CodexTelemetrySnapshot>([idleSnap, afterOkSnap]));
            var engineB = new PulseEngine(agyRunner, agyGuard, new AppConfigStore(root), new PulseStateStore(root), new RotatedJsonlLedger(root), new FixedTimeProvider(now), runnerB, codexGuard);
            var evalB = await engineB.EvaluateAsync(target: PoolTarget.Codex);
            Assert.Equal(PulseEngineStatus.PulsedSuccessfully, evalB.Status);
            Assert.Equal(1, runnerB.PulseCalls);
            Assert.Equal("ChatGPT Plus", evalB.QuotaSnapshot?.CodexPlan?.PlanName);

            // Case C: Codex pulse delta 6% > 2% -> trips Codex circuit breaker ONLY
            var afterHighSnap = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 6, 300, now.AddHours(5), 40, 10080, now.AddDays(4));
            var runnerC = new StubCodexRunner(new Queue<CodexTelemetrySnapshot>([idleSnap, afterHighSnap]));
            var engineC = new PulseEngine(agyRunner, agyGuard, new AppConfigStore(root), new PulseStateStore(root), new RotatedJsonlLedger(root), new FixedTimeProvider(now), runnerC, codexGuard);
            var evalC = await engineC.EvaluateAsync(target: PoolTarget.Codex);
            Assert.Equal(PulseEngineStatus.CircuitBreakerTripped, evalC.Status);
            Assert.True(evalC.CodexState?.CircuitBreakerTripped);
            Assert.False(evalC.GeminiState?.CircuitBreakerTripped);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PulseEngine_IsolatesFaultsBetweenAntigravityAndCodex()
    {
        var now = new DateTimeOffset(2026, 12, 15, 2, 0, 0, TimeSpan.Zero);
        var root = Path.Combine(Path.GetTempPath(), "qp-codex-iso-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // Antigravity blocked by useAiCredits=true, Codex clean & idle -> Codex still pulses!
            var ideCfg = Path.Combine(root, "config.json");
            var cliCfg = Path.Combine(root, "settings.json");
            var codexAuth = Path.Combine(root, "auth.json");
            File.WriteAllText(ideCfg, """{"userSettings":{"useAiCredits":true}}""");
            File.WriteAllText(cliCfg, """{"useG1Credits":false}""");
            File.WriteAllText(codexAuth, """{"auth_mode":"chatgpt","OPENAI_API_KEY":null}""");

            var agyGuard = new BillingAndSubscriptionGuard(new FileSystemBillingProbe(ideCfg, cliCfg, _ => null));
            var codexGuard = new CodexBillingGuard(new FileSystemCodexBillingProbe(codexAuth, _ => null));
            var agyRunner = new StubAgyRunner(BuildValidAgyUsageJson(now));
            var idleSnap = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 0, 300, now.AddMinutes(-1), 25, 10080, now.AddDays(4));
            var afterSnap = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 1, 300, now.AddHours(5), 25, 10080, now.AddDays(4));
            var codexRunner = new StubCodexRunner(new Queue<CodexTelemetrySnapshot>([idleSnap, afterSnap]));

            var engine = new PulseEngine(agyRunner, agyGuard, new AppConfigStore(root), new PulseStateStore(root), new RotatedJsonlLedger(root), new FixedTimeProvider(now), codexRunner, codexGuard);
            var eval = await engine.EvaluateAsync(target: PoolTarget.All);

            Assert.Equal(PulseEngineStatus.PausedBilling, eval.GeminiState?.LastStatus);
            Assert.Equal(PulseEngineStatus.PulsedSuccessfully, eval.CodexState?.LastStatus);
            Assert.Equal(0, agyRunner.CallCount);
            Assert.Equal(1, codexRunner.PulseCalls);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ControlCenterForm_BindsThreePoolsAndDisplaysActivePlanBadgesOnSta()
    {
        Exception? threadEx = null;
        var t = new Thread(() =>
        {
            try
            {
                var now = DateTimeOffset.UtcNow;
                var agyPlan = new ProviderPlanInfo(ProviderKind.Antigravity, "Antigravity (Google)", "Antigravity Pro", "pro", true, false, "agy");
                var codexPlan = new ProviderPlanInfo(ProviderKind.Codex, "Codex (OpenAI)", "ChatGPT Plus", "plus", true, true, "codex");
                var snap = new QuotaSnapshot(
                    now,
                    "SUCCESS",
                    [
                        new QuotaGroup("Gemini", "", [
                            new QuotaBucket("gemini-5h", "5h", "5h", 0.94, now.AddHours(2), false, ""),
                            new QuotaBucket("gemini-weekly", "w", "weekly", 0.72, now.AddDays(5), false, "")
                        ]),
                        new QuotaGroup("Claude", "", [
                            new QuotaBucket("3p-5h", "5h", "5h", 1.0, null, true, ""),
                            new QuotaBucket("3p-weekly", "w", "weekly", 0.0, now.AddDays(2), false, "")
                        ]),
                        new QuotaGroup("Codex", "", [
                            new QuotaBucket("codex-5h", "5h", "5h", 0.87, now.AddHours(3), false, ""),
                            new QuotaBucket("codex-weekly", "w", "weekly", 0.40, now.AddDays(4), false, "")
                        ])
                    ],
                    agyPlan,
                    codexPlan);

                var state = new QuotaPulseState
                {
                    LastStatus = PulseEngineStatus.WaitingForReset,
                    LastQuotaSnapshot = snap,
                    AntigravityPlan = agyPlan,
                    CodexPlan = codexPlan,
                    GeminiState = new PoolRuntimeState { LastStatus = PulseEngineStatus.WaitingForReset },
                    ClaudeState = new PoolRuntimeState { LastStatus = PulseEngineStatus.PausedWeeklyFloor },
                    CodexState = new PoolRuntimeState { LastStatus = PulseEngineStatus.WaitingForReset }
                };

                var agyProbe = new BillingProbeSnapshot(true, true, false, true, true, false, [], "cfg", "set");
                var codexProbe = new CodexBillingProbeSnapshot(true, true, "chatgpt", false, [], "auth");

                using var form = new ControlCenterForm(new StubAgyRunner("{}"));
                form.CreateControl();
                form.BindData(state, new QuotaPulseConfig(), agyProbe, [], autostartEnabled: true, codexProbe);

                Assert.Equal(4, form.ViewCount);
                Assert.Contains("Antigravity Pro", form.GeminiClockCard.PlanBadgeText);
                Assert.Contains("Antigravity Pro", form.ClaudeClockCard.PlanBadgeText);
                Assert.Contains("ChatGPT Plus", form.CodexClockCard.PlanBadgeText);
                Assert.NotEqual("--:--:--", form.CodexClockCard.FiveHourClockText);

                var tip = TrayHudController.BuildSafeTooltip(state, snap.GeminiFiveHour, SprintWindowAdvisor.Assess(snap.GeminiFiveHour, now));
                Assert.True(tip.Length <= 63);
                Assert.Contains("X:87%", tip);
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        t.Join();
        Assert.Null(threadEx);
    }

    [Fact]
    public void AuditRegressions_P0_01_And_P2_02_BlocksOrdinaryUsageFalse_CreditsUnlimited_AndCodexApiKey()
    {
        var root = Path.Combine(Path.GetTempPath(), "qp-audit-p0-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var authPath = Path.Combine(root, "auth.json");
            File.WriteAllText(authPath, """{"auth_mode":"chatgpt","OPENAI_API_KEY":null}""");

            // P2-02: CODEX_API_KEY blocked
            var guardCodexKey = new CodexBillingGuard(new FileSystemCodexBillingProbe(authPath, name => name == "CODEX_API_KEY" ? "sk-codex" : null));
            Assert.Equal(BillingBlockReason.BlockedCodexApiKeyEnvDetected, guardCodexKey.EvaluateLocalLock().Reason);

            var now = DateTimeOffset.UtcNow;
            var guard = new CodexBillingGuard(new FileSystemCodexBillingProbe(authPath, _ => null));

            // P0-01a: ordinaryUsageAllowed=false with 100% primary -> MUST be blocked fail-closed
            var exhaustedNoOrdinary = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", false, false, false, false, "0", 100, 300, now.AddHours(2), 50, 10080, now.AddDays(4));
            var resA = guard.EvaluateWithTelemetry(exhaustedNoOrdinary);
            Assert.False(resA.IsAllowed);
            Assert.Equal(BillingBlockReason.BlockedCodexPaidCreditsOverage, resA.Reason);

            // P0-01b: creditsUnlimited=true with 100% primary -> MUST be blocked fail-closed
            var unlimitedOverage = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, true, "0", 100, 300, now.AddHours(2), 50, 10080, now.AddDays(4));
            var resB = guard.EvaluateWithTelemetry(unlimitedOverage);
            Assert.False(resB.IsAllowed);
            Assert.Equal(BillingBlockReason.BlockedCodexPaidCreditsOverage, resB.Reason);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task AuditRegressions_P1_01_P1_02_P1_03_PreventsZeroRoundingLoop_SurfacesCodexBillingBlock_AndSanitizesModels()
    {
        // P1-03: Shell metacharacters in model IDs are rejected and reverted to defaults
        var badCfg = new QuotaPulseConfig
        {
            CodexPulseModelId = "gpt-6.2-sol & calc.exe",
            GeminiPulseModelId = "gemini|whoami",
            ClaudePulseModelId = "claude;dir"
        }.Normalize();
        Assert.Equal(QuotaPulseConfig.DefaultCodexPulseModel, badCfg.CodexPulseModelId);
        Assert.Equal(AgyCommandBuilder.DefaultPulseModel, badCfg.GeminiPulseModelId);
        Assert.Equal(AgyCommandBuilder.DefaultClaudePulseModel, badCfg.ClaudePulseModelId);
        Assert.DoesNotContain(CodexCommandBuilder.BuildMinimalPulseArgs("bad & cmd"), a => a.Contains('&'));

        var now = new DateTimeOffset(2026, 12, 15, 2, 0, 0, TimeSpan.Zero);
        var root = Path.Combine(Path.GetTempPath(), "qp-audit-p1-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var ideCfg = Path.Combine(root, "config.json");
            var cliCfg = Path.Combine(root, "settings.json");
            var codexAuth = Path.Combine(root, "auth.json");
            File.WriteAllText(ideCfg, """{"userSettings":{"useAiCredits":false}}""");
            File.WriteAllText(cliCfg, """{"useG1Credits":false}""");
            File.WriteAllText(codexAuth, """{"auth_mode":"chatgpt","OPENAI_API_KEY":null}""");

            var agyGuard = new BillingAndSubscriptionGuard(new FileSystemBillingProbe(ideCfg, cliCfg, _ => null));
            var agyRunner = new StubAgyRunner(BuildValidAgyUsageJson(now));

            // P1-01: After a pulse that rounds usedPercent to 0 with resetsAt in 5h, next evaluation 15m later MUST NOT re-pulse
            var codexGuardOk = new CodexBillingGuard(new FileSystemCodexBillingProbe(codexAuth, _ => null));
            var stateStore = new PulseStateStore(root);
            stateStore.Save(new QuotaPulseState
            {
                CodexState = new PoolRuntimeState { LastStatus = PulseEngineStatus.PulsedSuccessfully, LastPulseUtc = now.AddMinutes(-15) }
            });
            var roundedZeroSnap = new CodexTelemetrySnapshot(now, true, true, "chatgpt", "plus", true, false, false, false, "0", 0, 300, now.AddHours(4).AddMinutes(45), 35, 10080, now.AddDays(4));
            var runnerLoop = new StubCodexRunner(new Queue<CodexTelemetrySnapshot>([roundedZeroSnap]));
            var engineLoop = new PulseEngine(agyRunner, agyGuard, new AppConfigStore(root), stateStore, new RotatedJsonlLedger(root), new FixedTimeProvider(now), runnerLoop, codexGuardOk);
            var evalLoop = await engineLoop.EvaluateAsync(target: PoolTarget.Codex);
            Assert.Equal(PulseEngineStatus.WaitingForReset, evalLoop.Status);
            Assert.Equal(0, runnerLoop.PulseCalls);

            // P1-02: In target=All, Codex OPENAI_API_KEY block MUST surface PausedBilling + fail-closed BillingResult
            var codexGuardBlocked = new CodexBillingGuard(new FileSystemCodexBillingProbe(codexAuth, name => name == "OPENAI_API_KEY" ? "sk-live" : null));
            var engineBlocked = new PulseEngine(agyRunner, agyGuard, new AppConfigStore(root), new PulseStateStore(root), new RotatedJsonlLedger(root), new FixedTimeProvider(now), runnerLoop, codexGuardBlocked);
            var evalAll = await engineBlocked.EvaluateAsync(target: PoolTarget.All);
            Assert.Equal(PulseEngineStatus.PausedBilling, evalAll.Status);
            Assert.False(evalAll.BillingResult.IsAllowed);
            Assert.Equal(BillingBlockReason.BlockedCodexApiKeyEnvDetected, evalAll.BillingResult.Reason);
            Assert.False(evalAll.QuotaSnapshot?.CodexPlan?.IsActiveSubscription ?? false);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ProcessCodexCliRunner_PrefersNativeNpmCodexExeOverNodeWrapper_ToPreventConsoleFlash()
    {
        var root = Path.Combine(Path.GetTempPath(), "qp-codex-resolve-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            // Layout 1: hoisted npm (@openai/codex-win32-x64)
            var hoistedDir = Path.Combine(root, "npm-hoisted");
            Directory.CreateDirectory(hoistedDir);
            File.WriteAllText(Path.Combine(hoistedDir, "codex.cmd"), "@echo off");
            var hoistedJs = Path.Combine(hoistedDir, "node_modules", "@openai", "codex", "bin", "codex.js");
            Directory.CreateDirectory(Path.GetDirectoryName(hoistedJs)!);
            File.WriteAllText(hoistedJs, "// wrapper");
            var hoistedNative = Path.Combine(hoistedDir, "node_modules", "@openai", "codex-win32-x64", "vendor", "x86_64-pc-windows-msvc", "bin", "codex.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(hoistedNative)!);
            File.WriteAllBytes(hoistedNative, [0x4D, 0x5A]);

            var specHoisted = ProcessCodexCliRunner.ResolveLaunchSpec(
                ["app-server", "--stdio"], null, hoistedDir, null, Architecture.X64);
            Assert.NotNull(specHoisted);
            Assert.Equal(hoistedNative, specHoisted!.Value.FileName);
            Assert.Equal(["app-server", "--stdio"], specHoisted.Value.Arguments);

            // Layout 2: nested npm/nvm (@openai/codex/node_modules/@openai/codex-win32-x64)
            var nestedDir = Path.Combine(root, "npm-nested");
            Directory.CreateDirectory(nestedDir);
            File.WriteAllText(Path.Combine(nestedDir, "codex.cmd"), "@echo off");
            var nestedJs = Path.Combine(nestedDir, "node_modules", "@openai", "codex", "bin", "codex.js");
            Directory.CreateDirectory(Path.GetDirectoryName(nestedJs)!);
            File.WriteAllText(nestedJs, "// wrapper");
            var nestedNative = Path.Combine(nestedDir, "node_modules", "@openai", "codex", "node_modules", "@openai", "codex-win32-x64", "vendor", "x86_64-pc-windows-msvc", "bin", "codex.exe");
            Directory.CreateDirectory(Path.GetDirectoryName(nestedNative)!);
            File.WriteAllBytes(nestedNative, [0x4D, 0x5A]);

            var specNested = ProcessCodexCliRunner.ResolveLaunchSpec(
                ["app-server", "--stdio"], null, nestedDir, null, Architecture.X64);
            Assert.NotNull(specNested);
            Assert.Equal(nestedNative, specNested!.Value.FileName);
            Assert.Equal(["app-server", "--stdio"], specNested.Value.Arguments);

            // Layout 3: fallback to node + codex.js only when native binary is absent
            var fallbackDir = Path.Combine(root, "npm-fallback");
            Directory.CreateDirectory(fallbackDir);
            File.WriteAllText(Path.Combine(fallbackDir, "codex.cmd"), "@echo off");
            var fallbackJs = Path.Combine(fallbackDir, "node_modules", "@openai", "codex", "bin", "codex.js");
            Directory.CreateDirectory(Path.GetDirectoryName(fallbackJs)!);
            File.WriteAllText(fallbackJs, "// wrapper");

            var specFallback = ProcessCodexCliRunner.ResolveLaunchSpec(
                ["app-server", "--stdio"], null, fallbackDir, null, Architecture.X64);
            Assert.NotNull(specFallback);
            Assert.Equal("node.exe", specFallback!.Value.FileName);
            Assert.Equal([fallbackJs, "app-server", "--stdio"], specFallback.Value.Arguments);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ProcessAgyCliRunner_DisablesAutoUpdaterAndHidesWindow_ToPreventBgUpdaterConsoleFlash()
    {
        var startInfo = ProcessAgyCliRunner.CreateStartInfo("agy", ["usage", "--json"]);

        Assert.Equal("agy", startInfo.FileName);
        Assert.False(startInfo.UseShellExecute);
        Assert.True(startInfo.CreateNoWindow);
        Assert.Equal(System.Diagnostics.ProcessWindowStyle.Hidden, startInfo.WindowStyle);
        Assert.True(startInfo.Environment.TryGetValue(ProcessAgyCliRunner.DisableAutoUpdateEnvVar, out var disableVal));
        Assert.Equal("true", disableVal);
        Assert.Equal(["usage", "--json"], startInfo.ArgumentList);
    }
}
