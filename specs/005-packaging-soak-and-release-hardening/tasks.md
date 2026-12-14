# Tasks 005: Packaging, Resource Footprint & Release Hardening

- [x] **T001** Create `scripts/publish.ps1` producing `publish/win-x64/AgyPulse.exe` (single-file portable `win-x64`).
- [x] **T002** Create `scripts/install-autostart.ps1` and `scripts/uninstall.ps1` for reversible promotion to `%LOCALAPPDATA%\AgyPulse\bin\AgyPulse.exe`, Start Menu shortcut, and `HKCU Run`.
- [x] **T003** Execute `scripts/publish.ps1`, run live portable smoke (`--resident` -> `status --json` -> RAM/handle check -> `shutdown` -> verify `0` orphan processes).
- [x] **T004** Execute independent isolated read-only audit (`GOB-20261214-06` & `R2`) checking Billing Triple Lock, Named Pipe ACLs, GDI disposal, and Flow Clarity comments; remediate all 9 P1/P2 findings (`AUD-01`..`AUD-09`).
- [x] **T005** Run `speckit-stabilize` (`7/7` PASS), record `evidence.md`, update `ROADMAP.md`, `DEVELOPMENT_LOG.md`, and `prompt.txt`.
