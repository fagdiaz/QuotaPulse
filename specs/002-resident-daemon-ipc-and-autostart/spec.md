# Spec 002: Resident Daemon, Named Pipe IPC & Reversible Autostart

**Feature Directory:** `specs/002-resident-daemon-ipc-and-autostart`
**Status:** Active (`Single-Spec §VI`)
**Risk Classification:** `HIGH` (Named Pipe IPC ACLs, single-instance Mutex, Windows logon autostart, power-resume events)
**Canonical References:** `FR-10..FR-13`, `NFR-01`, `NFR-02`, Constitution `v1.0.0` §III, §IV, §V, §VIII.

---

## 1. Objective

Deliver `src/AgyPulse.App` (`AgyPulse.exe`) and supporting Core services for:
1. **User-Scoped Named Pipe IPC** (`PipeOptions.CurrentUserOnly`, bounded `64 KB` payload) connecting CLI/UI invocations to the single running resident instance.
2. **PulseSchedulerHost** driven by `PulseEngine` with wakeable UTC wait slices and immediate re-evaluation upon `SystemEvents.PowerModeChanged` (`PowerModes.Resume`).
3. **FullScreenDetector** (`SHQueryUserNotificationState`) guarding background alerts against interrupting full-screen apps.
4. **Reversible HKCU Autostart** (`RegistryRunAutostartManager`) with isolated synthetic-key xUnit tests.
5. **CLI Subcommands** on `AgyPulse.exe`: `--resident`, `ui`, `status [--json]`, `pulse-now`, `pause [--minutes N]`, `resume`, `autostart <enable|disable|status>`, `shutdown`.
