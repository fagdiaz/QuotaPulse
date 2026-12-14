# Plan 002: Resident Daemon, Named Pipe IPC & Reversible Autostart

- Add `src/AgyPulse.Core/Ipc/NamedPipeIpc.cs` (`CurrentUserOnly`, bounded 64 KB reader, JSON request/response).
- Add `src/AgyPulse.Core/Autostart/RegistryRunAutostartManager.cs` (injectable HKCU subkey path for hermetic testing).
- Add `src/AgyPulse.Core/System/FullScreenDetector.cs` (`SHQueryUserNotificationState` P/Invoke).
- Add `src/AgyPulse.Core/Pulse/PulseSchedulerHost.cs` (async wakeable scheduler with `StateUpdated` event).
- Create `src/AgyPulse.App/AgyPulse.App.csproj` (`WinExe`, `UseWindowsForms=true`, `net8.0-windows10.0.19041.0`) and add it to `AgyPulse.sln`.
- Implement `src/AgyPulse.App/Program.cs` (console attach for CLI verbs, single-instance `Mutex`, IPC attach, `ResidentApplicationContext` with `PowerModes.Resume` subscription and clean disposal).
- Add hermetic xUnit tests in `tests/AgyPulse.Tests/ResidentIpcAndAutostartTests.cs`.
