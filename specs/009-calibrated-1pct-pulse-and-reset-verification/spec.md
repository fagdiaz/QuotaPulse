# Spec 009 — Pulso Calibrado ~1 % y Verificación Real de Arranque de Reloj 5h

**Estado:** Activa (`2026-12-15`)
**Constitución:** `v1.2.0` (Principios I, II, V, VI, VII, VIII)

## Problema Observado en Producción (`pulse-ledger.jsonl`)
1. El techo heredado de `0.50 %` en Antigravity disparó un falso `CIRCUIT_BREAKER_TRIPPED` a las `08:50 ART` cuando la contabilidad reportó `1.01 %` (`remainingFraction = 0.989933`), bloqueando los pulsos automáticos durante 14 horas.
2. En Codex (`ChatGPT Plus`), un único `"Reply only: OK"` produjo `delta = 0 %` entero (`used_percent = 0`), dejando la ventana visualmente al `100 %` sin confirmar el consumo mínimo de `1 %`.

## Requisitos Funcionales
- **FR-009-01 (Objetivo Calibrado `~1 %`):** Los pulsos automáticos y manuales de Antigravity (`Gemini`/`Claude`) y Codex (`ChatGPT Plus`) apuntan a consumir `~1.0 %` de la ventana de 5 horas (configurable `0.1 %–2.5 %` AGY, `1 %–3 %` Codex; default `1.0 %` / `1 %`).
- **FR-009-02 (Disyuntor Calibrado sin Falsos Disparos):** Techo duro por defecto `3.0 %` en Antigravity (`hard cap 5.0 %`) y `3 %` en Codex (`hard cap 5 %`), siempre estrictamente por encima del objetivo.
- **FR-009-03 (Calibración Acotada + Re-verificación Fail-Closed):** Si el primer pulso deja `delta < objetivo` o sin `resetTimeUtc > UtcNow`, el motor puede ejecutar hasta `MaxCalibrationStepsPerPulse` (máx. `3` pasos) re-validando los candados de facturación antes de cada paso adicional y limpiando cada conversación sintética de Antigravity.
- **FR-009-04 (Verificación Honesta de Arranque de Reloj 5h):** Jamás reportar `PulsedSuccessfully` si tras los pasos acotados no se verifica `resetTimeUtc > UtcNow` y movimiento medible de cuota (`> 0 %` AGY, `>= 1 %` Codex); en ese caso registrar `PULSE_RESET_NOT_VERIFIED` / `CODEX_RESET_NOT_VERIFIED` y entrar en backoff sin bucles.
- **FR-009-05 (Settle Delay Real):** En runtime real (`TimeProvider.System`), aguardar `PostPulseSettleDelayMs` (default `3000 ms`, configurable `0–10000 ms`) tras el pulso antes de re-consultar `agy usage --json` para capturar el asentamiento contable del backend.
- **FR-009-06 (Exposición en UI):** Actualizar textos de menú/bandeja y agregar controles numéricos de `Objetivo pulso 5h (%)` y `Techo disyuntor (%)` en `ControlCenterForm`.

## Criterios de Aceptación
- Build Release (`0` warnings/errores), suite xUnit hermética `100 %` PASS (`0` tokens reales), auditoría CLI independiente (`agy --model gemini-4-carbon-high --mode plan --sandbox ... --print`) con veredicto `RATIFICADO`, y `speckit-stabilize` `7 / 7` PASS.
