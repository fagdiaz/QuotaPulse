using System.IO.Pipes;
using System.Text;
using QuotaPulse.Core.Autostart;
using QuotaPulse.Core.Billing;
using QuotaPulse.Core.Ipc;
using QuotaPulse.Core.Pulse;
using QuotaPulse.Core.Storage;
using Microsoft.Win32;
using Xunit;

namespace QuotaPulse.Tests;

public sealed class ResidentIpcAndAutostartTests
{
    [Fact]
    public async Task NamedPipeIpc_RoundTripsConcurrentRequestsAndRejectsOversizedPayload()
    {
        var pipeName = $"QuotaPulse.Test.{Guid.NewGuid():N}";
        await using var server = new ResidentIpcServer(pipeName, (req, _) =>
            Task.FromResult(new IpcResponse(true, $"Echo:{req.Command}", ResidentPid: 1234)));

        server.Start();

        // 5 solicitudes concurrentes simultáneas
        var tasks = Enumerable.Range(0, 5)
            .Select(i => ResidentIpcClient.SendAsync(pipeName, new IpcRequest($"status-{i}")))
            .ToArray();
        var responses = await Task.WhenAll(tasks);

        for (var i = 0; i < responses.Length; i++)
        {
            Assert.NotNull(responses[i]);
            Assert.True(responses[i]!.Success);
            Assert.Equal($"Echo:status-{i}", responses[i]!.Message);
            Assert.Equal(1234, responses[i]!.ResidentPid);
        }

        // Payload superior a 64KB rechazado con error controlado o cierre de pipe sin bloquear el servidor
        await using (var rawClient = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
        {
            await rawClient.ConnectAsync(2000);
            var huge = new string('A', ResidentIpcServer.MaxPayloadBytes + 1024) + "\n";
            var bytes = Encoding.UTF8.GetBytes(huge);
            var writeBrokePipe = false;
            try
            {
                await rawClient.WriteAsync(bytes);
            }
            catch (IOException)
            {
                writeBrokePipe = true;
            }

            if (!writeBrokePipe)
            {
                using var reader = new StreamReader(rawClient, Encoding.UTF8);
                var line = await reader.ReadLineAsync();
                Assert.NotNull(line);
                Assert.Contains("\"success\":false", line, StringComparison.OrdinalIgnoreCase);
            }
        }

        // El servidor sigue operativo tras el payload gigante
        var after = await ResidentIpcClient.SendAsync(pipeName, new IpcRequest("status"));
        Assert.NotNull(after);
        Assert.True(after!.Success);
    }

    [Fact]
    public void RegistryRunAutostart_EnableAndDisableOnIsolatedSyntheticKey_IsFullyReversible()
    {
        var isolatedSubKey = $@"Software\QuotaPulseTests\{Guid.NewGuid():N}";
        try
        {
            var manager = new RegistryRunAutostartManager(isolatedSubKey, "QuotaPulseTestEntry");
            Assert.False(manager.IsEnabled());

            var cmd = manager.Enable(@"C:\FakeDir\QuotaPulse.exe");
            Assert.True(manager.IsEnabled());
            Assert.Equal("\"C:\\FakeDir\\QuotaPulse.exe\" --resident", cmd);
            Assert.Equal(cmd, manager.GetRegisteredCommand());

            Assert.True(manager.Disable());
            Assert.False(manager.IsEnabled());
            Assert.False(manager.Disable());
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(isolatedSubKey, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public async Task PulseSchedulerHost_ImmediateWakeupTrigger_ReEvaluatesWithoutWaitingFullSlice()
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
        var evalCount = 0;
        var secondEvalTcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        host.EvaluationCompleted += (_, _) =>
        {
            if (Interlocked.Increment(ref evalCount) >= 2)
            {
                secondEvalTcs.TrySetResult();
            }
        };

        host.Start();
        await Task.Delay(120);
        host.TriggerImmediateEvaluation(); // Simula PowerModes.Resume tras hibernación
        await secondEvalTcs.Task.WaitAsync(TimeSpan.FromSeconds(3));

        Assert.True(evalCount >= 2);
    }
}
