using Microsoft.Win32;
using QuotaPulse.App.Forms;
using QuotaPulse.Core.Autostart;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Cli;
using QuotaPulse.Core.Ipc;
using QuotaPulse.Core.Quota;
using QuotaPulse.Core.Storage;
using QuotaPulse.Service;
using Xunit;

namespace QuotaPulse.Tests;

public sealed class HeadlessServiceAndUiSplitTests
{
    [Fact]
    public async Task Spec010_ServiceHost_ServesHealthSaveConfigAndCleanShutdownOverIpc()
    {
        using var sandbox = new TempTestSandbox();
        var now = new DateTimeOffset(2026, 12, 15, 23, 0, 0, TimeSpan.Zero);
        var pipeName = $"QuotaPulse.TestSvc.{Guid.NewGuid():N}";
        var runner = new FakeAgyCliRunner();
        runner.EnqueueSuccess(TempTestSandbox.BuildUsageJson(0.95, now.AddHours(4)));

        var probe = new FileSystemBillingProbe(sandbox.IdeConfigPath, sandbox.CliSettingsPath, _ => null);
        var guard = new BillingAndSubscriptionGuard(probe);
        var testRegPath = $@"Software\QuotaPulse.Tests\{Guid.NewGuid():N}";
        var autostart = new RegistryRunAutostartManager(testRegPath, "QuotaPulseTest");

        await using var host = new QuotaPulseServiceHost(
            pipeName,
            sandbox.DataDir,
            agyRunner: runner,
            billingGuard: guard,
            codexRunner: null,
            codexBillingGuard: null,
            timeProvider: new FakeTimeProvider(now),
            autostartManager: autostart);

        host.Start();
        await Task.Delay(150);

        // 1. Health IPC (0 tokens)
        var health = await ServiceLifecycleManager.GetHealthAsync(pipeName);
        Assert.True(health.IsRunning);
        Assert.Equal(Environment.ProcessId, health.Pid);

        // 2. Save-config over IPC -> persists normalized config to disk
        var updatedCfg = new QuotaPulseConfig { TargetPulseFraction = 0.015, MaxAllowedDeltaFraction = 0.035 };
        var saveResp = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("save-config", UpdatedConfig: updatedCfg));
        Assert.NotNull(saveResp);
        Assert.True(saveResp!.Success);
        Assert.Equal(0.015, new AppConfigStore(sandbox.DataDir).Load().TargetPulseFraction, 4);

        // 3. Shutdown IPC -> completes ShutdownTask cleanly
        var shutResp = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("shutdown"));
        Assert.NotNull(shutResp);
        Assert.True(shutResp!.Success);
        var completed = await Task.WhenAny(host.ShutdownTask, Task.Delay(3000));
        Assert.Same(host.ShutdownTask, completed);
    }

    [Fact]
    public async Task Spec010_ServiceLifecycleManager_ReportsStoppedWhenPipeOffline()
    {
        var missingPipe = $"QuotaPulse.Offline.{Guid.NewGuid():N}";
        var health = await ServiceLifecycleManager.GetHealthAsync(missingPipe);
        Assert.False(health.IsRunning);
        Assert.Null(health.Pid);
    }

    [Fact]
    public void Spec010_ServiceAndUiMutexNamesAreDistinct_AndAutostartRegistersServiceDirectly()
    {
        Assert.NotEqual(IpcPipeName.MutexForCurrentUser(), IpcPipeName.UiMutexForCurrentUser());

        var testSubKey = $@"Software\QuotaPulse.Tests.{Guid.NewGuid():N}";
        try
        {
            var mgr = new RegistryRunAutostartManager(testSubKey, "QuotaPulse");
            var cmd = mgr.Enable(@"C:\Fake\QuotaPulse.Service.exe", arguments: null);
            Assert.Equal("\"C:\\Fake\\QuotaPulse.Service.exe\"", cmd);
            Assert.True(mgr.IsEnabled());
            Assert.True(mgr.Disable());
            Assert.False(mgr.IsEnabled());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(testSubKey, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void Spec010_ControlCenterForm_ShowsServiceRunningAndStoppedStatesClearlyOnSta()
    {
        Exception? threadEx = null;
        var t = new Thread(() =>
        {
            try
            {
                using var form = new ControlCenterForm();
                var probe = new BillingProbeSnapshot(false, true, false, false, true, false, [], "ide.json", "cli.json");

                var runningHealth = new ServiceHealthInfo(true, 4242, DateTimeOffset.UtcNow.AddMinutes(-35), 2100, "2.1.0", null, null, true);
                form.BindData(new QuotaPulseState(), new QuotaPulseConfig(), probe, [], true, null, runningHealth);
                Assert.Contains("SERVICIO ACTIVO", form.ServiceStatusText);
                Assert.Contains("4242", form.ServiceStatusText);
                Assert.False(form.IsStartServiceButtonEnabled);
                Assert.True(form.IsStopServiceButtonEnabled);

                var stoppedHealth = new ServiceHealthInfo(false, null, null, 0, "2.1.0", null, null, false);
                form.BindData(new QuotaPulseState(), new QuotaPulseConfig(), probe, [], false, null, stoppedHealth);
                Assert.Contains("SERVICIO DETENIDO", form.ServiceStatusText);
                Assert.True(form.IsStartServiceButtonEnabled);
                Assert.False(form.IsStopServiceButtonEnabled);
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
}
