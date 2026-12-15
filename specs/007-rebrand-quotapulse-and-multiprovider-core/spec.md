# Spec 007 — Rebranding Integral a `QuotaPulse` y Core Multi-Proveedor

- **Estado:** En implementación (`2026-12-14`)
- **Versión objetivo:** `2.0.0` (Base Multi-Proveedor)
- **Precedencia:** `.specify/memory/constitution.md` (`v1.1.0`)

## 1. Objetivo

Evolucionar la identidad del proyecto de `AgyPulse` a **`QuotaPulse`** en toda la solución `.NET 8`, binarios, ícono multi-resolución, rutas de sistema Windows (`%LOCALAPPDATA%\QuotaPulse`, Named Pipe, Mutex, `HKCU\...\Run`, Menú Inicio), scripts de empaquetado/instalación, skills y documentación canónica, introduciendo al mismo tiempo las abstracciones **Multi-Proveedor (`ProviderKind`, `ProviderPlanInfo`, `PoolTarget.Codex`)** y detección del plan activo en Antigravity para habilitar `Spec 008` (Codex / ChatGPT Plus) sin rupturas.

## 2. Requisitos Funcionales y de Seguridad

- **FR-20:** Renombre integral `AgyPulse` -> `QuotaPulse` en solución (`QuotaPulse.sln`), proyectos (`QuotaPulse.Core`, `QuotaPulse.App`, `QuotaPulse.Tests`), namespaces, ensamblado (`QuotaPulse.exe`), ícono (`QuotaPulse.ico` con emblema tri-arco Gemini + Claude + Codex), Named Pipe (`QuotaPulse.<SID>`), Mutex (`Local\QuotaPulse.<SID>.ResidentMutex`) y autostart (`HKCU\...\Run\QuotaPulse`).
- **FR-21:** Migración no destructiva única de preferencias (`config.json`, `state.json`) desde `%LOCALAPPDATA%\AgyPulse` hacia `%LOCALAPPDATA%\QuotaPulse` cuando el nuevo directorio aún no posee dichos archivos, y limpieza segura del residente/autostart/acceso directo heredado `AgyPulse` en `install-autostart.ps1`.
- **FR-22:** Contratos Multi-Proveedor y Telemetría de Plan Activo en `QuotaPulse.Core`:
  - `ProviderKind` (`Antigravity`, `Codex`), `PoolTarget` (`Gemini`, `Claude`, `Codex`, `All`), `ProviderPlanInfo` (`PlanName`, `PlanCode`, `IsActiveSubscription`, `IsAutoDetected`, `DetectionSource`).
  - `AgyUsageParser` detecta campos explícitos de plan/tier si `agy usage --json` los expone y, ante suscripción activa verificada, informa `AntigravityPlan` con etiqueta configurable (`AntigravityPlanFallbackLabel`, por defecto `"Antigravity Pro"`).
  - `QuotaPulseConfig` y `QuotaPulseState` preparados para `CodexPoolEnabled`, `CodexPulseModelId`, `CodexMaxAllowedDeltaPercent`, `CodexState` y `LastCodexBillingSummary` manteniendo retrocompatibilidad con JSON previos.
- **NFR-06:** Mantener intacto el Triple Candado Fail-Closed de cero créditos pagos, compilación Release con `TreatWarningsAsErrors=true` (`0` warnings/errors), suite xUnit 100 % hermética (`0` tokens reales) y `speckit-stabilize` `7/7 PASS`.
