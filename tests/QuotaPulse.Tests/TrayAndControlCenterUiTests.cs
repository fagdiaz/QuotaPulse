using QuotaPulse.App.Forms;
using QuotaPulse.App.Tray;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using Xunit;

namespace QuotaPulse.Tests;

public sealed class TrayAndControlCenterUiTests
{
    [Fact]
    public void DynamicTrayIconFactory_GeneratesDualPoolIconsAndLoadsEmbeddedAppIcon()
    {
        using var appIcon = DynamicTrayIconFactory.LoadBrandedAppIcon();
        Assert.NotNull(appIcon);
        Assert.True(appIcon.Width >= 16);

        foreach (PulseEngineStatus status in Enum.GetValues<PulseEngineStatus>())
        {
            using var icon = DynamicTrayIconFactory.CreateStatusIcon(status, isSweetSpot: status == PulseEngineStatus.WaitingForReset);
            Assert.Equal(32, icon.Width);
            Assert.Equal(32, icon.Height);
        }
    }

    [Fact]
    public void TrayHudController_TooltipNeverExceedsWindows63CharLimit()
    {
        var now = DateTimeOffset.UtcNow;
        var longResetBucket = new QuotaBucket("gemini-5h", "Five Hour Limit", "5h", 0.995, now.AddMinutes(45), false, "desc");
        var assessment = SprintWindowAdvisor.Assess(longResetBucket, now);
        var state = new QuotaPulseState { LastStatus = PulseEngineStatus.WaitingForReset };

        var tip = TrayHudController.BuildSafeTooltip(state, longResetBucket, assessment);
        Assert.InRange(tip.Length, 10, 63);
        Assert.Contains("QuotaPulse", tip);
    }

    [Fact]
    public void ControlCenterForm_HiddenStaHandle_RendersDualPoolClocksAndLedgerRows()
    {
        Exception? threadEx = null;
        var renderedRows = 0;
        var gemini5hClock = string.Empty;
        var geminiWeeklyClock = string.Empty;
        var claude5hClock = string.Empty;
        var claudeWeeklyClock = string.Empty;

        var staThread = new Thread(() =>
        {
            try
            {
                using var sandbox = new TempTestSandbox();
                using var form = new ControlCenterForm(new FakeAgyCliRunner());
                form.CreateControl();
                var now = DateTimeOffset.UtcNow;
                var parse = AgyUsageParser.ParseUsageJson(TempTestSandbox.BuildUsageJson(0.985, now.AddMinutes(50), 0.92), now);
                var state = new QuotaPulseState
                {
                    LastStatus = PulseEngineStatus.WaitingForReset,
                    LastBillingSummary = "Escudo activo",
                    LastQuotaSnapshot = parse.Snapshot
                };
                var probe = new BillingProbeSnapshot(true, true, false, true, true, false, [], "ide.json", "cli.json");
                var ledger = new List<PulseLedgerEntry>
                {
                    new(now, "PULSE_SUCCEEDED", PulseEngineStatus.PulsedSuccessfully, "Pulso OK", BillingBlockReason.None, 1.0, 0.999, 0.001, 0.92, 40, now.AddHours(5), "conv-1", true, PoolTarget.Gemini)
                };

                form.BindData(state, new QuotaPulseConfig { WorkspaceRoots = [sandbox.RootDir] }, probe, ledger, autostartEnabled: false);

                var grid = FindControl<DataGridView>(form);
                Assert.NotNull(grid);

                renderedRows = grid!.Rows.Count;
                gemini5hClock = form.GeminiClockCard.FiveHourClockText;
                geminiWeeklyClock = form.GeminiClockCard.WeeklyClockText;
                claude5hClock = form.ClaudeClockCard.FiveHourClockText;
                claudeWeeklyClock = form.ClaudeClockCard.WeeklyClockText;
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
        Assert.Equal(1, renderedRows);
        Assert.Contains(":", gemini5hClock);
        Assert.Contains("d", geminiWeeklyClock);
        Assert.Equal("EN ESPERA", claude5hClock);
        Assert.Contains("d", claudeWeeklyClock);
    }

    private static T? FindControl<T>(Control root) where T : Control => FindControls<T>(root).FirstOrDefault();

    private static List<T> FindControls<T>(Control root) where T : Control
    {
        var list = new List<T>();
        foreach (Control c in root.Controls)
        {
            if (c is T match)
            {
                list.Add(match);
            }

            list.AddRange(FindControls<T>(c));
        }

        return list;
    }
}
