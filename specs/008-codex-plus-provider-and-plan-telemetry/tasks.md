# Tareas — Spec 008 (`008-codex-plus-provider-and-plan-telemetry`)

- [x] T001 Implementar `CodexBillingGuard.cs` (`FileSystemCodexBillingProbe`, `CodexTelemetrySnapshot`, Cuádruple Candado fail-closed y detección de plan ChatGPT Plus/Pro/Team) y extender `BillingBlockReason`.
- [x] T002 Implementar `CodexCliRunner.cs` (`ICodexCliRunner`, `CodexCommandBuilder`, `CodexJsonRpcParser`, `ProcessCodexCliRunner` con resolución segura Windows y tree-kill).
- [x] T003 Integrar proveedor Codex en `PulseEngine.cs` con aislamiento total de fallos respecto a Antigravity, fusión de `QuotaSnapshot` y pulso `--ephemeral` con disyuntor independiente.
- [x] T004 Actualizar `Program.cs`, `ResidentApplicationContext.cs`, `DynamicTrayIconFactory.cs`, `TrayHudController.cs` y `ControlCenterForm.cs` con 3 tarjetas de relojes, badges de plan vigente (`Antigravity Pro` + `ChatGPT Plus`), ambos escudos y soporte CLI `--pool codex`.
- [x] T005 Agregar suite xUnit hermética `CodexProviderAndPlanTelemetryTests.cs` (`0` tokens reales) verificando Cuádruple Candado, parser JSON-RPC, aislamiento de proveedores, pulso `--ephemeral` y UI 3-Pool STA.
- [x] T006 Ejecutar auditoría adversarial independiente (`read-only`), remediar hallazgos, pasar `speckit-stabilize` `7/7 PASS`, publicar `QuotaPulse.exe` v2.0.0 e instalarlo limpiamente en `%LOCALAPPDATA%\QuotaPulse\bin`.
