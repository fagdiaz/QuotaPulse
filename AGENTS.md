<!-- SPECKIT START -->
# AgyPulse — Agent Instructions

**Operational baseline:** `2026-12-14` (`GOB-20261214-01`)
**Project state:** Foundation & Spec Kit `v0.8.15` initialized; Constitution `v1.0.0` ratified;
ready to execute sequential specs starting at `Spec 001` (`specs/001-core-pulse-engine-and-billing-guard`).

## 1. Mandatory Context And Precedence

Before planning or editing:

1. Read `.specify/feature.json` to discover the active feature directory. Never hardcode an active spec.
2. Read the active feature's `spec.md`, `plan.md`, `tasks.md`, checklists, and `evidence.md` when present.
3. Read `.specify/memory/constitution.md` (`v1.0.0`). It owns billing safety, Windows resident constraints, release gates, and multi-agent governance.
4. Read `docs/project_docs/ROADMAP.md`, the single canonical source for progress, priorities, and spec sequence.
5. Read the canonical document for the affected concern:
   - product & safety requirements: `docs/project_docs/scope-and-requirements.md`;
   - technical architecture & `agy.exe` JSON contracts: `docs/project_docs/architecture-and-design.md`;
   - 3-Pool routing & exact CLI execution orders: `docs/project_docs/MULTI_AGENT_FRAMEWORK.md`;
   - build, hermetic test & process cleanup commands: `docs/audit/RUNBOOK_DEV.md`;
   - document governance index: `docs/audit/DOCUMENTATION_STATUS.md`.

When sources conflict, apply this precedence:
(1) executable C# code and verified runtime behavior, (2) same-SHA test/audit evidence,
(3) `.specify/memory/constitution.md`, (4) `ROADMAP.md` and canonical contracts in `docs/project_docs/`,
(5) `RUNBOOK_DEV.md`, and (6) `DEVELOPMENT_LOG.md` or derived continuity summaries.

Never promote `[I]` (build/isolated tests) to `[V]` (runtime verified) without proportional execution evidence.

## 2. Technical Baseline & Non-Negotiable Domain Invariants

- **Stack:** C# / `.NET 8` (`net8.0-windows10.0.19041.0`), native dark-mode WinForms (`OutputType=WinExe`), CLI + User-Session Resident + Named Pipe IPC (`PipeOptions.CurrentUserOnly`), xUnit hermetic test suite (`TreatWarningsAsErrors=true`, `Nullable=enable`).
- **Code & UI Language:** C# identifiers, types, and contracts in English; user-facing UI, documentation, and 1-line flow comments in Spanish.
- **Triple Fail-Closed Zero Paid-Credits Shield (Constitution §I):**
  1. Abort if `%USERPROFILE%\.gemini\config\config.json` -> `userSettings.useAiCredits == true` (or corrupted).
  2. Abort if `%USERPROFILE%\.gemini\antigravity-cli\settings.json` -> `useG1Credits == true` or direct API-key billing env vars (`GEMINI_API_KEY`, `GOOGLE_API_KEY`, `GOOGLE_GENAI_USE_VERTEXAI`, `ANTHROPIC_API_KEY`) exist.
  3. Always pass `--settings "{\"useG1Credits\":false}"` on every `agy.exe` pulse call, and verify active subscription via `agy.exe usage --json` (`0` tokens) first.
- **Minimal-Footprint Pulse & Hygiene (Constitution §II):** Never pulse when `gemini-5h` is already ticking (`remaining_fraction < 0.9999` and `reset_time > UtcNow`). Use `gemini-4-hydrogen-low` (`<= 0.5 %` hard delta circuit breaker, `15 %` default weekly reserve floor) and immediately purge the synthetic conversation via `agy.exe conversations clean -y <conversation_id>`.
- **Zero-Token Hermetic Tests (Constitution §V):** `dotnet test` MUST NEVER run real `agy.exe --print` or touch real `%USERPROFILE%\.gemini`. Use synthetic `IAgyCliRunner` fakes and `%TEMP%` sandboxes.
- **Resident & Focus Discipline (Constitution §III–§IV):** Current user only (no `Session 0` / no UAC), `< 0.2 %` idle CPU, `< 60 MB` RAM, no focus theft or full-screen interruption, `PowerModes.Resume` re-evaluation, PID + `StartTime` validation, and reversible `HKCU` autostart.

## 3. Single-Spec Execution Invariant & Flow Clarity

1. **Maximum One Active Spec in Code Implementation (Constitution §VI):** Multiple specs may be planned on paper, but production code edits are strictly sequential per `.specify/feature.json` and aligned with the Git branch. Complete `specify -> plan -> tasks -> analyze -> speckit-qa -> implement -> speckit-stabilize` before advancing `.specify/feature.json`.
2. **Canonical 1-Line Spanish Flow Comments (Constitution §VIII):** Document non-trivial production methods with `// <origen o entrada> -> <verbo en presente + decisión> -> <resultado, consumidor o efecto>` (`<= 110` chars, English identifiers intact). Exclude DTOs, records, auto-properties, trivial DI ctors, `*.Designer.cs`, and `tests/`. Default to `Mode L` (no risky reordering).

## 4. 3-Pool Multi-Model Routing, CLI Execution Orders & Quota Discipline

1. **Three Independent Quota Pools (Constitution §VII & `docs/project_docs/MULTI_AGENT_FRAMEWORK.md`):**
   - **Pool B — Antigravity Gemini 4 (`Local AGY`):**
     - **`Gemini 4 Neon (High)`** (`Medium` only for bounded mechanical edits): **Master Orchestrator & Sole Disk Integrator** (`Local AGY`). Owns disk writes, deterministic `dotnet build/test`, `speckit-stabilize`, canonical docs, and serialized `prompt.txt`.
     - **`Gemini 4 Hydrogen (Medium / High)`**: High-speed read-only scans, log parsing, and file inventories.
     - **`Gemini 4 Carbon (High` default; `xHigh` strictly restricted)**: Frontier architectural design, complex concurrency/IPC debugging, and secondary isolated-context audit fallback.
   - **Pool C — Antigravity Anthropic (Separate Quota Bucket — Cross-Family Audit):**
     - **`Claude Opus 5.5 (High)`**: Cross-family adversarial security/architecture auditor & Canal 1 fallback.
     - **`Claude Sonnet 5.5 (Medium / High)`**: Cross-family `R2` diff re-verifier, WinForms/C# reviewer & Canal 2 fallback.
   - **Pool A — Codex CLI / ChatGPT Plus (External Dedicated Channels):**
     - **Canal 1 (`6.2 Astra`, `Alto`; `Muy Alto` strictly for deep security/IPC ACLs)**: Architecture & ratification.
     - **Canal 2 (`6.2 Sol`, `Medio` / `Alto`)**: Timer/power-resume concurrency hardening, xUnit edge tests & `R2` diffs.
     - **Canal 3 (`6.2 Sol`, `Medio` / `Alto`)**: Atomic micro-task proposals (2–6 explicit files); `Local AGY` integrates.
2. **Verified Non-Interactive CLI Execution Orders (Windows PowerShell 5.1):**
   - **Preflight Quota Check (`0` tokens):** `agy usage --json`
   - **Pool C Read-Only Cross-Family Audit (`agy.exe`):**
     `Get-Content -Raw "scratch\audit_prompt.md" | agy --model claude-sonnet-5-5-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print` *(use `claude-opus-5-5-high` for critical security/architecture)*.
   - **Pool B Isolated Clean-Context Audit (`agy.exe`, when Pool A & Pool C are at `0 %`):**
     `Get-Content -Raw "scratch\audit_prompt.md" | agy --model gemini-4-carbon-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print`
   - **Pool A Read-Only Audit (`codex-cli`, when installed & funded):**
     `Get-Content -Raw "scratch\audit_prompt.md" | codex exec -s read-only --ephemeral -c "model_reasoning_effort=""high""" -o "scratch\audit_verdict.md" -`
3. **Strict Discipline & `<= 10 %` Quota Checkpoint:**
   - Reasoning `Bajo` / `Low` is **STRICTLY PROHIBITED** for all engineering/audit agents (reserved exclusively for the runtime 1-word pulse inside the `AgyPulse` product). Retired models (`Gemini 3.8 Flash`, `6 Luna`, `6.1 Terra`, series `5.6`) are **STRICTLY PROHIBITED**.
   - Never self-ratify deliverables in the same producing turn.
   - At **`<= 10 %` remaining 5-hour quota** in the active development pool (`agy usage --json`), record a clean checkpoint in `prompt.txt` and pause long operations until reset or explicit pool switch.
   - Only **Local AGY (Orchestrator)** writes `prompt.txt` serialized.

## 5. Required Validation & Git Hygiene

- Finite commands only: `dotnet build AgyPulse.sln -c Release`, `dotnet test AgyPulse.sln -c Release --no-build`, `git diff --check`, and `& ".agents/skills/speckit-stabilize/scripts/preflight_stabilize.ps1" -RunTests $true -Certify`.
- Never leave test resident processes running; capture `PID` + `StartTime` and document cleanup.
- **No automatic `git commit` or `git push`**: the USER holds exclusive authority over Git commits/pushes. Preserve unrelated worktree changes.
- Prepend one reverse-chronological minute to `docs/audit/DEVELOPMENT_LOG.md` at every spec closeout.

## 6. Mandatory Console Notification Block

End **EVERY** response with:

```markdown
---
### 📌 Protocolo de Continuidad Operativa
* **Canal / Pool / Agente:** `[Local AGY (Pool B) | Subagente (research/browser/image-generator) | Pool A · Canal 1/2/3 Codex | Pool C · Anthropic Read-Only]`
* **Modelo Sugerido:** `[Gemini 4 Hydrogen | Gemini 4 Neon | Gemini 4 Carbon | Claude Sonnet 5.5 | Claude Opus 5.5 | 6.2 Astra | 6.2 Sol]`
* **Nivel de Razonamiento:** `[Medio | Alto | Muy Alto / xHigh (exclusivo)]`
* **Estado de Contexto:** `[Saludable | Recomendar /compact | Relevo preventivo a nueva sesión]`
* **Objetivo Inmediato:** `<Acción concreta siguiente>`
---
```
<!-- SPECKIT END -->
