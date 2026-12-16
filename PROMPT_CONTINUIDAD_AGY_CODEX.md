# Continuidad Operativa de QuotaPulse · Orquestación CLI-First 3-Pools (`Local AGY` + `Pool C` + `Pool A`)

Este protocolo rige el trabajo continuo entre **`Local AGY` (`Pool B · Gemini 4 Neon · Alto`)**, la revisión cross-family por CLI en **`Pool C` (`Claude Opus 5.5` / `Claude Sonnet 5.5`)**, los canales externos CLI de **`Pool A` (`Codex 6.2 Astra` / `6.2 Sol`)** y el fallback CLI aislado en **`Pool B` (`Gemini 4 Carbon · Alto`)**, bajo la **Constitución `v1.2.0`** (`.specify/memory/constitution.md`) y `AGENTS.md`.

## Ciclo Operativo Obligatorio por Turno / Spec (CLI-First)

1. **Verificar contexto y cuota antes de actuar (`0` tokens):**
   - Leer `.specify/feature.json`, `docs/project_docs/ROADMAP.md` y `prompt.txt`.
   - Ejecutar `& "$env:LOCALAPPDATA\QuotaPulse\bin\QuotaPulse.exe" status` y `agy usage --json`: confirmar que `gemini-5h` supere el `10 %` y verificar disponibilidad de `Pool C` (`3p-*`) y `Pool A` (Codex semanal > piso).
2. **Respetar Single-Spec e Integración Única en Disco:**
   - Trabajar exclusivamente sobre la spec activa en `.specify/feature.json` (`Spec 009` → `Spec 010`).
   - `Local AGY` (`Gemini 4 Neon · Alto`) es el único escritor en disco y quien ejecuta `dotnet build QuotaPulse.sln -c Release`, `dotnet test QuotaPulse.sln -c Release --no-build` y `speckit-stabilize`.
3. **Operación Multi-Agente y Auditoría Independiente SIEMPRE por CLI (Prohibida la Auto-Ratificación y la Sustitución Silenciosa por `invoke_subagent`):**
   - Escribir el prompt acotado en `scratch\<handoff_id>_prompt.md` y ejecutar por terminal PowerShell 5.1 las órdenes de `docs/project_docs/MULTI_AGENT_FRAMEWORK.md` §3:
     - **Ruta Cross-Family CLI:** `Pool C` (`agy --model claude-sonnet-5-5-high` / `claude-opus-5-5-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print`) o `Pool A` (`codex exec -s read-only --ephemeral ...`), según cuota disponible.
     - **Ruta CLI Aislada (`Gemini 4 Carbon`):** `agy --model gemini-4-carbon-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print` cuando `Pool A` y `Pool C` estén agotados/pausados o se requiera diseño arquitectónico profundo.
4. **Cierre, Trazabilidad y Autoridad sobre Git:**
   - Correr `& ".agents/skills/speckit-stabilize/scripts/preflight_stabilize.ps1" -RunTests $true -Certify`.
   - Registrar minuta en la parte superior de `docs/audit/DEVELOPMENT_LOG.md`, actualizar `ROADMAP.md` y serializar el próximo paso en `prompt.txt`.
   - **Nunca ejecutar `git commit` ni `git push` sin orden explícita del usuario.**
