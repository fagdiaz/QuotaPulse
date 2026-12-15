using QuotaPulse.App.Tray;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using Xunit;

namespace QuotaPulse.Tests;

public sealed class RebrandAndPlanDetectionTests
{
    [Fact]
    public void LegacyMigration_CopiesMissingFilesWithoutOverwritingExisting()
    {
        var root = Path.Combine(Path.GetTempPath(), "qp-mig-" + Guid.NewGuid().ToString("N"));
        var legacy = Path.Combine(root, "AgyPulse");
        var target = Path.Combine(root, "QuotaPulse");
        try
        {
            Directory.CreateDirectory(legacy);
            Directory.CreateDirectory(target);
            File.WriteAllText(Path.Combine(legacy, "config.json"), "{\"autoPulseEnabled\":false}");
            File.WriteAllText(Path.Combine(legacy, "state.json"), "{\"lastStatus\":\"WaitingForReset\"}");
            File.WriteAllText(Path.Combine(target, "config.json"), "{\"autoPulseEnabled\":true}");

            var copied = QuotaPulsePaths.MigrateLegacyDataIfNeeded(target, legacy);

            Assert.Equal(1, copied);
            Assert.Contains("true", File.ReadAllText(Path.Combine(target, "config.json")));
            Assert.True(File.Exists(Path.Combine(target, "state.json")));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void AgyUsageParser_DetectsExplicitTierOrFallsBackToActiveSubscriptionLabel()
    {
        var now = DateTimeOffset.UtcNow;
        var jsonWithTier = """
            {"status":"SUCCESS","command":{"name":"usage","data":{"tier":"ultra","groups":[{"name":"Gemini","description":"","buckets":[{"id":"gemini-5h","name":"5h","window":"5h","remaining_fraction":0.95,"reset_time":"2026-12-15T10:00:00Z","disabled":false},{"id":"gemini-weekly","name":"w","window":"weekly","remaining_fraction":0.80,"reset_time":"2026-12-20T10:00:00Z","disabled":false}]}]}}}
            """;
        var resExplicit = AgyUsageParser.ParseUsageJson(jsonWithTier, now);
        Assert.True(resExplicit.Success);
        Assert.NotNull(resExplicit.Snapshot?.AntigravityPlan);
        Assert.Equal("Antigravity Ultra", resExplicit.Snapshot!.AntigravityPlan!.PlanName);
        Assert.True(resExplicit.Snapshot.AntigravityPlan.IsAutoDetected);
        Assert.True(resExplicit.Snapshot.AntigravityPlan.IsActiveSubscription);

        var jsonNoTier = """
            {"status":"SUCCESS","command":{"name":"usage","data":{"groups":[{"name":"Gemini","description":"","buckets":[{"id":"gemini-5h","name":"5h","window":"5h","remaining_fraction":0.95,"reset_time":"2026-12-15T10:00:00Z","disabled":false},{"id":"gemini-weekly","name":"w","window":"weekly","remaining_fraction":0.80,"reset_time":"2026-12-20T10:00:00Z","disabled":false}]}]}}}
            """;
        var resFallback = AgyUsageParser.ParseUsageJson(jsonNoTier, now, "Antigravity Pro");
        Assert.True(resFallback.Success);
        Assert.Equal("Antigravity Pro", resFallback.Snapshot!.AntigravityPlan!.PlanName);
        Assert.False(resFallback.Snapshot.AntigravityPlan.IsAutoDetected);
        Assert.True(resFallback.Snapshot.AntigravityPlan.IsActiveSubscription);
    }

    [Fact]
    public void QuotaPulseConfig_ClampsCodexDeltaAndLoadsBrandedIcon()
    {
        var cfg = new QuotaPulseConfig { CodexMaxAllowedDeltaPercent = 99, CodexPulseModelId = "" }.Normalize();
        Assert.Equal(QuotaPulseConfig.HardMaxCodexDeltaPercent, cfg.CodexMaxAllowedDeltaPercent);
        Assert.Equal(QuotaPulseConfig.DefaultCodexPulseModel, cfg.CodexPulseModelId);
        Assert.Equal("Antigravity Pro", cfg.AntigravityPlanFallbackLabel);

        using var icon = DynamicTrayIconFactory.LoadBrandedAppIcon();
        Assert.NotNull(icon);
        Assert.True(icon.Width >= 16);
    }
}
