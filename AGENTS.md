<!-- SPECKIT START -->
# QuotaPulse — Agent Instructions

**Operational baseline:** `2026-12-15` (`GOB-20261215-01`)
**Project state:** **QuotaPulse `v2.0.0`** (`F:\08 - Desarrollo\QuotaPulse` · `https://github.com/fagdiaz/QuotaPulse`) governed by **Constitution `v1.2.0`** (CLI-First Multi-Agent Execution, Calibrated `~1%` 5h Pulse with Verified Clock-Start, Multi-Provider Zero Paid-Credits Shield, and Decoupled Headless Service + Visual UI).

## 1. Mandatory Context And Precedence

Before planning or editing:

1. Read `.specify/feature.json` to discover the active feature directory. Never hardcode an active spec.
2. Read the active feature's `spec.md`, `plan.md`, `tasks.md`, checklists, and `evidence.md` when present.
3. Read `.specify/memory/constitution.md` (`v1.2.0`). It owns billing safety, calibrated pulse rules, decoupled user-session service constraints, release gates, and **CLI-First multi-agent governance**.
4. Read `docs/project_docs/ROADMAP.md`, the single canonical source for progress, priorities, and spec sequence.
5. Read the canonical document for the affected concern:
   - product & safety requirements: `docs/project_docs/scope-and-requirements.md`;
   - technical architecture & CLI JSON contracts: `docs/project_docs/architecture-and-design.md`;
   - 3-Pool routing & mandatory CLI execution orders: `docs/project_docs/MULTI_AGENT_FRAMEWORK.md`;
   - build, hermetic test & process cleanup commands: `docs/audit/RUNBOOK_DEV.md`;
   - document governance index: `docs/audit/DOCUMENTATION_STATUS.md`.

When sources conflict, apply this precedence:
(1) executable C# code and verified runtime behavior, (2) same-SHA test/audit evidence,
(3) `.specify/memory/constitution.md`, (4) `ROADMAP.md` and canonical contracts in `docs/project_docs/`,
(5) `RUNBOOK_DEV.md`, and (6) `DEVELOPMENT_LOG.md` or derived continuity summaries.

Never promote `[I]` (build/isolated tests) to `[V]` (runtime verified) without proportional execution evidence.

## 2. Technical Baseline & Non-Negotiable Domain Invariants

- **Stack:** C# / `.NET 8` (`net8.0-windows10.0.19041.0`), decoupled headless user-session background service (`QuotaPulse.Service.exe`, target in Spec 010) + native dark-mode WinForms visual client (`QuotaPulse.exe`), Named Pipe IPC (`PipeOptions.CurrentUserOnly`), xUnit hermetic test suite (`TreatWarningsAsErrors=true`, `Nullable=enable`).
- **Code & UI Language:** C# identifiers, types, and contracts in English; user-facing UI, documentation, and 1-line flow comments in Spanish.
- **Multi-Provider Fail-Closed Zero Paid-Credits Shield (Constitution §I):**
  1. **Antigravity Triple Lock:** Abort if `%USERPROFILE%\.gemini\config\config.json` -> `userSettings.useAiCredits == true` (or corrupted), if `%USERPROFILE%\.gemini\antigravity-cli\settings.json` -> `useG1Credits == true`, or if API-key env vars (`GEMINI_API_KEY`, `GOOGLE_API_KEY`, `GOOGLE_GENAI_USE_VERTEXAI`, `ANTHROPIC_API_KEY`) exist. Always pass `--settings "{\"useG1Credits\":false}"` and verify active subscription via `agy.exe usage --json` (`0` tokens) first.
  2. **Codex Quad Lock:** Abort if `OPENAI_API_KEY` or `CODEX_API_KEY` exists in Process/User/Machine env (and strip from child env), require `~/.codex/auth.json` `auth_mode == "chatgpt"` with no API key, verify via `codex app-server --stdio` (`0` tokens) an eligible paid `planType` (`plus`/`pro`/`team`/`business`/`enterprise`/`edu`), `ordinaryUsageAllowed == true`, and no paid credit overage. Always pulse via `--ephemeral`.
- **Calibrated `~1%` 5h Pulse & Verified Clock-Start (Constitution §II):** Never pulse when the 5-hour window is already ticking. Target **`~1%`** consumption of the 5-hour window with post-pulse clock-start verification (`reset_time > UtcNow` + measurable quota movement) and calibrated hard circuit breakers (`<= 3.0%` Antigravity / `<= 3%–5%` Codex; weekly reserve floor `15%` default). Purge synthetic Antigravity conversations immediately (`agy conversations clean -y <id>`) and keep Codex pulses strictly `--ephemeral`.
- **Zero-Token Hermetic Tests (Constitution §V):** `dotnet test` MUST NEVER run real `agy.exe --print` or `codex exec` or touch real `%USERPROFILE%\.gemini` / `%USERPROFILE%\.codex`. Use synthetic fakes and `%TEMP%` sandboxes.
- **User-Session Service & Focus Discipline (Constitution §III–§IV):** Current user only (no `Session 0` / no `LocalSystem` / no UAC), `< 0.2 %` idle CPU, `< 60 MB` RAM, no focus theft or full-screen interruption, `PowerModes.Resume` re-evaluation, PID + `StartTime` validation, and reversible Task Scheduler / `HKCU` registration.
- **Zero-Console-Flash Invariant (Windows Headless Subprocesses):** In Windows, launching a CLI child from a `WinExe` (`QuotaPulse.Service.exe` / `QuotaPulse.exe`) with `CreateNoWindow = true` leaves that child **without a console**; if the child then spawns a CUI grandchild without `CREATE_NO_WINDOW`, Windows opens a visible console/Terminal window for ~1s. Two verified root causes MUST NEVER regress:
  1. **Antigravity CLI (`AgyCliRunner.cs`):** Every `agy.exe` invocation MUST set `UseShellExecute = false`, `CreateNoWindow = true`, `WindowStyle = ProcessWindowStyle.Hidden`, AND **`AGY_CLI_DISABLE_AUTO_UPDATE=true`** in child `Environment`. Without it, `agy.exe` (`auto_updater.go`, 15-minute cooldown matching `PulseSchedulerHost.MaxSleepSlice`) spawns detached `agy.exe --bg-updater` without `CREATE_NO_WINDOW`, flashing Windows Terminal (`CASCADIA_HOSTING_WINDOW_CLASS`) every ~15 minutes.
  2. **Codex CLI (`CodexCliRunner.cs`):** MUST resolve and launch the native platform `codex.exe` directly (`@openai/codex-win32-x64` / `arm64`, hoisted/nested/vendored) before ever falling back to `node.exe + codex.js`, because npm's `codex.js` calls `spawn(codex.exe)` without `windowsHide: true`, flashing a visible console window on every poll.
  - Any new background CLI/tool invoked by `QuotaPulse` MUST be verified with `EnumWindows` / no-console-flash checks for grandchild spawns and covered by unit tests.

## 3. Single-Spec Execution Invariant & Flow Clarity

1. **Maximum One Active Spec in Code Implementation (Constitution §VI):** Multiple specs may be planned on paper, but production code edits are strictly sequential per `.specify/feature.json`. Complete `specify -> plan -> tasks -> analyze -> speckit-qa -> implement -> CLI audit -> speckit-stabilize` before advancing `.specify/feature.json`.
2. **Canonical 1-Line Spanish Flow Comments (Constitution §VIII):** Document non-trivial production methods with `// <origen o entrada> -> <verbo en presente + decisión> -> <resultado, consumidor o efecto>` (`<= 110` chars, English identifiers intact). Exclude DTOs, records, auto-properties, trivial DI ctors, `*.Designer.cs`, and `tests/`. Default to `Mode L` (no risky reordering).

## 4. CLI-First 3-Pool Multi-Model Routing & Quota Discipline (MANDATORY)

1. **CLI-First Mandatory Rule (Constitution §VII.1):**
   - **All independent agent delegations, architecture reviews, and adversarial audits MUST run via CLI (`agy` / `codex`)** writing prompts to `scratch\<handoff_id>_prompt.md` and saving verdicts to `scratch\<handoff_id>_verdict.md`.
   - **NEVER silently substitute `invoke_subagent(research)` for CLI execution** when `agy` or `codex` CLI is available in the workspace shell.
   - Reserve `invoke_subagent` strictly for platform-only interactive tools (`browser`, `image-generator`) or an explicitly disclosed emergency fallback when shell CLI execution is physically blocked (e.g., workspace CWD invalidated after a folder rename).
2. **Three Independent Quota Pools (`docs/project_docs/MULTI_AGENT_FRAMEWORK.md`):**
   - **Pool B — Antigravity Gemini 4 (`Local AGY`):**
     - **`Gemini 4 Neon (High)`** (`Medium` only for bounded mechanical edits): **Master Orchestrator & Sole Disk Integrator** (`Local AGY`). Owns disk writes, deterministic `dotnet build/test`, `speckit-stabilize`, canonical docs, and serialized `prompt.txt`.
     - **`Gemini 4 Hydrogen (Medium / High)`**: High-speed read-only CLI scans and log inventories.
     - **`Gemini 4 Carbon (High` default; `xHigh` strictly restricted)**: Frontier architectural design, concurrency/service/IPC debugging, and secondary isolated-context **CLI** audit fallback.
   - **Pool C — Antigravity Anthropic (Separate Quota Bucket — Cross-Family CLI Audit):**
     - **`Claude Opus 5.5 (High)`**: Cross-family adversarial security/architecture CLI auditor & Canal 1 fallback.
     - **`Claude Sonnet 5.5 (Medium / High)`**: Cross-family `R2` diff CLI re-verifier, WinForms/C# reviewer & Canal 2 fallback.
   - **Pool A — Codex CLI / ChatGPT Plus (External Dedicated CLI Channels):**
     - **Canal 1 (`gpt-6.2-astra`, `high`)**: Architecture & ratification via `codex exec`.
     - **Canal 2 (`gpt-6.2-sol`, `medium` / `high`)**: Service/timer/power-resume concurrency hardening, xUnit edge tests & `R2` diffs via `codex exec`.
     - **Canal 3 (`gpt-6.2-sol`, `medium` / `high`)**: Atomic micro-task proposals (`2–6` explicit files); `Local AGY` integrates.
3. **Verified Non-Interactive CLI Execution Orders (Windows PowerShell 5.1):**
   - **Preflight Quota Check (`0` tokens):** `agy usage --json` (and `& "$env:LOCALAPPDATA\QuotaPulse\bin\QuotaPulse.exe" status`)
   - **Pool C Read-Only Cross-Family CLI (`agy.exe`):**
     `agy --model claude-sonnet-5-5-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print (Get-Content -Raw "scratch\audit_prompt.md") | Tee-Object -FilePath "scratch\audit_verdict.md"` *(use `claude-opus-5-5-high` for critical security/architecture)*.
   - **Pool B Isolated Clean-Context CLI (`agy.exe`, when Pool A & Pool C are at `0 %` or weekly-floor paused):**
     `agy --model gemini-4-carbon-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print (Get-Content -Raw "scratch\audit_prompt.md") | Tee-Object -FilePath "scratch\audit_verdict.md"`
   - **Pool A Read-Only CLI (`codex-cli`, when funded):**
     `Get-Content -Raw "scratch\audit_prompt.md" | codex exec -s read-only --ephemeral -c "model_reasoning_effort=""high""" -o "scratch\audit_verdict.md" -`
4. **Strict Discipline & `<= 10 %` Quota Checkpoint:**
   - Reasoning `Bajo` / `Low` is **STRICTLY PROHIBITED** for all engineering/audit agents (reserved exclusively for runtime heartbeat pulses inside the `QuotaPulse` product). Retired models (`Gemini 3.8 Flash`, `6 Luna`, `6.1 Terra`, series `5.6`) are **STRICTLY PROHIBITED**.
   - Never self-ratify deliverables in the same producing turn.
   - At **`<= 10 %` remaining 5-hour quota** in the active development pool (`agy usage --json`), record a clean checkpoint in `prompt.txt` and pause long operations until reset or explicit pool switch.
   - Only **Local AGY (Orchestrator)** writes `prompt.txt` serialized.

## 5. Required Validation & Git Hygiene

- Finite commands only: `dotnet build QuotaPulse.sln -c Release`, `dotnet test QuotaPulse.sln -c Release --no-build`, `git diff --check`, and `& ".agents/skills/speckit-stabilize/scripts/preflight_stabilize.ps1" -RunTests $true -Certify`.
- Never leave test resident/service processes running; capture `PID` + `StartTime` and document cleanup.
- **No automatic `git commit` or `git push`**: the USER holds exclusive authority over Git commits/pushes. Preserve unrelated worktree changes.
- Prepend one reverse-chronological minute to `docs/audit/DEVELOPMENT_LOG.md` at every spec closeout.

## 6. Mandatory Console Notification Block

End **EVERY** response with:

```markdown
---
### 📌 Protocolo de Continuidad Operativa
* **Canal / Pool / Agente:** `[Local AGY (Pool B) | Pool B CLI · Gemini 4 Carbon/Hydrogen | Pool A CLI · Canal 1/2/3 Codex | Pool C CLI · Anthropic Read-Only | Subagente (solo browser/image-generator)]`
* **Modelo Sugerido:** `[Gemini 4 Hydrogen | Gemini 4 Neon | Gemini 4 Carbon | Claude Sonnet 5.5 | Claude Opus 5.5 | 6.2 Astra | 6.2 Sol]`
* **Nivel de Razonamiento:** `[Medio | Alto | Muy Alto / xHigh (exclusivo)]`
* **Estado de Contexto:** `[Saludable | Recomendar /compact | Relevo preventivo a nueva sesión]`
* **Objetivo Inmediato:** `<Acción concreta siguiente>`
---
```
<!-- SPECKIT END -->
