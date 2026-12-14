# Plan 004: Workstation Utilities

- `src/AgyPulse.Core/Workspaces/MultiPoolCommandBuilder.cs`: quota-aware 3-Pool routing advisor & PowerShell 5.1 command / Handoff template generator.
- `src/AgyPulse.Core/Workspaces/SpecKitWorkspaceScanner.cs`: fast read-only scanner reading `.specify/feature.json`, `.git/HEAD`, and `prompt.txt` timestamps.
- `src/AgyPulse.App/Forms/WorkstationUtilityTabs.cs`: modular `TabPage` builders attached to `ControlCenterForm` for Tab 3 (3-Pool CLI Dispatcher) and Tab 4 (Conversations Hygiene & Spec Kit Workspaces).
- Wire `ResidentApplicationContext.cs` to pass `IAgyCliRunner` and workspace scan data into `ControlCenterForm`.
- Add hermetic xUnit tests in `tests/AgyPulse.Tests/WorkstationUtilitiesTests.cs`.
