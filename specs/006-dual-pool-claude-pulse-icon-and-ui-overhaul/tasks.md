# Tasks 006: Dual-Pool Pulse (Gemini + Claude), Live 5h/Weekly Clocks, Icon & Dark UI Overhaul

- [x] **T001** Generate multi-resolution branded icon `src/AgyPulse.App/Assets/AgyPulse.ico` (`16..256 px`) via `scripts/generate-icon.ps1`.
- [x] **T002** Upgrade `AgyPulse.Core` (`QuotaModels`, `StorageServices`, `AgyCliRunner`, `PulseEngine`, `NamedPipeIpc`, `MultiPoolCommandBuilder`) for independent Dual-Pool (`Gemini` + `Claude`) evaluation, `3p-weekly` unlock scheduling, independent `0.5%` breakers, and `v1.0.0` migration.
- [x] **T003** Embed `AgyPulse.ico` in `AgyPulse.App.csproj` + `install-autostart.ps1`, add dark `ToolStripProfessionalRenderer`, dual-arc `DynamicTrayIconFactory`, and CLI `--pool gemini|claude|all` support.
- [x] **T004** Overhaul `ControlCenterForm` and utility views with custom dark sidebar navigation, `RoundedCardPanel`, prominent live 5h + Weekly countdown clocks for both Gemini & Claude, per-pool pulse controls, inline feedback banner, `prompt.txt` preview, and responsive `FlowLayoutPanel` + `AutoScroll` fix (`S6-01`).
- [x] **T005** Add xUnit tests in `tests/AgyPulse.Tests/DualPoolClaudeAndUiOverhaulTests.cs`, run full `dotnet test -c Release`, independent isolated audit, `speckit-stabilize`, publish `v1.1.0`, reinstall live resident, and commit & push.
