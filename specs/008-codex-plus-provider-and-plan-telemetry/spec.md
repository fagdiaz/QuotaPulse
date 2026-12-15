# Spec 008 — Proveedor Codex (ChatGPT Plus) y Telemetría de Planes Activos

- **Estado:** En implementación (`2026-12-14`)
- **Versión objetivo:** `2.0.0`
- **Precedencia:** `.specify/memory/constitution.md` (`v1.1.0`)

## 1. Objetivo

Integrar **Codex CLI (OpenAI / ChatGPT Plus, Pro, Team)** como proveedor nativo de primera clase junto a **Antigravity (Gemini + Claude)** en **`QuotaPulse`**, informando en todo momento el **plan vigente en cada plataforma** (ej. `Antigravity Pro` y `ChatGPT Plus`), monitoreando con `0` tokens sus ventanas de `5h` y `Semanal`, y disparando micro-pulsos `--ephemeral` bajo un **Cuádruple Candado Fail-Closed** que impide cualquier consumo de API Key o créditos pagos extra.

## 2. Requisitos Funcionales y de Seguridad

- **FR-23 (Telemetría Codex `0` Tokens):** Consultar `codex app-server --stdio` mediante JSON-RPC oficial (`initialize` → `account/read` + `account/rateLimits/read`) para obtener en vivo `account.type`, `planType` (`plus`/`pro`/`team`/`free`), ventana `primary` (`300 min`, `usedPercent`, `resetsAt`), ventana `secondary` (`10080 min`, `usedPercent`, `resetsAt`) y estado de `credits` / `ordinaryUsageAllowed`.
- **FR-24 (Cuádruple Candado Fail-Closed para Codex):**
  1. Abortar si `OPENAI_API_KEY` existe en `Process`/`User`/`Machine` (y removerla del entorno del subproceso).
  2. Abortar si `%USERPROFILE%\.codex\auth.json` falta, es ilegible/corrupto, tiene `auth_mode != "chatgpt"` o almacena `OPENAI_API_KEY` no vacía (nunca leer/loggear tokens OAuth ni correos).
  3. Abortar si `account.type != "chatgpt"` o `planType` no corresponde a una suscripción paga elegible (`plus`, `pro`, `team`, `business`, `enterprise`, `edu`).
  4. Abortar si `ordinaryUsageAllowed == false`, `spendControlReached == true` o si intentara caer a créditos extra pagos con ventana agotada.
- **FR-25 (Pulso `--ephemeral` y Aislamiento entre Proveedores):**
  - No-op si `codex-5h` está corriendo (`usedPercent > 0` y `resetsAt > UtcNow`), programando despertar en `resetsAt + graceBufferSeconds`.
  - Pausa automática por piso semanal (`WeeklyReserveFloor`) con despertar en `secondary.resetsAt + graceBufferSeconds`.
  - Micro-pulso con `codex exec --ephemeral --sandbox read-only --skip-git-repo-check --ignore-user-config --ignore-rules -m <model> -c model_reasoning_effort="low" --json "Reply only: OK"` (cero archivos de sesión en disco) y disyuntor independiente (`CodexMaxAllowedDeltaPercent`, por defecto `2 %`, techo `5 %`) con verificación post-pulso fail-closed.
  - Aislamiento total de fallos: un bloqueo en Antigravity no detiene a Codex y un bloqueo/ausencia de Codex no detiene a Antigravity.
- **FR-26 (UI 3-Pool, Badges de Plan Activo, Bandeja Tri-Arco y CLI):**
  - Dashboard con 3 tarjetas en vivo (**Gemini 4**, **Claude / 3P**, **Codex**) mostrando badge del plan vigente (`Antigravity Pro`, `ChatGPT Plus`), reloj `5h`, reloj `Semanal` y botón de pulso individual.
  - Vista *Escudo & Historial* con semáforos de ambos escudos (Triple Candado AGY + Cuádruple Candado Codex), checkbox `Auto Pool A (Codex)` y ledger unificado.
  - Ícono dinámico tri-arco en bandeja, menú oscuro con `Forzar pulso Codex` y CLI `--pool gemini|claude|codex|all` + `status` informando ambos planes vigentes.
