# Spec 005: Packaging, Portable Publication, Resource Footprint & v1.0.0 Release Hardening

**Feature Directory:** `specs/005-packaging-soak-and-release-hardening`
**Status:** Active (`Single-Spec §VI`)
**Risk Classification:** `HIGH` (Portable executable publication, stable install/uninstall lifecycle, runtime RAM/handle check, independent isolated audit)
**Canonical References:** `NFR-01..NFR-05`, Constitution `v1.0.0` §IV, §V, §VII.

## Objective
1. Deliver `scripts/publish.ps1`, `scripts/install-autostart.ps1`, and `scripts/uninstall.ps1` separating the repo build (`publish/win-x64/AgyPulse.exe`) from the stable user runtime path (`%LOCALAPPDATA%\AgyPulse\bin\AgyPulse.exe`).
2. Publish `publish/win-x64/AgyPulse.exe` as a single-file portable `win-x64` executable and verify live resident startup, `status --json` output, Working Set RAM (`< 60 MB`), handle count, and clean IPC `shutdown` (`0` orphan processes).
3. Run an independent read-only audit (Pool B Isolated `Gemini 4 Carbon High` via CLI or isolated subagent since Pool A & Pool C are currently at `0%`) and pass all 7 `speckit-stabilize` gates.
