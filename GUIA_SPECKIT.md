# Guía Operativa de Spec Kit para AgyPulse

**Corte de revisión:** `2026-12-14` (Alineada con Constitución `v1.0.0`, Doctrina 3-Pools §VII, Claridad del Flujo §VIII y Compuerta `speckit-stabilize`)
**Ámbito:** Guía metodológica para planificar, auditar, implementar y cerrar especificaciones de `AgyPulse` (`.NET 8` Windows Residente + WinForms + CLI) mediante las skills en `.agents/skills/`.

---

## 1. Propósito y Principio Rector

Spec Kit convierte cada unidad coherente de trabajo en artefactos verificables antes de tocar código productivo. En `AgyPulse`, donde un defecto podría consumir créditos pagos, abrir ventanas intrusivas o dejar procesos huérfanos en Windows, **ninguna línea de código se implementa sin pasar antes por especificación, tareas trazables y preflight de riesgo (`speckit-qa`)**.

---

## 2. Flujo Completo de una Spec (Single-Spec §VI)

```mermaid
flowchart LR
    A["$speckit-specify"] --> B{"¿Ambigüedad material?"}
    B -->|Sí| C["$speckit-clarify"]
    B -->|No| D["$speckit-plan"]
    C --> D
    D --> E["$speckit-tasks"]
    E --> F["$speckit-analyze"]
    F --> G["$speckit-qa"]
    G -->|PASS / FIXED| H["$speckit-implement"]
    G -->|BLOCKED| I["Ajustar contratos o tareas"]
    I --> F
    H --> J["Revisión Independiente\n(Pool C / Pool A / Pool B Aislado)"]
    J --> K["$speckit-stabilize (7 compuertas)"]
    K -->|PASS| L["Minuta DEVELOPMENT_LOG + prompt.txt\nEsperar autorización Git del usuario"]
    K -->|BLOCKED| I
```

### Invocación de Skills en Antigravity
Las skills instaladas en `.agents/skills/` se invocan mencionando su nombre con `$` o `/` en el chat del Orquestador (`Gemini 4 Neon High`):

1. **`$speckit-specify <descripción>`**: Crea `specs/<NNN>-<slug>/spec.md`, `checklists/requirements.md` y actualiza `.specify/feature.json`.
2. **`$speckit-clarify`**: Solo si quedan decisiones con impacto real en facturación, seguridad, UX o persistencia que no estén ya definidas en `scope-and-requirements.md` o `architecture-and-design.md`.
3. **`$speckit-plan`**: Contrasta con la Constitución `v1.0.0` y genera `plan.md` (y contratos IPC/JSON si aplican).
4. **`$speckit-tasks`**: Genera `tasks.md` con IDs únicos (`T001`, `T002`...), dependencias, rutas exactas en `src/` y `tests/` y pruebas herméticas primero.
5. **`$speckit-analyze`**: Verifica trazabilidad entre `spec.md`, `plan.md` y `tasks.md` sin editar código.
6. **`$speckit-qa`**: Clasifica riesgo (`LOW` / `MEDIUM` / `HIGH`) y verifica que las compuertas críticas (Triple Candado cero créditos pagos, ACLs de Named Pipe, limpieza de `HICON`/handles, `0` consumo de tokens reales en xUnit) estén cubiertas en `tasks.md`.
7. **`$speckit-implement`**: Ejecuta `tasks.md` en orden de dependencia, respetando comentarios de flujo de 1 línea (`<= 110` chars, `Mode L`) y marcando `[x]` solo tras evidencia real.
8. **`$speckit-stabilize`**: Ejecuta las **7 compuertas obligatorias** (`git diff --check`, escaneo de secretos, auditoría de candado `useG1Credits:false`, `dotnet build -c Release`, `dotnet test -c Release`, consistencia documental y DoD de la spec), actualiza `ROADMAP.md`, agrega la minuta superior en `docs/audit/DEVELOPMENT_LOG.md` y sincroniza `prompt.txt` sin hacer `git commit` automático.

---

## 3. Catálogo de Skills Instaladas en `.agents/skills/`

| Skill | Categoría | Propósito en AgyPulse |
| :--- | :--- | :--- |
| `speckit-specify`, `clarify`, `plan`, `tasks`, `checklist`, `analyze`, `implement`, `constitution`, `taskstoissues` | Core Spec Kit (`v0.8.15`) | Ciclo estándar de diseño, planificación y ejecución trazable |
| `speckit-qa` | Compuerta Pre-Código | Preflight determinista y validación de riesgo (`LOW`/`MEDIUM`/`HIGH`) antes de implementar |
| `speckit-stabilize` | Compuerta de Cierre | 7 gates de compilación Release `.NET 8`, xUnit hermético, cero secretos, candado de créditos y DoD |
| `speckit-code-audit` / `speckit-doc-audit` | Auditoría Read-Only | Revisión forense de seguridad/concurrencia C# y sincronización entre docs canónicos |
| `agent-orchestrator` | Rol Pool B (`Neon High`) | Gobernanza del Integrador único, `PersistentHandoffLedger.ps1` y despacho 3-Pools |
| `agent-auditor-architect` | Rol Canal 1 (`Astra` / `Opus` / `Carbon`) | Auditoría adversarial del Triple Candado de facturación, IPC Named Pipes, proceso residente y autostart |
| `agent-hardening-tester` | Rol Canal 2 (`Sol` / `Sonnet` / `Neon`) | Casos extremos xUnit: saltos de reloj UTC, `PowerModes.Resume`, JSON corrupto, disyuntor `> 0.5 %` |
| `agent-debugger` | Diagnóstico Forense | Análisis de bloqueos IPC, timers, códigos de salida de `agy.exe` y trazas JSONL |
| `agent-ui-ux` | Desktop UX Windows | Ergonomía modo oscuro WinForms, escalado High-DPI, cero fugas GDI e integridad full-screen |
| `speckit-git-*` | Auxiliares Git | Operaciones Git explícitas; **nunca** autorizan commits ni pushes automáticos |

---

## 4. Estados de Evidencia y Definition of Done

- **`[x] [I]`**: Implementado con `dotnet build -c Release` (`0` warnings, `0` errors) y tests xUnit herméticos pasando.
- **`[x] [V]`**: Ejecutado y comprobado además en runtime real de Windows sobre el commit candidato, con limpieza verificada de procesos/recursos.
- **`[ ] [P]`**: Pendiente.
- **`[ ] [B]`**: Bloqueado por dependencia explícita.

**Ninguna spec se declara cerrada** sin: `100 %` de tareas resueltas o bloqueadas honestamente, `evidence.md` completo, `speckit-stabilize` en `PASS`, `ROADMAP.md` actualizado desde evidencia, **minuta automática** al tope de `docs/audit/DEVELOPMENT_LOG.md` y `prompt.txt` actualizado esperando orden explícita del usuario para `git commit`.
