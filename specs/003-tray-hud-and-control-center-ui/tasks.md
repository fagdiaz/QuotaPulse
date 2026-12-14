# Tasks 003: System Tray HUD & Dark-Mode Control Center UI

- [x] **T001** Implement `src/AgyPulse.App/Tray/DynamicTrayIconFactory.cs` and `src/AgyPulse.App/Tray/TrayHudController.cs` with `DestroyIcon` disposal and `FullScreenDetector` guard.
- [x] **T002** Implement `src/AgyPulse.App/Forms/DarkTheme.cs` and `src/AgyPulse.App/Forms/ControlCenterForm.cs` (Tab 1: Dual-Pool HUD & Sprint Radar; Tab 2: Billing Shield, Settings & JSONL Ledger).
- [x] **T003** Wire `ResidentApplicationContext.cs` to `TrayHudController` and on-demand `ControlCenterForm`, and guard `AttachConsole` in `Program.cs` when stdout is redirected.
- [x] **T004** Add STA WinForms fixture tests in `tests/AgyPulse.Tests/TrayAndControlCenterUiTests.cs` verifying icon disposal, Control Center handle creation, rendered quota values, and ledger rows.
- [x] **T005** Verify `dotnet build -c Release`, `dotnet test -c Release`, `speckit-stabilize`, `evidence.md`, `ROADMAP.md`, and `DEVELOPMENT_LOG.md`.
