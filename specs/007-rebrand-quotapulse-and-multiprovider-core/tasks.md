# Tareas — Spec 007 (`007-rebrand-quotapulse-and-multiprovider-core`)

- [x] T001 Renombrar solución y proyectos (`QuotaPulse.sln`, `QuotaPulse.Core`, `QuotaPulse.App`, `QuotaPulse.Tests`) y regenerar `QuotaPulse.ico` multi-resolución tri-arco.
- [x] T002 Renombrar namespaces, contratos (`QuotaPulseConfig`, `QuotaPulseState`, `QuotaPulsePaths`), Named Pipe, Mutex, autostart `HKCU\...\Run\QuotaPulse` y textos UI/CLI a `QuotaPulse`.
- [x] T003 Implementar contratos Multi-Proveedor (`ProviderKind`, `ProviderPlanInfo`, `PoolTarget.Codex`) y detección de plan activo Antigravity en `QuotaModels.cs` / `StorageServices.cs`, más migración segura desde `%LOCALAPPDATA%\AgyPulse`.
- [x] T004 Actualizar scripts (`generate-icon.ps1`, `publish.ps1`, `install-autostart.ps1`, `uninstall.ps1`) y `preflight_stabilize.ps1` a `QuotaPulse.sln` / `QuotaPulse.exe`.
- [x] T005 Actualizar tests xUnit (`QuotaPulse.Tests`) incluyendo pruebas de migración de datos legacy y detección de `ProviderPlanInfo` en `AgyUsageParser`.
- [x] T006 Actualizar gobernanza (`constitution.md` `v1.1.0`, `AGENTS.md`, `ROADMAP.md`, `DEVELOPMENT_LOG.md`, `prompt.txt`) y verificar `dotnet build -c Release`, `dotnet test` y `speckit-stabilize` `7/7 PASS`.
