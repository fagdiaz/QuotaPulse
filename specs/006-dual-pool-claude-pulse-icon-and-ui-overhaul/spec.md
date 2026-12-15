# Spec 006: Dual-Pool Pulse (Gemini + Claude), Live 5h/Weekly Clocks, Branded Icon & Dark UI Overhaul

**Feature Directory:** `specs/006-dual-pool-claude-pulse-icon-and-ui-overhaul`
**Status:** Active (`Single-Spec §VI`)
**Risk Classification:** `HIGH` (Dual-pool billing/subscription gating for both Gemini Pool B and Claude Pool C, independent circuit breakers, weekly unlock wakeup, WinForms aesthetic overhaul & GDI+ resource management)
**Canonical References:** `FR-01..FR-18`, Constitution `v1.0.0` §I–§VIII.

---

## 1. Objective

Upgrade `AgyPulse` from `v1.0.0` to **`v1.1.0`** delivering four major improvements requested by the user:
1. **Branded Multi-Resolution Icon (`AgyPulse.ico`):** Embedded in `AgyPulse.App.csproj` (`<ApplicationIcon>`), `ControlCenterForm.Icon`, Start Menu shortcut (`install-autostart.ps1`), and enhanced `DynamicTrayIconFactory` (dual-arc emblem reflecting live status of both pools).
2. **Full Dual-Pool Support (Pool B Gemini + Pool C Claude / 3P):**
   - Independent enable toggles (`GeminiPoolEnabled`, `ClaudePoolEnabled`), model configs (`gemini-4-hydrogen-low`, `claude-sonnet-5-5-low`), independent per-pool runtime state (`PoolRuntimeState`), and independent `0.5%` delta circuit breakers so one pool never blocks the other.
   - Automatic detection of `3p-weekly == 0` (`3p-5h.Disabled == true`) scheduling an automatic wake-up at `3p-weekly.reset_time + graceBufferSeconds` so Claude's 5h clock starts automatically as soon as weekly quota refreshes.
   - Sequential evaluation/pulsing inside `PulseEngine` (`_evalLock`) sharing the exact same Triple Fail-Closed Paid-Credits Lock (`useAiCredits`, `useG1Credits`, env vars, `--settings {"useG1Credits":false}`) and immediate `agy conversations clean -y <id>` cleanup for both pools.
   - CLI & IPC support for targeting a specific pool (`pulse-now [--pool gemini|claude|all]`, `resume [--pool gemini|claude|all]`).
3. **Prominent Live Dual-Reset Clocks (5-Hour + Weekly for Both Pools):**
   - Real-time ticking (`1s` UI timer, `0` tokens) visual clock tiles displaying BOTH the **5-Hour Reset Countdown (`HH:MM:SS` + local time)** AND the **Weekly Reset Countdown (`Dd HHh MMm` + local date/time)** for **Pool B (Gemini 4)** and **Pool C (Claude / 3P)**, plus a clear "Próximo Pulso Automático" indicator.
4. **Aesthetic & Functional Overhaul (Pro Native Dark WinForms):**
   - Replace default white-bordered WinForms `TabControl` chrome with a sleek **Left Navigation Sidebar (`#0B1120`)** + **Custom Rounded DoubleBuffered Cards** + **Custom Dark `ToolStripProfessionalRenderer`** for the System Tray menu.
   - Per-pool quick action buttons (`Pulso Gemini`, `Pulso Claude`), inline non-blocking status feedback toast inside the window, and quick `prompt.txt` preview dialog in the Workspaces view.
