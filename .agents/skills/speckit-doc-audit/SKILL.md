---
name: "speckit-doc-audit"
description: "Read-only documentation consistency audit skill for AgyPulse. Verifies synchronization across constitution.md, AGENTS.md, GUIA_SPECKIT.md, ROADMAP.md, MULTI_AGENT_FRAMEWORK.md, DOCUMENTATION_STATUS.md, and DEVELOPMENT_LOG.md."
---

# Speckit Doc Audit — AgyPulse (Read-Only)

Audita en solo lectura que ningún documento canónico contradiga el código, la Constitución `v1.0.0` ni el `ROADMAP.md`.

## Controles

1. Enlaces relativos válidos y bloques Mermaid sintácticamente limpios (etiquetas con caracteres especiales entre comillas).
2. `ROADMAP.md` sincronizado con `.specify/feature.json` y con evidencia real (`[I]` vs `[V]`).
3. `DEVELOPMENT_LOG.md` en orden cronológico inverso estricto sin reescrituras históricas.
4. Cero referencias residuales a tecnologías ajenas o secretos locales.
