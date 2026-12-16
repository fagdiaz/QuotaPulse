# Tasks — Spec 009 (`009-calibrated-1pct-pulse-and-reset-verification`)

- [x] **T01:** Actualizar `QuotaPulseConfig` y `Normalize()` en `StorageServices.cs` con parámetros calibrados `~1 %` y techos seguros.
- [x] **T02:** Agregar `BuildCalibratedPulseArgs` en `AgyCliRunner.cs` y `CodexCliRunner.cs` (`ICodexCliRunner.RunCalibratedPulseAsync`).
- [x] **T03:** Implementar bucle calibrado acotado, re-verificación de candados, espera de asentamiento y verificación de arranque de reloj 5h en `PulseEngine.cs`.
- [x] **T04:** Exponer objetivo `~1 %` y techo disyuntor en `ControlCenterForm.cs` y actualizar textos en `TrayHudController.cs`.
- [x] **T05:** Crear `CalibratedPulseAndResetVerificationTests.cs` y alinear pruebas previas (`0` tokens reales).
- [x] **T06:** Ejecutar auditoría independiente por CLI (`GOB-20261215-S009-AUDIT` + `R2 RATIFICADO`), remediar `P1-01`/`P1-02`, correr `speckit-stabilize` (`7/7 PASS`) y registrar minuta en `DEVELOPMENT_LOG.md`.
