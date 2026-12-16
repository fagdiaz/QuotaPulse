# Spec 010 — Servicio Headless Independiente (`QuotaPulse.Service.exe`) + App Visual Pura (`QuotaPulse.exe`)

**Estado:** Activa (`2026-12-15`)
**Constitución:** `v1.2.0` (Principios III, IV, V, VI, VII, VIII)

## Problema a Resolver
Hoy `QuotaPulse.exe` combina el motor de pulsos (`PulseSchedulerHost`) y la interfaz WinForms en el mismo proceso: si el usuario cierra la app desde la bandeja, los pulsos automáticos se detienen, y la UI no refleja un estado explícito de servicio independiente (`ACTIVO / Corriendo` vs `DETENIDO`).

## Requisitos Funcionales
- **FR-010-01 (Servicio Headless Dedicado):** Crear `src/QuotaPulse.Service` (`QuotaPulse.Service.exe`, `WinExe` sin WinForms ni ventana) que corre 24/7 en la sesión del usuario actual (acceso seguro a credenciales OAuth/DPAPI de `agy` y `codex` sin `Session 0`/`LocalSystem`), dueño exclusivo del `Mutex` de servicio, `PulseSchedulerHost` (con detector de salto de reloj UTC tras suspensión) y `ResidentIpcServer` (`PipeOptions.CurrentUserOnly`).
- **FR-010-02 (Contrato IPC de Salud y Configuración):** Extender `IpcRequest`/`IpcResponse` con `ServiceHealthInfo` (`IsRunning`, `Pid`, `StartedAtUtc`, `UptimeSeconds`, `Version`, `ExecutablePath`, `NextScheduledCheckUtc`, `AutostartEnabled`), comando `health` (`0` tokens) y `save-config` para aplicar cambios desde la app visual sin reiniciar el servicio.
- **FR-010-03 (App Visual Pura Cliente IPC):** Refactorizar `QuotaPulse.App` (`QuotaPulse.exe`) para que NO ejecute el scheduler ni el servidor IPC del motor: actúa como cliente visual puro. Cerrar `QuotaPulse.exe` cierra solo la UI mientras `QuotaPulse.Service.exe` continúa corriendo en segundo plano.
- **FR-010-04 (Estado de Servicio y Controles en UI):** Mostrar de forma prominente en el Dashboard y la barra lateral:
  - `🟢 SERVICIO ACTIVO · Corriendo (PID · Uptime)` o `🔴 SERVICIO DETENIDO`
  - Botones `Iniciar Servicio`, `Reiniciar Servicio` y `Detener Servicio`
  - Sincronización automática periódica (`3s`, `0` tokens IPC) con fallback solo lectura a `state.json` cuando el servicio está detenido.
- **FR-010-05 (CLI `service` y Registro Supervisado):** Soportar `QuotaPulse.exe service status|start|stop|restart`, y actualizar `publish.ps1`, `install-autostart.ps1` (Programador de Tareas Windows `ONLOGON` con auto-reinicio + `HKCU\...\Run` apuntando a `QuotaPulse.Service.exe`, y acceso directo `QuotaPulse.lnk` apuntando a `QuotaPulse.exe`) y `uninstall.ps1`.
