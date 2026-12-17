# Bitácora de Desarrollo y Auditoría — AgyPulse

> **Regla de Inmutabilidad (Constitución `v1.0.0` §VIII.4):** Este archivo es estrictamente histórico e inmutable frente a borrados o reescrituras. Al cierre de **cada** spec o hito de gobernanza, el Orquestador inserta exactamente una minuta concisa inmediatamente debajo de este bloque introductorio (orden cronológico inverso: lo más reciente arriba). El estado actual del proyecto vive únicamente en `docs/project_docs/ROADMAP.md`.

---

## 2026-12-17 · `GOB-20261217-01` — Hotfix `v2.1.1` (Calibración Real de Pulso Gemini: `gemini-4-neon-low` + Settle `12s`)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)` + Auditoría Independiente CLI (`GOB-20261217-V211-AUDIT`).
- **Diagnóstico Empírico (`pulse-ledger.jsonl` + medición `T+3s` vs `T+15s`):** `gemini-4-hydrogen-low` generaba una retención temporal del servidor de `~0,93 %` (mostrando `98,99 %` / `1,01 %` a los `3s`), que engañaba al motor y luego se liberaba dejando el consumo real en **`0,08 %` (`99,92 %` → redondeado a `100 %` en la UI)**. La prueba controlada con **`gemini-4-neon-low`** (`"Reply only: OK"`, `--settings {"useG1Credits":false}`) confirmó consumo permanente asentado de **`1,25 %`** (`T+15s`, sin rebote), alineado con Claude (`1,44 %`) y Codex (`1,0 %`).
- **Alcance Ejecutado:** Cambio de `AgyCommandBuilder.DefaultPulseModel` a `gemini-4-neon-low` con `MinimalPulsePrompt` en Paso 1 (`CalibratedPulsePrompt` solo en Paso > 1; Claude intacto), aumento de `PostPulseSettleDelayMs` de `3000 ms` → `12000 ms` (techo `20000 ms`) en `StorageServices.cs`, versión `2.1.1` en `Directory.Build.props`, y prueba de regresión en `CalibratedPulseAndResetVerificationTests.cs`.
- **Evidencia Verificada:** `dotnet build QuotaPulse.sln -c Release` (`0` warnings/errors); `55/55` xUnit PASS (`0` tokens reales); `speckit-stabilize` `7/7` PASS; publicación, reinstalación y `QuotaPulse.Service.exe v2.1.1` verificado activo en vivo.

## 2026-12-15 · `GOB-20261215-03` — Cierre `Spec 010` (`QuotaPulse v2.1.0`: Servicio Headless `QuotaPulse.Service.exe` + App Visual Pura `QuotaPulse.exe`)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)` + Auditoría Independiente CLI (`agy --model gemini-4-neon-medium --sandbox ... --print`, `GOB-20261215-S010-AUDIT` + `R2` `RATIFICADO`).
- **Alcance Ejecutado:** Creación del proyecto headless `src/QuotaPulse.Service` (`QuotaPulse.Service.exe`, `WinExe` sin WinForms, dueño exclusivo del Mutex de servicio, `PulseSchedulerHost` con detección de salto UTC tras suspensión y `ResidentIpcServer` con `health`/`save-config`/`shutdown`), `ServiceLifecycleManager.cs` (gestión segura de ciclo de vida con validación `PID + ProcessName + StartTime` y limpieza de tarea programada), refactorización de `src/QuotaPulse.App` (`VisualClientApplicationContext.cs`, `Program.cs`, `ControlCenterForm.cs`) en cliente visual puro con banner permanente `SERVICIO ACTIVO · Corriendo (PID · Uptime)` / `SERVICIO DETENIDO` y botones `Iniciar / Reiniciar / Detener` + CLI `service status|start|stop|restart`, y actualización de `Directory.Build.props` (`2.1.0`), `publish.ps1`, `install-autostart.ps1` (Tarea Programada `QuotaPulseService` `ONLOGON` + auto-reinicio + `HKCU Run`) y `uninstall.ps1`. Remediados los 5 hallazgos (`3 P1 + 2 P2`) y ratificados en `R2`.
- **Evidencia Verificada:** `dotnet build QuotaPulse.sln -c Release` (`0` warnings/errors); `dotnet test QuotaPulse.sln -c Release` (`54/54` PASS, `0` tokens reales); auditoría CLI `GOB-20261215-S010-R2` `RATIFICADO`; `speckit-stabilize` `7/7` PASS; publicación e instalación de `QuotaPulse.Service.exe` + `QuotaPulse.exe` en `%LOCALAPPDATA%\QuotaPulse\bin\` y verificación en vivo (`service status` + `status`, `0` tokens).
- **Pendiente / Próximo Paso:** Esperar confirmación explícita del usuario para `git commit`, tag `v2.1.0` y `git push` hacia `https://github.com/fagdiaz/QuotaPulse.git`.

## 2026-12-15 · `GOB-20261215-02` — Enmienda Constitución `v1.2.0` (CLI-First) y Cierre `Spec 009` (Pulso Calibrado `~1 %` + Verificación Real de Reloj 5h)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)` + Auditoría Independiente CLI (`agy --model gemini-4-neon-high --sandbox ... --print`, `GOB-20261215-S009-AUDIT` + `R2` `RATIFICADO`). *(Nota: `gemini-4-carbon` excedió timeout 4m en CLI; `Pool C` en `0 %` semanal y `Pool A` bajo piso semanal `8 %`, por lo que se aplicó la cadena determinista CLI en contexto aislado limpio.)*
- **Alcance Ejecutado:** Enmienda de `.specify/memory/constitution.md` (`v1.2.0`), `AGENTS.md` y `MULTI_AGENT_FRAMEWORK.md` (`v2.0.0`) institucionalizando operación CLI-First obligatoria; implementación en `StorageServices.cs`, `AgyCliRunner.cs`, `CodexCliRunner.cs`, `PulseEngine.cs`, `ControlCenterForm.cs` y `TrayHudController.cs` del pulso calibrado `~1 %` con pasos acotados (`<= 3`), re-verificación fail-closed de candados antes de cada paso `> 1`, espera de asentamiento en runtime (`3000 ms`), techo de disyuntor calibrado (`3.0 %` AGY / `3 %` Codex, hard cap `5 %`), verificación honesta de arranque de reloj 5h (`PULSE_RESET_NOT_VERIFIED` / `CODEX_RESET_NOT_VERIFIED`) y remediación de `P1-01`/`P1-02` (re-medición post-fallo parcial).
- **Evidencia Verificada:** `dotnet build QuotaPulse.sln -c Release` (`0` warnings/errors); `dotnet test QuotaPulse.sln -c Release` (`50/50` PASS, `0` tokens reales); auditoría CLI `GOB-20261215-S009-R2` `RATIFICADO`; `speckit-stabilize` `7/7` PASS.
- **Pendiente / Próximo Paso:** Activar `Spec 010` (`specs/010-headless-background-service-and-ui-client-split`) para desacoplar `QuotaPulse.Service.exe` (servicio headless en sesión de usuario) y `QuotaPulse.exe` (cliente visual puro con estado del servicio y controles Iniciar/Detener/Reiniciar).

## 2026-12-14 · `GOB-20261214-09` — Cierre `Spec 008` (`QuotaPulse v2.0.0`: Proveedor Codex ChatGPT Plus, Telemetría de Planes Activos y Auditoría `R2 RATIFICADO`)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)` + Auditoría Adversarial Independiente (`research · pro`, `GOB-20261214-09-AUDIT` + `R2`).
- **Alcance Ejecutado:** Implementación completa de `CodexBillingGuard.cs` (Cuádruple Candado fail-closed: `OPENAI_API_KEY`/`CODEX_API_KEY` en `Process`/`User`/`Machine`, `~/.codex/auth.json` `auth_mode == chatgpt`, `planType` elegible `plus`/`pro`/`team`/`business`/`enterprise`, `ordinaryUsageAllowed` y bloqueo de créditos extra/ilimitados), `CodexCliRunner.cs` (`codex app-server --stdio` JSON-RPC de `0` tokens + `codex exec --ephemeral` read-only con resolución directa `codex.exe`/`node.exe + codex.js` sin `cmd.exe` y tree-kill), integración aislada de fallos en `PulseEngine.cs` (cooldown anti-bucle por redondeo entero `0%`, fusión de `QuotaSnapshot` y estado agregado fail-closed), UI 3-Pool DPI-safe en `ControlCenterForm.cs` y `WorkstationUtilityTabs.cs` con badges de plan vigente (`Antigravity Pro` + `ChatGPT Plus`), bandeja tri-arco (`DynamicTrayIconFactory`/`TrayHudController`) y CLI `--pool gemini|claude|codex|all`. Remediados los 9 hallazgos (`P0-01`, `P1-01..04`, `P2-01..04`) y ratificados en `R2`.
- **Evidencia Verificada:** `dotnet build QuotaPulse.sln -c Release` (`0` warnings/errors); `dotnet test QuotaPulse.sln -c Release` (`41/41` PASS, `0` tokens reales); `speckit-stabilize` `7/7` PASS; publicación `QuotaPulse.exe v2.0.0`, migración limpia desde `AgyPulse` en `%LOCALAPPDATA%\QuotaPulse\bin\QuotaPulse.exe` y verificación `QuotaPulse.exe status` en vivo (`0` tokens).
- **Pendiente / Próximo Paso:** Renombre del repositorio remoto en GitHub (`AgyPulse` -> `QuotaPulse`), actualización de `origin` + `git commit` + tag `v2.0.0` + `push` previa autorización del usuario, y renombre final de la carpeta física / proyecto en Antigravity.

## 2026-12-14 · `GOB-20261214-08` — Cierre `Spec 007` (Rebranding Integral a `QuotaPulse` y Core Multi-Proveedor)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)`.
- **Alcance Ejecutado:** Renombre integral de solución, proyectos, namespaces, IPC (`QuotaPulse.<SID>`), Mutex, autostart `HKCU\...\Run\QuotaPulse`, scripts (`publish.ps1`, `install-autostart.ps1` con limpieza heredada de `AgyPulse`, `uninstall.ps1`, `generate-icon.ps1`), ícono multi-resolución tri-arco `QuotaPulse.ico`, enmienda de Constitución a `v1.1.0`, migración no destructiva desde `%LOCALAPPDATA%\AgyPulse`, y contratos Multi-Proveedor (`ProviderKind`, `ProviderPlanInfo`, `PoolTarget.Codex`) con detección de plan activo Antigravity.
- **Evidencia Verificada:** `dotnet build QuotaPulse.sln -c Release` (`0` warnings/errors); `dotnet test QuotaPulse.sln -c Release` (`34/34` PASS, `0` tokens reales); `speckit-stabilize` `7/7` PASS.
- **Pendiente / Próximo Paso:** Activar `Spec 008` (`specs/008-codex-plus-provider-and-plan-telemetry`) para implementar el proveedor Codex (ChatGPT Plus), su Cuádruple Candado, el dashboard 3-Pool con badges de plan activo y la auditoría adversarial independiente.

## 2026-12-14 · `GOB-20261214-07` — Cierre `Spec 006` (`v1.1.0` Dual-Pool `Gemini + Claude`, Ícono Propio y UI Oscura Moderna)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)` + Consulta Arquitectónica (`Principal Architect`, `pro`) + Auditoría Independiente (`GOB-20261214-07-AUDIT`).
- **Alcance Ejecutado:** Generación e incrustación de `src/AgyPulse.App/Assets/AgyPulse.ico` (`16..256 px`), motor Dual-Pool secuencial en `AgyPulse.Core` (`PoolTarget`, `PoolRuntimeState` retrocompatible con `v1.0.0`, pulso `claude-sonnet-5-5-low` con Triple Candado y limpieza automática, programación exacta al desbloqueo de `3p-weekly` y disyuntores `<= 0.5 %` independientes), rediseño estético sin cromo blanco de WinForms (barra lateral oscura, `RoundedCardPanel`, `DarkProgressBar`, menú de bandeja `DarkToolStripRenderer`, vista previa de `prompt.txt`, relojes en vivo de `5h` y `Semanal` para ambos pools y fix `S6-01` para DPI `125 %+`).
- **Evidencia Verificada:** `dotnet build -c Release` (`0` warnings/errors); `dotnet test -c Release` (`31/31` PASS, `0` tokens reales); `speckit-stabilize` `7/7` PASS; publicación `v1.1.0`, reinstalación en `%LOCALAPPDATA%\AgyPulse\bin\AgyPulse.exe` y `git push origin master --tags`.
- **Pendiente / Próximo Paso:** Disponible para feedback visual sobre `v1.1.0` en el escritorio del usuario.

## 2026-12-14 · `GOB-20261214-06` — Cierre `Spec 005`, Auditoría Independiente (`AUD-01..09`) y Entrega `v1.0.0`

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)` + Auditoría Independiente Read-Only (`Pool B Aislado`, `GOB-20261214-06` / `R2`, dado que `Pool A Codex` y `Pool C Claude 3p-weekly` estaban al `0 %`).
- **Alcance Ejecutado:** Creación de `scripts/publish.ps1`, `scripts/install-autostart.ps1` y `scripts/uninstall.ps1`; publicación de `publish/win-x64/AgyPulse.exe`; verificación runtime de huella (`WorkingSet = 48.64 MB`, `PrivateMem = 12.03 MB`, `Handles = 342`), IPC `status --json` y `shutdown` limpio (`0` huérfanos). Remediación integral de los 9 hallazgos (`AUD-01`..`AUD-09`): fail-closed post-pulso, no-op en `queryOnly` refresh, timeout IPC `150s` + guarda `Mutex` contra pulso duplicado, escape CRT PowerShell 5.1 `'{\"useG1Credits\":false}'`, `userSettings` no-objeto y ámbito `Machine`, protección `async void`/`IsDisposed`, robustez de scripts de instalación y cota exacta `64 KB` en `ReadBoundedLineAsync`.
- **Evidencia Verificada:** `dotnet build -c Release` (`0` warnings/errors); `dotnet test -c Release` (`27/27` PASS, `0` failed, `0` skipped, `0` tokens reales); `speckit-stabilize` `7/7` PASS.
- **Pendiente / Próximo Paso:** Listo para orden explícita del usuario de `git commit` inicial y/o ejecución de `.\scripts\install-autostart.ps1 -StartNow` para instalar y activar `AgyPulse` en el inicio de Windows.

## 2026-12-14 · `GOB-20261214-05` — Cierre `Spec 004` (`004-workstation-utilities-and-pool-launcher`)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)`.
- **Alcance Ejecutado:** Implementación de `MultiPoolCommandBuilder`, `SpecKitWorkspaceScanner` y las pestañas Tab 3 (*Despachador 3-Pools* con fallback automático ante cuota `0 %` de Pool C y comandos PowerShell 5.1 con `--settings useG1Credits=false`) y Tab 4 (*Higiene `agy conversations` & Workspaces Spec Kit*) integradas en `ControlCenterForm`.
- **Evidencia Verificada:** `dotnet build -c Release` (`0` warnings/errors); `dotnet test -c Release` (`23/23` PASS incluyendo prueba STA de las 4 pestañas).
- **Pendiente / Próximo Paso:** Activar `Spec 005` (`specs/005-packaging-soak-and-release-hardening`).

## 2026-12-14 · `GOB-20261214-04` — Cierre `Spec 003` (`003-tray-hud-and-control-center-ui`)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)`.
- **Alcance Ejecutado:** Implementación de `DynamicTrayIconFactory` (liberación explícita `DestroyIcon`), `TrayHudController` (tooltip `<= 63` chars, menú contextual y guarda `FullScreenDetector`), `DarkTheme` (barra DWM oscura Windows 11) y `ControlCenterForm` bajo demanda con Tab 1 (*Cuotas Dual-Pool & Radar Sprint*) y Tab 2 (*Escudo Triple Candado, Configuración y Ledger JSONL*), más protección de `AttachConsole` cuando `stdout` está redirigido.
- **Evidencia Verificada:** `dotnet build -c Release` (`0` warnings/errors); `dotnet test -c Release` (`19/19` PASS incluyendo fixture STA WinForms).
- **Pendiente / Próximo Paso:** Activar `Spec 004` (`specs/004-workstation-utilities-and-pool-launcher`).

## 2026-12-14 · `GOB-20261214-03` — Cierre `Spec 002` (`002-resident-daemon-ipc-and-autostart`)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)`.
- **Alcance Ejecutado:** Creación de `src/AgyPulse.App` (`WinExe`, `.NET 8`, `PerMonitorV2`), `ResidentIpcServer`/`ResidentIpcClient` (`PipeOptions.CurrentUserOnly`, límite `64 KB`), `RegistryRunAutostartManager` (`HKCU Run` reversible), `FullScreenDetector` (`SHQueryUserNotificationState`), `PulseSchedulerHost` (`PowerModes.Resume`) y subcomandos CLI (`status`, `pulse-now`, `pause`, `resume`, `autostart`, `shutdown`). Remediado deadlock de `FlushAsync` en Named Pipe ante payloads `> 64 KB`.
- **Evidencia Verificada:** `dotnet build -c Release` (`0` warnings/errors); `dotnet test -c Release` (`16/16` PASS); smoke runtime real `--resident` -> `status` -> `shutdown` con `0` procesos huérfanos y `0` tokens consumidos.
- **Pendiente / Próximo Paso:** Activar `Spec 003` (`specs/003-tray-hud-and-control-center-ui`).

## 2026-12-14 · `GOB-20261214-02` — Cierre `Spec 001` (`001-core-pulse-engine-and-billing-guard`)

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Neon (High)`.
- **Alcance Ejecutado:** Creación de `AgyPulse.sln`, `src/AgyPulse.Core` (`Cli`, `Quota`, `Billing`, `Storage`, `Pulse`) y `tests/AgyPulse.Tests`. Implementación completa del Triple Candado Fail-Closed contra créditos pagos (`useAiCredits`, `useG1Credits`, variables de API Key y `--settings "{\"useG1Credits\":false}"`), parser de `agy usage --json`, `SprintWindowAdvisor`, `PulseEngine` con no-op en ventana activa, piso semanal `15 %`, disyuntor `> 0.5 %`, limpieza automática `agy conversations clean -y <id>` con cola acotada de huérfanos y ledger JSONL rotado (`1 MB × 5`).
- **Evidencia Verificada:** `dotnet build AgyPulse.sln -c Release` (`0` warnings, `0` errors); `dotnet test AgyPulse.sln -c Release --no-build` (`13/13` PASS, `0` failed, `0` skipped, `0` tokens reales); `speckit-stabilize` `7/7` PASS.
- **Pendiente / Próximo Paso:** Activar `Spec 002` (`specs/002-resident-daemon-ipc-and-autostart`) en `.specify/feature.json`.

## 2026-12-14 · `GOB-20261214-01` — Bootstrap Arquitectónico, Spec Kit `v0.8.15` y Constitución `v1.0.0`

- **Agente / Pool / Modelo:** `Local AGY (Pool B)` · `Gemini 4 Carbon (High)` *(sesión fundacional de arquitectura y metodología previa al relevo de orquestación en `Gemini 4 Neon High`)*.
- **Alcance Ejecutado:**
  1. Relevamiento empírico en la estación local de los contratos oficiales de `agy.exe`: verificación de `agy usage --json` (`0` tokens, buckets `gemini-5h`, `gemini-weekly`, `3p-5h`, `3p-weekly` con `remaining_fraction` y `reset_time` UTC), flags de créditos pagos en IDE (`~/.gemini/config/config.json` -> `userSettings.useAiCredits`) y CLI (`~/.gemini/antigravity-cli/settings.json` -> `useG1Credits`), bloqueo en sesión `--settings "{\"useG1Credits\":false}"` e higiene `agy conversations clean -y <id>`.
  2. Inicialización del repositorio `F:\08 - Desarrollo\AgyPulse` con `specify init` (`specify-cli v0.8.15`, integración `agy`, scripts PowerShell `ps`, numeración secuencial) y desactivación de auto-commits automáticos en `.specify/extensions.yml`.
  3. Redacción de `.specify/memory/constitution.md` (`v1.0.0`) fusionando el Triple Candado Fail-Closed de cero créditos pagos, el motor de pulso mínimo (`<= 0.5 %` techo duro con `gemini-4-hydrogen-low`, piso semanal `15 %`, no-op en ventana activa), la disciplina de residente Windows sin UAC de `ResourceOptimizer` y la doctrina multi-agente 3-Pools + claridad de flujo (`Mode L`/`Mode T`) de `OneITB23` (`v2.2.0`).
  4. Creación de la documentación canónica (`scope-and-requirements.md`, `architecture-and-design.md`, `ROADMAP.md` con `Specs 001..005`, `MULTI_AGENT_FRAMEWORK.md`, `RUNBOOK_DEV.md`, `DOCUMENTATION_STATUS.md`, `AGENTS.md`, `GUIA_SPECKIT.md`, `PROMPT_CONTINUIDAD_AGY_CODEX.md`) e instalación de skills especializadas adaptadas en `.agents/skills/` (`agent-orchestrator`, `agent-auditor-architect`, `agent-hardening-tester`, `agent-debugger`, `agent-ui-ux`, `speckit-qa`, `speckit-stabilize`, `speckit-code-audit`, `speckit-doc-audit`).
- **Evidencia Verificada:** `specify init` exit `0`; `agy usage --json` verificado (`Gemini 5h: 97%`, `Gemini Weekly: 99%`, `3P Weekly: 0%`, `useAiCredits: False`); puntero `.specify/feature.json` posicionado en `specs/001-core-pulse-engine-and-billing-guard`.
- **Pendiente / Próximo Paso:** Relevo en este mismo chat a **`Gemini 4 Neon (High)`** (`Local AGY · Orquestador Maestro`) para iniciar `Spec 001` (`$speckit-specify` -> `$speckit-plan` -> `$speckit-tasks` -> `$speckit-qa` -> `$speckit-implement` -> `$speckit-stabilize`). Sin commits ejecutados (autoridad exclusiva del usuario).
