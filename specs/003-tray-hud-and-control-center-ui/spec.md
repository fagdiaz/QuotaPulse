# Spec 003: System Tray HUD & Dark-Mode Control Center UI

**Feature Directory:** `specs/003-tray-hud-and-control-center-ui`
**Status:** Active (`Single-Spec §VI`)
**Risk Classification:** `MEDIUM` (WinForms STA UI thread affinity, GDI HICON disposal, Full-Screen Integrity, live config editing)
**Canonical References:** `FR-14..FR-16`, `NFR-01`, `NFR-02`, Constitution `v1.0.0` §IV, §V, §VIII.

## Objective
Implement `TrayHudController` (dynamic status icon, 63-char safe tooltip, context menu, Full-Screen Integrity check) and `ControlCenterForm` (dark-mode Windows 11 titlebar, Tab 1 Dual-Pool Quota HUD & Sprint Window Radar, Tab 2 Billing Shield Inspector, Settings & JSONL Pulse Ledger), disposing the window when closed to maintain low resident memory.
