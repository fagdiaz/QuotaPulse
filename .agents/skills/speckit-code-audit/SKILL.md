---
name: "speckit-code-audit"
description: "Autonomous read-only C#/.NET 8 code audit skill for AgyPulse. Checks Constitution v1.0.0 compliance: Triple Fail-Closed Zero Paid-Credits Lock, Named Pipe CurrentUserOnly ACLs, subprocess timeout/tree-kill, GDI/SystemEvents disposal, and Principle VIII 1-line flow comments."
---

# Speckit Code Audit — AgyPulse (Read-Only)

Ejecuta una auditoría estática y arquitectónica en solo lectura sin modificar archivos del repositorio.

## Lista de Verificación

1. **Constitución §I–§II (Facturación y Cuota):** Ninguna llamada `--print` sin triple verificación previa ni sin `--settings "{\"useG1Credits\":false}"`; disyuntor `<= 0.5 %`, piso semanal `15 %` y limpieza `agy conversations clean -y`.
2. **Constitución §III–§IV (Windows Residente):** `PipeOptions.CurrentUserOnly`, validación `PID + StartTime`, `PowerModes.Resume`, ausencia de robo de foco full-screen, liberación `DestroyIcon` / `Dispose` y límites de rotación JSONL.
3. **Constitución §V (Hermeticidad):** `0` invocaciones reales a `agy.exe` dentro de `tests/`.
4. **Constitución §VIII (Claridad de Flujo):** Comentarios `// <origen> -> <verbo + decisión> -> <efecto>` (`<= 110` chars) en métodos productivos no triviales, respetando exclusiones anti-bloat.
