# Tasks 002: Resident Daemon, Named Pipe IPC & Reversible Autostart

- [x] **T001** Implement `src/AgyPulse.Core/Ipc/NamedPipeIpc.cs` with `PipeOptions.CurrentUserOnly`, bounded payload size, and concurrent client loop.
- [x] **T002** Implement `src/AgyPulse.Core/Autostart/RegistryRunAutostartManager.cs` and `src/AgyPulse.Core/System/FullScreenDetector.cs`.
- [x] **T003** Implement `src/AgyPulse.Core/Pulse/PulseSchedulerHost.cs` with wakeable UTC schedule and `TriggerImmediateEvaluation()`.
- [x] **T004** Create `src/AgyPulse.App/AgyPulse.App.csproj` (`WinExe`, WinForms, `PerMonitorV2`), register in `AgyPulse.sln`, and implement `Program.cs` + `ResidentApplicationContext.cs` (single-instance Mutex, `PowerModes.Resume`, CLI verbs).
- [x] **T005** Add hermetic xUnit tests in `tests/AgyPulse.Tests/ResidentIpcAndAutostartTests.cs` (IPC round-trip, concurrent calls, oversized rejection, isolated HKCU registry key enable/disable, scheduler wake trigger).
- [x] **T006** Verify `dotnet build -c Release`, `dotnet test -c Release`, live read-only `AgyPulse.exe status --json`, `speckit-stabilize`, `evidence.md`, `ROADMAP.md`, and `DEVELOPMENT_LOG.md`.
