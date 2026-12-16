# Roadmap Oficial — QuotaPulse

**Única fuente canónica de avance, prioridades y compuertas de cierre.**
**Última actualización:** `2026-12-15` (`GOB-20261215-01`)

Leyenda de estados (Constitución `v1.2.0` §V):
- `[x] [V]` Verificado en runtime / entorno real sobre el corte identificado.
- `[x] [I]` Implementado con compilación Release y pruebas automatizadas aisladas.
- `[ ] [P]` Pendiente (planificado en orden secuencial bajo Single-Spec §VI).
- `[ ] [B]` Bloqueado por dependencia externa explícita.

---

## Resumen Ejecutivo de Progreso

| Fase / Spec | Nombre | Estado | Riesgo | Entregable Principal |
| :--- | :--- | :---: | :---: | :--- |
| **Base 000** | Bootstrap Arquitectónico, Spec Kit y Gobernanza 3-Pools | `[x] [V]` | `LOW` | Repositorio, Spec Kit `0.8.15`, Constitución `v1.0.0`, Marco 3-Pools y skills CLI |
| **Spec 001** | `001-core-pulse-engine-and-billing-guard` | `[x] [V]` | `HIGH` | `AgyPulse.sln`, `AgyPulse.Core`, Triple Candado Cero Créditos Pagos, máquina de estados `<= 0.5 %`, limpieza de conversaciones y suite xUnit hermética (`13/13`) |
| **Spec 002** | `002-resident-daemon-ipc-and-autostart` | `[x] [V]` | `HIGH` | Residente de sesión (`--resident`), `Mutex` + Named Pipe IPC (`CurrentUserOnly`), `PowerModes.Resume`, subcomandos CLI y autostart reversible `HKCU Run` (`16/16`) |
| **Spec 003** | `003-tray-hud-and-control-center-ui` | `[x] [V]` | `MEDIUM` | Ícono dinámico en System Tray, detector de pantalla completa y ventana modo oscuro con Cuotas Dual-Pool, Radar de Sprint y Panel de Escudo/Ledger (`19/19`) |
| **Spec 004** | `004-workstation-utilities-and-pool-launcher` | `[x] [V]` | `MEDIUM` | Pestañas de utilidades: Despachador CLI Multi-Agente 3-Pools, Gestor `agy conversations` (`list`/`compact`/`clean`) y Monitor de Workspaces Spec Kit (`23/23`) |
| **Spec 005** | `005-packaging-soak-and-release-hardening` | `[x] [V]` | `HIGH` | Publicación portable `win-x64` (`AgyPulse.exe`), scripts `install-autostart`/`uninstall`, huella medida (`48.6 MB` RAM), auditoría independiente `AUD-01..09` remediada y `27/27` xUnit PASS |
| **Spec 006** | `006-dual-pool-claude-pulse-icon-and-ui-overhaul` | `[x] [V]` | `HIGH` | Ícono `AgyPulse.ico`, motor Dual-Pool (`Gemini + Claude` con desbloqueo semanal automático y disyuntores independientes), UI oscura moderna con barra lateral, menú de bandeja oscuro y relojes en vivo `5h` + `Semanal` (`31/31`) |
| **Spec 007** | `007-rebrand-quotapulse-and-multiprovider-core` | `[x] [V]` | `MEDIUM` | Rebranding integral a **`QuotaPulse`** (`QuotaPulse.sln`, `QuotaPulse.Core/App/Tests`, `QuotaPulse.ico` tri-arco, migración segura desde `%LOCALAPPDATA%\AgyPulse`, Named Pipe/Mutex/HKCU Run, Constitución `v1.1.0`) + contratos Multi-Proveedor (`ProviderKind`, `ProviderPlanInfo`, `PoolTarget.Codex`) (`34/34`) |
| **Spec 008** | `008-codex-plus-provider-and-plan-telemetry` | `[x] [V]` | `HIGH` | Proveedor **Codex (ChatGPT Plus/Pro)** vía `codex app-server --stdio`, Cuádruple Candado fail-closed (`OPENAI_API_KEY`/`CODEX_API_KEY`, `auth.json`, `planType`, `ordinaryUsageAllowed`/`credits`), pulso `--ephemeral`, detección y visualización de planes activos (`Antigravity Pro` + `ChatGPT Plus`), UI 3-Pool DPI-safe + bandeja tri-arco y auditoría independiente `GOB-20261214-09-AUDIT` + `R2` `RATIFICADO` (`41/41`) |
| **Spec 009** | `009-calibrated-1pct-pulse-and-reset-verification` | `[x] [V]` | `HIGH` | Pulso calibrado `~1 %` de la ventana de 5h (Antigravity + Codex) con verificación real post-pulso de arranque del reloj `5h`, techo de disyuntor calibrado (`3.0 %` AGY / `3 %–5 %` Codex), cero créditos pagos y auditoría CLI independiente `GOB-20261215-S009-R2` `RATIFICADO` (`50/50`) |
| **Spec 010** | `010-headless-background-service-and-ui-client-split` | `[x] [V]` | `HIGH` | Desacoplamiento físico en **`QuotaPulse.Service.exe`** (servicio headless 24/7 en sesión de usuario supervisado vía Task Scheduler `ONLOGON` con auto-reinicio, sin WinForms) + **`QuotaPulse.exe`** (app visual pura cliente IPC con banner `SERVICIO ACTIVO/DETENIDO`, PID, Uptime y botones Iniciar/Reiniciar/Detener) y auditoría CLI `GOB-20261215-S010-R2` `RATIFICADO` (`54/54`) |

**Avance global del portafolio:** `11 / 11` hitos cerrados (`100.0 %`).
**Puntero activo en `.specify/feature.json`:** `specs/010-headless-background-service-and-ui-client-split` *(cerrada, auditada `R2 RATIFICADO`, estabilizada `7/7 PASS`, publicada como `v2.1.0` y verificada en runtime real)*.

---

## Detalle de Hitos y Criterios de Cierre

### Base 000 — Bootstrap Arquitectónico, Spec Kit y Gobernanza 3-Pools (`GOB-20261214-01`)
- `[x] [V]` Inicialización de `F:\08 - Desarrollo\AgyPulse` con `specify init` (`v0.8.15`, integración `agy`, scripts `ps`, auto-commits Git deshabilitados en `.specify/extensions.yml`).
- `[x] [V]` Relevamiento empírico de contratos oficiales de `agy.exe` (`agy usage --json`, `useAiCredits`, `useG1Credits`, `--settings`, `agy conversations clean`).
- `[x] [V]` Ratificación inicial de `.specify/memory/constitution.md` (`v1.0.0`) con Principios I–VIII.
- `[x] [V]` Documentación canónica base (`scope-and-requirements.md`, `architecture-and-design.md`, `MULTI_AGENT_FRAMEWORK.md`, `RUNBOOK_DEV.md`, `GUIA_SPECKIT.md`, `AGENTS.md`) y skills adaptadas en `.agents/skills/`.

### Spec 001 — Core Pulse Engine & Fail-Closed Billing Guard (`specs/001-core-pulse-engine-and-billing-guard`)
- `[ ] [P]` Crear `AgyPulse.sln`, `src/AgyPulse.Core` y `tests/AgyPulse.Tests` (`net8.0-windows10.0.19041.0`).
- `[ ] [P]` Implementar `AgyUsageParser` sobre el esquema JSON real de `agy.exe usage --json`.
- `[ ] [P]` Implementar `BillingAndSubscriptionGuard` (Triple Candado: `config.json` `useAiCredits`, `settings.json` `useG1Credits` + variables de entorno de API Key, y `--settings "{\"useG1Credits\":false}"`).
- `[ ] [P]` Implementar `PulseStateMachine` (no-op si `remaining_fraction < 0.9999` y `reset_time > UtcNow`; piso semanal `15 %`; disyuntor `delta > 0.5 %`; modo `24/7` y horario activo) + `OrphanConversationCleaner` + `RotatedJsonlLedger`.
- `[ ] [P]` Suite xUnit sintética cubriendo el 100 % de las rutas de bloqueo de facturación, fallos de red/CLI y límites de cuota sin consumir tokens reales.

### Spec 002 — Resident Daemon, Named Pipe IPC & Reversible Autostart (`specs/002-resident-daemon-ipc-and-autostart`)
- `[ ] [P]` Crear `src/AgyPulse.App` con `Mutex` de sesión, servidor IPC `NamedPipeServerStream` (`PipeOptions.CurrentUserOnly`) y loop asíncrono cancelable con suscripción a `SystemEvents.PowerModeChanged` (`Resume`).
- `[ ] [P]` Implementar subcomandos CLI (`status [--json]`, `pulse-now`, `pause`, `resume`, `ui`, `autostart enable|disable|status`).
- `[ ] [P]` Implementar `RegistryRunAutostartManager` (`HKCU\Software\Microsoft\Windows\CurrentVersion\Run`) y pruebas sintéticas de registro/limpieza sobre claves de prueba aisladas.

### Spec 003 — System Tray HUD & Dark-Mode Control Center (`specs/003-tray-hud-and-control-center-ui`)
- `[ ] [P]` Implementar `TrayHudController` con íconos dinámicos generados en memoria (sin fugas de GDI `HICON`), tooltip con cuenta regresiva y `FullScreenDetector` (Principio IV).
- `[ ] [P]` Implementar `ControlCenterForm` (WinForms modo oscuro limpio y DPI-aware) con Tab 1 (*Cuotas Dual-Pool & Radar de Ventana Dulce*) y Tab 2 (*Escudo de Facturación, Configuración & Ledger JSONL*).

### Spec 004 — Workstation Utilities: 3-Pool CLI Dispatcher, Conversations & Spec Monitor (`specs/004-workstation-utilities-and-pool-launcher`)
- `[ ] [P]` Implementar Tab 3 (*Despachador Multi-Agente 3-Pools*): recomendación automática según cuota en vivo + copiado/lanzamiento de comandos CLI (`agy` / `codex`) y plantillas de Handoff.
- `[ ] [P]` Implementar Tab 4 (*Higiene `agy conversations` & Workspaces Spec Kit*): listado, compactación y limpieza segura con `--dry-run` / `--keep-recent`, más tarjetas de estado de repositorios Spec Kit locales.

### Spec 005 — Packaging, Resource Soak & v1.0.0 Release Hardening (`specs/005-packaging-soak-and-release-hardening`)
- `[ ] [P]` Scripts `scripts/publish.ps1`, `scripts/install-autostart.ps1` y `scripts/uninstall.ps1` (remoción limpia reversible).
- `[ ] [P]` Validación de huella residente (`< 0.2 %` CPU idle, `< 60 MB` RAM, `0` fugas de handles) y auditoría cruzada cross-family antes de etiquetar `v1.0.0`.
