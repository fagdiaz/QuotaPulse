# Tasks 004: Workstation Utilities

- [x] **T001** Implement `src/AgyPulse.Core/Workspaces/MultiPoolCommandBuilder.cs` (live quota routing across Pool B/C/A, PowerShell 5.1 commands with `useG1Credits:false`, Handoff template).
- [x] **T002** Implement `src/AgyPulse.Core/Workspaces/SpecKitWorkspaceScanner.cs` (reads `.specify/feature.json`, `.git/HEAD`, and `prompt.txt`).
- [x] **T003** Implement `src/AgyPulse.App/Forms/WorkstationUtilityTabs.cs` and attach Tab 3 + Tab 4 inside `ControlCenterForm.cs` and `ResidentApplicationContext.cs`.
- [x] **T004** Add xUnit tests in `tests/AgyPulse.Tests/WorkstationUtilitiesTests.cs` covering quota-aware fallback routing, CLI hardlock string verification, synthetic repo scanning, and 4-tab STA UI handle rendering.
- [x] **T005** Run `dotnet build -c Release`, `dotnet test -c Release`, `speckit-stabilize`, and record `evidence.md`, `ROADMAP.md`, and `DEVELOPMENT_LOG.md`.
