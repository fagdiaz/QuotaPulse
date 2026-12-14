# Continuidad Operativa de AgyPulse · Orquestación 3-Pools (`Local AGY` + `Pool C` + `Pool A`)

Este protocolo rige el trabajo continuo entre **`Local AGY` (`Pool B · Gemini 4 Neon · Alto`)**, la revisión cross-family en **`Pool C` (`Claude Opus 5.5` / `Claude Sonnet 5.5`)**, los canales externos de **`Pool A` (`Codex 6.2 Astra` / `6.2 Sol`)** y el fallback aislado en **`Pool B` (`Gemini 4 Carbon · Alto`)**, bajo la **Constitución `v1.0.0`** (`.specify/memory/constitution.md`) y `AGENTS.md`.

## Ciclo Operativo por Turno / Spec

1. **Verificar contexto y cuota antes de actuar:**
   - Leer `.specify/feature.json`, `docs/project_docs/ROADMAP.md` y `prompt.txt`.
   - Ejecutar `agy usage --json` (`0` tokens): confirmar que `gemini-5h` esté por encima del `10 %` y verificar disponibilidad de `Pool C` (`3p-*`) para enrutar futuras auditorías.
2. **Respetar Single-Spec e Integración Única en Disco:**
   - Trabajar exclusivamente sobre la spec activa en `.specify/feature.json` (`Spec 001` → `002` → `003` → `004` → `005`).
   - `Local AGY` (`Gemini 4 Neon · Alto`) es el único escritor en disco y quien ejecuta `dotnet build -c Release`, `dotnet test -c Release` y `speckit-stabilize`.
3. **Auditoría Independiente sin Bloqueos (Prohibida la Auto-Ratificación):**
   - Despachar revisión `read-only` acotada (`1–2` módulos o diff exacto) usando las órdenes PowerShell de `docs/project_docs/MULTI_AGENT_FRAMEWORK.md` §3:
     - **Ruta Cross-Family:** `Pool C` (`agy --model claude-sonnet-5-5-high` / `claude-opus-5-5-high --mode plan --sandbox ...`) o `Pool A` (`codex exec -s read-only ...`), según disponibilidad de cuota.
     - **Fallback Aislado (cuando `Pool A` y `Pool C` están en `0 %`):** `agy --model gemini-4-carbon-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print` (o subagente `research` aislado limpio).
4. **Cierre, Trazabilidad y Autoridad sobre Git:**
   - Correr `& ".agents/skills/speckit-stabilize/scripts/preflight_stabilize.ps1" -RunTests $true -Certify`.
   - Registrar minuta en la parte superior de `docs/audit/DEVELOPMENT_LOG.md`, actualizar `ROADMAP.md` y serializar el próximo paso en `prompt.txt`.
   - **Nunca ejecutar `git commit` ni `git push` sin orden explícita del usuario.**
