# Plan de Implementación — Spec 007 (`QuotaPulse` Rebrand & Multi-Provider Core)

1. **Estructura de Solución y Proyectos:**
   - Migrar `AgyPulse.sln` -> `QuotaPulse.sln`, `src/AgyPulse.Core` -> `src/QuotaPulse.Core`, `src/AgyPulse.App` -> `src/QuotaPulse.App`, `tests/AgyPulse.Tests` -> `tests/QuotaPulse.Tests`.
   - Regenerar `src/QuotaPulse.App/Assets/QuotaPulse.ico` (emblema tri-arco Esmeralda + Violeta + Cyan) mediante `scripts/generate-icon.ps1`.
2. **Identidad de Runtime & Migración Limpia:**
   - Actualizar namespaces, `QuotaPulseConfig`, `QuotaPulseState`, `QuotaPulsePaths` (con migración no destructiva desde `%LOCALAPPDATA%\AgyPulse`), `IpcPipeName`, `RegistryRunAutostartManager`, `Program.cs`, `TrayHudController` y `ControlCenterForm`.
   - Actualizar `scripts/publish.ps1`, `scripts/install-autostart.ps1` (limpieza de `AgyPulse` heredado), `scripts/uninstall.ps1` y `.agents/skills/speckit-stabilize/scripts/preflight_stabilize.ps1`.
3. **Contratos Multi-Proveedor y Telemetría de Plan Activo:**
   - Agregar `ProviderKind`, `ProviderPlanInfo`, `PoolTarget.Codex`, campos `CodexFiveHour`/`CodexWeekly`/`AntigravityPlan`/`CodexPlan` en `QuotaSnapshot`, y soporte en `AgyUsageParser`, `QuotaPulseConfig` y `QuotaPulseState`.
4. **Gobernanza y Validación:**
   - Enmendar Constitución a `v1.1.0` (Sync Impact Report para `QuotaPulse` Multi-Proveedor), sincronizar `AGENTS.md`, `ROADMAP.md`, `DEVELOPMENT_LOG.md` y validar con `dotnet build -c Release`, `dotnet test -c Release --no-build` y `preflight_stabilize.ps1 -RunTests $true -Certify`.
