# AgyPulse

**Compañero Residente de Cuota de 5 Horas, Escudo Cero Créditos Pagos y Centro de Control Multi-Pool para Google Antigravity (`agy`) en Windows.**

---

## Qué Resuelve

1. **Reloj Móvil de 5 Horas Siempre Activo (`<= 0.5 %` techo duro):** En Antigravity, el temporizador de reinicio de 5 horas no corre mientras la cuota permanece al `100 %` sin uso. `AgyPulse` detecta por vía oficial (`agy usage --json`, `0` tokens) cuándo una ventana está en reposo y envía un único micro-pulso ultraligero (`gemini-4-hydrogen-low`, consumo típico `~0.02 %–0.15 %`) seguido de limpieza inmediata de la conversación sintética (`agy conversations clean -y <id>`). Así, cuando te sientas a trabajar, encuentras frecuentemente **~99.8 % disponible y el próximo reinicio a 1h–2h**.
2. **Triple Candado Fail-Closed Contra Créditos Pagos:** Jamás ejecuta pulsos si `useAiCredits` (IDE), `useG1Credits` (CLI) o variables de entorno de API Key están activos, si la suscripción no está vigente o si la cuota semanal baja del piso de reserva (`15 %` default), e inyecta siempre `--settings "{\"useG1Credits\":false}"` a nivel motor CLI.
3. **Centro de Control y Utilidades Bajo Demanda (`AgyPulse.exe`):**
   - **Bandeja del Sistema + Tablero Dual-Pool:** Porcentaje y cuenta regresiva local exacta para **Pool B (`Gemini 4`)** y **Pool C (`Claude / GPT`)**, con detector de **"⚡ Ventana Dulce de Sprint"**.
   - **Inspector de Escudo de Facturación y Ledger JSONL:** Estado en vivo de los 3 candados e historial auditado de pulsos (`%` y tokens).
   - **Despachador CLI Multi-Agente 3-Pools:** Recomendación en tiempo real según cuota disponible y generación/lanzamiento en 1 clic de comandos CLI (`agy` / `codex`) y handoffs `GOB-*`.
   - **Higiene de Conversaciones y Monitor Spec Kit:** Gestión visual de `agy conversations list/compact/clean` y acceso directo al estado de specs activas en `F:\08 - Desarrollo`.

---

## Navegación Rápida del Repositorio

- **Constitución (`v1.0.0`):** [`.specify/memory/constitution.md`](.specify/memory/constitution.md)
- **Instrucciones Operativas para Agentes:** [`AGENTS.md`](AGENTS.md)
- **Guía de Flujo Spec Kit:** [`GUIA_SPECKIT.md`](GUIA_SPECKIT.md)
- **Marco Multi-Agente y Órdenes CLI 3-Pools:** [`docs/project_docs/MULTI_AGENT_FRAMEWORK.md`](docs/project_docs/MULTI_AGENT_FRAMEWORK.md)
- **Alcance y Requisitos (`FR` / `NFR`):** [`docs/project_docs/scope-and-requirements.md`](docs/project_docs/scope-and-requirements.md)
- **Arquitectura y Diseño `.NET 8`:** [`docs/project_docs/architecture-and-design.md`](docs/project_docs/architecture-and-design.md)
- **Roadmap Oficial (`Specs 001..005`):** [`docs/project_docs/ROADMAP.md`](docs/project_docs/ROADMAP.md)
- **Runbook de Compilación y Verificación:** [`docs/audit/RUNBOOK_DEV.md`](docs/audit/RUNBOOK_DEV.md)
- **Bitácora Histórica de Desarrollo:** [`docs/audit/DEVELOPMENT_LOG.md`](docs/audit/DEVELOPMENT_LOG.md)
