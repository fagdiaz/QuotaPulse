using QuotaPulse.App.Forms;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using QuotaPulse.Core.Workspaces;
using Xunit;

namespace QuotaPulse.Tests;

public sealed class WorkstationUtilitiesTests
{
    [Fact]
    public void MultiPoolCommandBuilder_WhenPoolCIsDepleted_FallsBackToIsolatedCarbonWithNoCreditsHardlock()
    {
        var now = DateTimeOffset.UtcNow;
        var parsed = AgyUsageParser.ParseUsageJson(TempTestSandbox.BuildUsageJson(0.95, now.AddHours(3)), now);
        var rec = MultiPoolCommandBuilder.Recommend(
            AgentWorkloadKind.ArchitectureAndSecurityAudit,
            parsed.Snapshot,
            @"F:\08 - Desarrollo\QuotaPulse",
            "GOB-20261214-99");

        Assert.Equal("gemini-4-carbon-high", rec.ModelId);
        Assert.Contains("useG1Credits", rec.PowerShellCommand);
        Assert.Contains("--mode plan --sandbox", rec.PowerShellCommand);
        Assert.Contains("GOB-20261214-99", rec.HandoffTemplate);
    }

    [Fact]
    public void MultiPoolCommandBuilder_WhenPoolCHasQuota_SelectsCrossFamilyClaudeOpusAndSonnet()
    {
        var now = DateTimeOffset.UtcNow;
        var snap = new QuotaSnapshot(now, "SUCCESS",
        [
            new QuotaGroup("Claude and GPT models", "3P",
            [
                new QuotaBucket("3p-weekly", "Weekly", "weekly", 0.80, now.AddDays(5), false, "ok"),
                new QuotaBucket("3p-5h", "5h", "5h", 0.90, now.AddHours(4), false, "ok")
            ])
        ]);

        var auditRec = MultiPoolCommandBuilder.Recommend(AgentWorkloadKind.ArchitectureAndSecurityAudit, snap, @"C:\Repo", "GOB-1");
        var diffRec = MultiPoolCommandBuilder.Recommend(AgentWorkloadKind.DiffReviewAndHardening, snap, @"C:\Repo", "GOB-2");

        Assert.Equal("claude-opus-5-5-high", auditRec.ModelId);
        Assert.Equal("claude-sonnet-5-5-high", diffRec.ModelId);
    }

    [Fact]
    public void SpecKitWorkspaceScanner_DetectsSyntheticRepoFeatureGitBranchAndPromptTimestamp()
    {
        using var sandbox = new TempTestSandbox();
        var repoDir = Path.Combine(sandbox.RootDir, "DemoSpecRepo");
        Directory.CreateDirectory(Path.Combine(repoDir, ".specify", "memory"));
        Directory.CreateDirectory(Path.Combine(repoDir, ".git"));
        File.WriteAllText(Path.Combine(repoDir, ".specify", "feature.json"), """{"feature_directory":"specs/007-demo"}""");
        File.WriteAllText(Path.Combine(repoDir, ".specify", "memory", "constitution.md"), "# Demo");
        File.WriteAllText(Path.Combine(repoDir, ".git", "HEAD"), "ref: refs/heads/007-demo\n");
        File.WriteAllText(Path.Combine(repoDir, "prompt.txt"), "handoff");

        var scanned = SpecKitWorkspaceScanner.ScanRoots([sandbox.RootDir]);
        var match = Assert.Single(scanned);

        Assert.Equal("DemoSpecRepo", match.Name);
        Assert.Equal("specs/007-demo", match.ActiveFeature);
        Assert.Equal("007-demo", match.GitBranch);
        Assert.True(match.HasConstitution);
        Assert.NotNull(match.PromptUpdatedLocal);
    }

    [Fact]
    public void ControlCenterForm_RendersAllFourTabsCleanlyOnStaThread()
    {
        Exception? threadEx = null;
        var tabCount = 0;

        var staThread = new Thread(() =>
        {
            try
            {
                using var sandbox = new TempTestSandbox();
                using var form = new ControlCenterForm(new FakeAgyCliRunner());
                form.CreateControl();
                var cfg = new QuotaPulseConfig { WorkspaceRoots = [sandbox.RootDir] };
                var probe = new BillingProbeSnapshot(true, true, false, true, true, false, [], "i.json", "c.json");
                form.BindData(new QuotaPulseState(), cfg, probe, [], autostartEnabled: false);
                tabCount = form.ViewCount;
            }
            catch (Exception ex)
            {
                threadEx = ex;
            }
        });
        staThread.SetApartmentState(ApartmentState.STA);
        staThread.Start();
        staThread.Join();

        Assert.Null(threadEx);
        Assert.Equal(4, tabCount);
    }
}
