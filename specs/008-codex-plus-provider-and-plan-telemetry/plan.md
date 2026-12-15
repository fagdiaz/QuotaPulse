# Plan de Implementación — Spec 008 (`008-codex-plus-provider-and-plan-telemetry`)

1. **Capa de Facturación y Telemetría Codex (`QuotaPulse.Core`):**
   - Extender `BillingBlockReason` con motivos explícitos de Codex.
   - Crear `src/QuotaPulse.Core/Billing/CodexBillingGuard.cs` (`FileSystemCodexBillingProbe`, `CodexTelemetrySnapshot`, `CodexBillingGuard`).
   - Crear `src/QuotaPulse.Core/Cli/CodexCliRunner.cs` (`ICodexCliRunner`, `CodexCommandBuilder`, `CodexJsonRpcParser`, `ProcessCodexCliRunner` con resolución segura de `codex.exe` / `node.exe + codex.js` y `Kill(entireProcessTree: true)`).
2. **Motor Multi-Proveedor (`PulseEngine.cs`):**
   - Integrar evaluación aislada por proveedor (`Antigravity` + `Codex`), fusión de `QuotaSnapshot` con `codex-5h`/`codex-weekly` + `AntigravityPlan`/`CodexPlan`, pulso `--ephemeral` con disyuntor entero independiente y soporte `PauseAsync`/`ResumeAsync` para `PoolTarget.Codex`.
3. **CLI, Residente, Bandeja Tri-Arco y Centro de Control 3-Pool (`QuotaPulse.App`):**
   - Actualizar `Program.cs`, `ResidentApplicationContext.cs`, `DynamicTrayIconFactory.cs`, `TrayHudController.cs` y `ControlCenterForm.cs` (3 tarjetas con badges de plan activo, relojes `5h` + `Semanal`, panel de ambos escudos y layout DPI-safe).
4. **Pruebas Herméticas xUnit, Auditoría Independiente y Entrega `v2.0.0`:**
   - Crear `tests/QuotaPulse.Tests/CodexProviderAndPlanTelemetryTests.cs` cubriendo el 100 % de las rutas del Cuádruple Candado, parser JSON-RPC, aislamiento entre proveedores, disyuntor Codex y UI 3-Pool STA (`0` tokens reales).
   - Ejecutar auditoría adversarial independiente en contexto aislado (`read-only`), remediar cualquier hallazgo, pasar `speckit-stabilize` `7/7 PASS`, publicar `QuotaPulse.exe` e instalar limpiamente migrando desde `AgyPulse`.
