<!--
SYNC IMPACT REPORT · GOB-20261214-01 · 2026-12-14
Initial Ratification: Version 1.0.0 (MAJOR baseline).
Synthesizes and upgrades:
1. Domain & Billing Safety Invariants for AgyPulse (Fail-Closed Zero Paid-Credits Triple Lock,
   Active Subscription Verification via sanctioned `agy usage --json`, <= 0.5% 5h-quota pulse
   ceiling with minimal-footprint Hydrogen ping, Weekly Quota Floor protection, and automatic
   synthetic conversation cleanup).
2. Windows Resident Engineering Discipline from ResourceOptimizer v1.2.0 (Current-user execution,
   Focus & Full-Screen Integrity, bounded CPU/RAM/JSONL retention, PowerModes.Resume resilience,
   reversible autostart, and Development Resource Discipline at <= 10% 5h quota).
3. Multi-Agent Governance from OneITB23 v2.2.0 Principles VII, IX, X, and XI (Evidence-based
   [I]/[V] truth, Single-Spec Execution Invariant, 3-Pool Multi-Model Routing across Codex Pool A /
   Gemini 4 Pool B / Anthropic Pool C with verified CLI execution commands, non-blocking fallback
   chain, Flow Clarity `Mode L`/`Mode T` 1-line Spanish comments, and mandatory closeout minutes).
-->

# AgyPulse Constitution

## Core Principles

### I. Zero Paid-Credits & Active Subscription Invariant (Fail-Closed Billing Shield)

`AgyPulse` MUST NEVER execute any token-consuming command when paid AI credits, overage billing,
or pay-as-you-go API keys are active or could be charged. Every automated or manual pulse MUST
pass a **Triple Fail-Closed Billing Lock** immediately before invocation:

1. **IDE Billing Config Lock**: Inspect `%USERPROFILE%\.gemini\config\config.json`. If
   `userSettings.useAiCredits` is `true`, or if the file exists in a corrupted/unparseable state
   that prevents verifying the flag when previously present, pulse execution MUST abort immediately
   with state `PAUSED_PAID_CREDITS_ENABLED`.
2. **CLI Billing Config & Environment Lock**: Inspect
   `%USERPROFILE%\.gemini\antigravity-cli\settings.json` and the process/user environment. If
   `useG1Credits` is `true`, or if direct-billing environment variables (`GEMINI_API_KEY`,
   `GOOGLE_API_KEY`, `GOOGLE_GENAI_USE_VERTEXAI`, `ANTHROPIC_API_KEY`) are set in the execution
   environment, pulse execution MUST abort immediately with state `PAUSED_PAID_BILLING_DETECTED`.
3. **Engine-Level CLI Hard Override**: Every `agy.exe` pulse invocation MUST explicitly pass
   `--settings "{\"useG1Credits\":false}"` so the official Antigravity CLI refuses fallback credit
   consumption at runtime even if global settings change mid-flight.

Furthermore, `AgyPulse` MUST verify an active Google-authenticated Antigravity subscription via
`agy.exe usage --json` (`status == "SUCCESS"`, target `gemini-5h` and `gemini-weekly` buckets
present, and `disabled != true`) before pulsing. When the subscription is inactive, signed out,
exhausted, or unreachable, the engine MUST enter a passive backoff state without tight polling.

### II. Minimal-Footprint 5-Hour Rolling Window & Weekly Quota Preservation

The sole purpose of the heartbeat pulse is to start a fresh 5-hour quota reset countdown
(`reset_time = T_first_token + 5h`) as soon as an idle window becomes available, so the user
frequently encounters a high-remaining window (`~99%+`) with an imminent reset (`1h–3h` away):

1. **No Redundant Pings on Active Windows**: When `agy.exe usage --json` reports that the target
   5-hour bucket is already ticking (`remaining_fraction < 0.9999` and `reset_time > UtcNow`),
   `AgyPulse` MUST NOT send a pulse. It MUST schedule its next evaluation deterministically for
   `reset_time + grace_buffer` (default `30–60s`), never running token-consuming polling loops.
2. **Ultra-Frugal Pulse Execution & `0.5%` Hard Circuit Breaker**: A wake pulse MUST use the most
   economical sanctioned model and flags (`--model gemini-4-hydrogen-low --effort low --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --output-format json --print-timeout 45s --print "Reply only: OK"`). Expected consumption is `~0.02%–0.15%` of the 5-hour bucket. **Hard Ceiling**: a single pulse MUST NOT consume more than **`0.5%` (`0.005` fraction delta)** of the 5-hour bucket; if measured post-pulse delta exceeds `0.005`, the engine MUST trip a circuit breaker (`PAUSED_DELTA_CEILING_EXCEEDED`) and require user acknowledgement before resuming automatic pulses. *(Note: `--effort low` is authorized exclusively for this runtime 1-word heartbeat ping, never for software engineering or auditing agents under Principle VII.)*
3. **Weekly Quota Reserve Floor**: Because `168h / 5h = 33.6` windows occur per week, automatic
   pulses MUST pause whenever `gemini-weekly.remaining_fraction` is at or below a configurable
   reserve floor (default **`0.15` / `15%`**, hard minimum **`0.05` / `5%`**) so background
   maintenance never depletes weekly capacity needed for real engineering work.
4. **Spotless Conversation Hygiene**: Every synthetic conversation created by a pulse
   (`conversation_id` returned by `agy.exe --output-format json`) MUST be deleted immediately via
   `agy.exe conversations clean -y <conversation_id>`. Orphan pulse IDs MUST be recorded in a
   bounded local recovery list and swept on the next cycle if cleanup fails transiently.

### III. Least Privilege, Local Privacy & Sanctioned Interfaces Only

- The resident process MUST run strictly as the current interactive Windows user (no `Session 0`
  Windows Service, no `LocalSystem` privilege, and no UAC elevation required for normal operation).
- All interactions with Antigravity MUST go exclusively through documented, sanctioned CLI
  commands (`agy.exe usage --json`, `agy.exe --print`, `agy.exe conversations`, `agy.exe models`)
  and documented configuration schemas (`settings.json` / `config.json` read-only inspection, or
  user-initiated explicit edits with backup).
- `AgyPulse` MUST NEVER read, copy, log, transmit, or mutate OAuth credentials
  (`oauth_creds.json`), CSRF tokens, session cookies, or undocumented internal databases/protobufs,
  and MUST NEVER bypass or manipulate platform quota limits or authentication boundaries.

### IV. Focus Integrity, Bounded Overhead & Power-State Resilience

- **Focus & Full-Screen Integrity**: Background state transitions, quota refreshes, and pulses
  MUST NOT open or activate a window, steal keyboard focus, force top-most z-order, or emit toast
  / audio alerts while another application owns full-screen mode. Non-critical notifications
  remain queued or reflected silently in the tray icon tooltip until user interaction.
- **Bounded Resource Footprint**: Every log, pulse ledger, and in-memory history collection MUST
  enforce an explicit size/count cap and file rotation policy. Resident idle CPU MUST remain
  `< 0.2%`, working set SHOULD remain `< 60 MB`, and native handles MUST NOT grow monotonically.
- **Single-Instance & Power-State Resilience**: Resident ownership MUST be enforced via a
  user-scoped named `Mutex` and authenticated current-user Named Pipe IPC (`AgyPulse.exe` CLI / UI
  invocations attach to the running resident instead of spawning duplicate daemons). Process
  management MUST validate both `PID` and `Process.StartTime`. The scheduler MUST subscribe to OS
  power events (`PowerModes.Resume` / wall-clock UTC checks) so sleep or hibernation never causes
  stale timer drift.
- **Reversible Autostart**: Startup registration (user-scoped `HKCU\...\Run` or user logon
  Scheduled Task) MUST be cleanly toggleable and 100% removable with zero residual artifacts.

### V. Evidence-Based Completion, Synthetic Safety Tests & Release Truth

- Compilation alone is insufficient. Every feature distinguishes:
  - `[x] [I]`: Implemented with clean Release build (`TreatWarningsAsErrors=true`) and isolated
    automated tests.
  - `[x] [V]`: Verified in real Windows runtime with factual command/IPC/UI evidence on the
    candidate commit SHA.
  - `[ ] [P]`: Pending.
  - `[ ] [B]`: Blocked by an explicitly named external dependency or user decision.
- **Mandatory Synthetic Destructive- & Billing-Path Tests**: Automated tests (`dotnet test`) MUST
  NEVER invoke real token-consuming `agy.exe --print` calls or mutate the user's real
  `%USERPROFILE%\.gemini` files. All 6 safety gates (`useAiCredits=true`, `useG1Credits=true`,
  API-key env vars, inactive subscription, active `reset_time > UtcNow`, weekly floor `<= 15%`,
  delta `> 0.5%` circuit breaker, sleep/resume clock jump, and conversation cleanup failure) MUST
  be verified via deterministic synthetic `IAgyCliRunner` fakes and temporary sandbox directories.

### VI. Single-Spec Execution Invariant & Pre-Implementation Deep Analysis

At any given moment, **AT MOST ONE SPEC MAY BE ACTIVELY IMPLEMENTED OR MODIFIED IN CODE**:

1. **Sequential Atomic Lifecycle**: Multiple future specs may be drafted or planned in `specs/`,
   but production code changes are strictly sequential and governed by `.specify/feature.json`.
2. **No Spec Cross-Contamination**: Agents MUST NOT mix changes from multiple specs in one turn or
   branch. The Git branch name MUST match the active spec in `.specify/feature.json`.
3. **Full Spec Closeout Gate**: Before activating the next spec in `.specify/feature.json`, the
   active spec MUST have: (a) 100% tasks checked (or honestly marked `[B]`), (b) full `dotnet build -c Release` and `dotnet test -c Release` passing on the candidate SHA with exact counts recorded, (c) `speckit-stabilize` passing all gates, (d) an immutable reverse-chronological minute added to `docs/audit/DEVELOPMENT_LOG.md`, and (e) user-authorized feature-scoped commit.
4. **Pre-Implementation Deep Analysis**: Before writing code, agents MUST inspect shared state,
   IPC contracts, thread-safety/timer disposal, file locking, and Windows lifecycle boundaries.

### VII. 3-Pool Multi-Model Routing, CLI Execution Doctrine, Fallback & Quota Discipline

Development of `AgyPulse` operates under the **Three Independent Quota Pools** architecture with
**`Gemini 4 Neon (High)`** as the default **Master Orchestrator & Disk Integrator (`Local AGY`)**:

1. **Integrator Role Discipline (Non-Hoarding Rule)**:
   - `Local AGY` (`Pool B · Gemini 4 Neon (High)`) is the **sole authorized writer on disk**,
     owning architecture integration, deterministic `.NET` builds/tests, `speckit-stabilize`,
     canonical tracking (`ROADMAP.md`, `DEVELOPMENT_LOG.md`), and serialized `prompt.txt` updates.
   - Delegate multi-file surveys, log analysis, and PDF/PNG inspections to isolated **`research`**
     subagents (`Gemini 4 Hydrogen` or `Neon`); delegate UI/mockup assets to **`image-generator`**
     or **`agent-ui-ux`**; delegate web verification (if any) to **`browser`** (`Model: "flash"`).
2. **Three Independent Quota Pools & Verified Non-Interactive CLI Execution**:
   - **Pool B — Antigravity Gemini 4 (`Hydrogen`, `Neon`, `Carbon`)**:
     - `Gemini 4 Neon (High)` (`Medium` only for bounded mechanical edits): Master Orchestrator &
       Disk Integrator.
     - `Gemini 4 Hydrogen (Medium / High)`: High-speed read-only inventories and mechanical scans.
     - `Gemini 4 Carbon (High` default; `xHigh` strictly restricted): Frontier deep-reasoning
       architect, complex concurrency/IPC arbitration, and secondary isolated-context auditor.
     - CLI read-only audit invocation:
       `agy --model gemini-4-carbon-high --mode plan --sandbox --print "<prompt>"`
   - **Pool A — Codex CLI / ChatGPT Plus (External Dedicated Channels)**:
     - **Canal 1 (`6.2 Astra`, `Alto`; `Muy Alto` strictly for deep security/IPC/privilege threat
       modeling)**: Architecture review, constitutional arbitration, and release ratification.
     - **Canal 2 (`6.2 Sol`, `Medio` / `Alto`)**: Concurrency/timer/power-resume hardening, xUnit
       adversarial test suites, and scoped `R2` diff re-verifications.
     - **Canal 3 (`6.2 Sol`, `Medio` / `Alto`)**: Atomic micro-task code proposals (1 module /
       2–6 explicit files max); `Local AGY` integrates and runs full `dotnet build/test`.
     - CLI read-only invocation:
       `codex exec -s read-only --ephemeral -c 'model_reasoning_effort="high"' -o scratch/<handoff_id>.md -`
   - **Pool C — Antigravity Anthropic (`Claude Sonnet 5.5`, `Claude Opus 5.5` — Separate Quota)**:
     - Independent quota bucket from both Gemini (`Pool B`) and Codex (`Pool A`), providing true
       **cross-family adversarial verification** (Anthropic auditing Gemini's disk integration).
     - `Claude Opus 5.5 (High)`: Primary cross-family fallback for Canal 1 (`6.2 Astra`).
     - `Claude Sonnet 5.5 (Medium / High)`: Primary cross-family fallback for Canal 2 (`6.2 Sol`),
       surgical C#/WinForms diff reviews (`R2`), and documentation audits.
     - CLI read-only invocation:
       `agy --model claude-sonnet-5-5-high --mode plan --sandbox --print "<prompt>"` (or
       `claude-opus-5-5-high`).
3. **Deterministic Non-Blocking Fallback Chain & Anti-Self-Ratification**:
   - Quota exhaustion in any single pool (`Pool A` or `Pool C`) MUST NOT stall development:
     1. Primary audit route: `Pool A` (`Codex`) or `Pool C` (`Claude Opus/Sonnet`) — whichever
        cross-family pool currently holds available quota in `agy usage --json` / Codex CLI.
     2. Secondary fallback (when both external/3P pools are at `0%`): `Pool B` (`Gemini 4 Carbon`
        `High` or `Neon` `High`) strictly inside a **fresh isolated subagent or separate CLI
        `--mode plan` session** — NEVER self-ratifying in the same producing Integrator turn.
   - Every audit receipt MUST record Pool, Model, Effort, Handoff ID (`GOB-YYYYMMDD-NN`), and SHA.
4. **Unified Effort Discipline & Development Quota Checkpoint (`<= 10%` Rule)**:
   - For all **engineering, planning, and auditing agents**, reasoning effort `Bajo` / `Low` is
     **STRICTLY PROHIBITED**, `Muy Alto` / `xHigh` / `Max` is **STRICTLY RESTRICTED** to exclusive
     security/concurrency arbitration, and legacy/retired models (`Gemini 3.8 Flash`, `6 Luna`,
     `6.1 Terra`, series `5.6`) are **STRICTLY PROHIBITED**.
   - **Development Quota Checkpoint**: When `agy usage --json` shows the active development pool's
     5-hour remaining quota at **`10%` or less**, the orchestrator MUST record a clean checkpoint
     in `prompt.txt` (verified work, pending tasks, next exact check) and refrain from starting
     heavy multi-step builds/audits until reset or explicit user switch to an available pool.
   - **Serialized Continuity & Mandatory Console Block**: Only `Local AGY` writes `prompt.txt`.
     Every agent response MUST conclude with the standardized **Protocolo de Continuidad Operativa**
     block (Canal/Pool, Modelo Sugerido, Nivel de Razonamiento, Estado de Contexto, Objetivo).

### VIII. Flow Clarity (`Mode L` / `Mode T`) & Mandatory Closeout Traceability

1. **Canonical One-Line Spanish Flow Comment**: Every non-trivial production C# method, worker
   step, IPC handler, or UI controller action SHOULD carry a single-line flow comment immediately
   above its declaration (`<= 110` chars, Spanish prose with English technical identifiers):
   `// <origen o entrada> -> <verbo en presente + decisión> -> <resultado, consumidor o efecto>`
2. **Anti-Bloat Exclusions**: Records, DTOs, POCO configuration models, auto-properties, trivial DI
   constructors, generated WinForms designer files (`*.Designer.cs`), and test suites (`tests/`)
   are EXCLUDED.
3. **Safe Ordering (`Mode L` vs `Mode T`)**: Default to `Mode L` (comments only, zero movement on
   existing delicate lifecycle/IPC/WinForms handle code). `Mode T` (public entrypoints top,
   private helpers below) is allowed in newly authored files or explicitly audited scopes with zero
   behavioral drift.
4. **Mandatory Automatic Closeout Minute**: At the end of EVERY spec closeout (reconciled with
   `speckit-stabilize`), the orchestrator MUST prepend one concise reverse-chronological entry
   immediately below the header of `docs/audit/DEVELOPMENT_LOG.md`, never editing prior history.

## Governance

This Constitution supersedes conflicting repository guidance. Source precedence for factual truth:
(1) executable C# code and verified runtime behavior, (2) same-SHA test/audit evidence, (3) this
Constitution, (4) `docs/project_docs/ROADMAP.md` and canonical contracts in `docs/project_docs/`,
(5) `docs/audit/RUNBOOK_DEV.md`, and (6) historical logs and derived handoff summaries.

Git auto-commits and auto-pushes are strictly disabled; commits are feature-scoped and require
explicit user authorization. Constitutional amendments require a Sync Impact Report, dependent
skill/template review, and Semantic Versioning (`MAJOR.MINOR.PATCH`).

**Version**: 1.0.0 | **Ratified**: 2026-12-14 | **Last Amended**: 2026-12-14
