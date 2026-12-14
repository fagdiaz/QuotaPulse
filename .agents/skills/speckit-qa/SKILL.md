---
name: "speckit-qa"
description: "Risk-based pre-implementation quality gate for AgyPulse specs. Run after speckit-plan/speckit-tasks and before speckit-implement to verify fail-closed billing lock coverage, Named Pipe/IPC safety, hermetic zero-token xUnit tests, and baseline .NET build integrity."
---

# Speckit QA — AgyPulse Pre-Implementation Gate

Evalúa y endurece la spec activa antes de escribir código productivo. Estricto en facturación cero-créditos, seguridad local y contratos; quirúrgico en alcance.

## 1. Cargar Contexto Mínimo

1. `.specify/feature.json`
2. `spec.md`, `plan.md`, `tasks.md` y checklists de la feature activa
3. `.specify/memory/constitution.md` (`v1.0.0`)
4. `docs/project_docs/ROADMAP.md`

## 2. Clasificación de Riesgo

- **LOW:** Documentación, textos o ajustes cosméticos sin cambios en contratos ni estado residente.
- **MEDIUM:** Vistas WinForms bajo demanda, formateo de métricas o utilidades de solo lectura sin ejecución de `agy.exe --print`.
- **HIGH:** `BillingAndSubscriptionGuard`, invocación de `agy.exe`, `PulseStateMachine`, `NamedPipeServerStream`, `Mutex`, `PowerModes.Resume`, `HKCU` autostart, limpieza de conversaciones o empaquetado.

## 3. Preflight Determinista

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& ".agents/skills/speckit-qa/scripts/preflight.ps1" -RunBuilds
```

Para riesgo `MEDIUM` o `HIGH`, contrastar contra [`references/risk-gates.md`](references/risk-gates.md) y parchar en `tasks.md` cualquier prueba negativa o control faltante antes de autorizar `$speckit-implement`.

## 4. Salida Concisa

```text
QA: PASS | FIXED | BLOCKED
Risk: LOW | MEDIUM | HIGH - motivo
Preflight: feature, checklists, git diff --check, build status
Findings: solo brechas accionables P0/P1/P2
Tasks changed: IDs o "none"
Proceed: yes | no
```
