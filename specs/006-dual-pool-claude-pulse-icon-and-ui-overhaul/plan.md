# Plan 006: Dual-Pool Pulse (Gemini + Claude), Live 5h/Weekly Clocks, Icon & Dark UI Overhaul

1. **Core Models (`QuotaModels.cs`, `StorageServices.cs`):**
   - Add `PoolTarget` enum (`Gemini`, `Claude`, `All`).
   - Add `PoolRuntimeState` (`GeminiState`, `ClaudeState`) on `AgyPulseState` with zero-breakage migration from `v1.0.0` `state.json`.
   - Add `GeminiPoolEnabled`, `ClaudePoolEnabled`, `GeminiPulseModelId`, `ClaudePulseModelId` on `AgyPulseConfig` with fallback from legacy `PulseModelId`.
   - Add optional `PoolTarget? Pool = null` on `PulseLedgerEntry` and `FormatLongDuration` (`Dd HHh MMm`) in `SprintWindowAdvisor`.
2. **Dual-Pool Pulse Engine (`AgyCliRunner.cs`, `PulseEngine.cs`, `NamedPipeIpc.cs`, `Program.cs`):**
   - Add `DefaultClaudePulseModel = "claude-sonnet-5-5-low"` in `AgyCommandBuilder`.
   - Refactor `PulseEngine.EvaluateCoreAsync` to share Gates 1–3 (`BillingAndSubscriptionGuard` + single `agy usage --json`) and evaluate/pulse Gemini then Claude sequentially with independent `<= 0.5%` breakers and weekly unlock scheduling (`3p-weekly == 0` -> wake at `3p-weekly.ResetTimeUtc + GraceBufferSeconds`).
   - Extend `IpcRequest(Target = PoolTarget.All)` and CLI verbs (`pulse-now|pause|resume --pool gemini|claude|all`).
   - Fix `MultiPoolCommandBuilder` PS 5.1 command to pass `$p = Get-Content -Raw ...; agy ... --print $p`.
3. **Branded Icon & Modern Dark WinForms UI (`AgyPulse.App`):**
   - Embed `Assets\AgyPulse.ico` (`16..256 px`), set `<Version>1.1.0</Version>`, apply icon to `ControlCenterForm`, Start Menu shortcut (`install-autostart.ps1`), and dual-arc `DynamicTrayIconFactory`.
   - Add custom `DarkToolStripRenderer` for dark System Tray context menu.
   - Replace WinForms `TabControl` in `ControlCenterForm` with a custom Left Sidebar Navigation Rail (`#0B1120`), `RoundedCardPanel` (`DoubleBuffered`), **Live Dual-Reset Clocks (5h + Weekly)** for Gemini & Claude, per-pool pulse buttons, inline toast bar, and `prompt.txt` preview dialog.
4. **Verification:** Expand xUnit tests for Claude Pool C unlock, dual-pool independent breakers, legacy `state.json` migration, and redesigned STA WinForms controls; audit, publish `v1.1.0`, reinstall running resident, commit & push.
