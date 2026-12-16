<!--
SYNC IMPACT REPORT · GOB-20261215-01 · 2026-12-15
Amendment: Version 1.2.0 (MINOR — CLI-First Multi-Agent Mandate, Calibrated ~1% 5h Pulse & Decoupled Headless Service Architecture).
1. Cleans all remaining `AgyPulse` body references to `QuotaPulse` and embeds Multi-Provider Zero Paid-Credits
   protections (Antigravity Triple Lock + Codex Quad Lock) directly in Principle I.
2. Amends Principle II from `0.5%` ceiling to a calibrated `~1%` 5-hour pulse target with mandatory post-pulse
   clock-start verification (`reset_time > UtcNow` AND visible consumption >= ~1%, calibrated circuit breaker
   default `3.0%` / hard cap `5.0%` Antigravity and default `3%` / hard cap `5%` Codex) after real runtime telemetry proved `0.50%` caused false lockouts at `1.01%`
   and `0%` integer rounding left Codex windows visually unstarted.
3. Amends Principles III & IV to formalize decoupled architecture: headless user-session background service
   (`QuotaPulse.Service.exe`, supervised via Task Scheduler ONLOGON with auto-restart, never `Session 0`/`LocalSystem`)
   + visual-only UI client (`QuotaPulse.exe`) displaying live Service Running/Stopped status & controls.
4. Hardens Principle VII to **CLI-First Mandatory Multi-Agent Execution**: all independent multi-agent operations,
   architectural reviews, and audits (Pool A `codex exec`, Pool C `agy --model claude-*`, Pool B `agy --model gemini-4-carbon-high`)
   MUST execute via documented non-interactive CLI commands. Internal `invoke_subagent` is restricted to platform-only
   tools (`browser`, `image-generator`) or explicitly disclosed fallback when CLI execution is impossible.
-->

# QuotaPulse Constitution

## Core Principles

### I. Zero Paid-Credits & Active Subscription Invariant (Fail-Closed Billing Shield)

`QuotaPulse` MUST NEVER execute any token-consuming command when paid AI credits, overage billing,
or pay-as-you-go API keys are active or could be charged. Every automated or manual pulse MUST
pass its provider's fail-closed billing lock immediately before invocation:

1. **Antigravity Triple Fail-Closed Lock (Google AI Pro / Ultra — Gemini & Claude):**
   - **IDE Billing Config Lock**: Inspect `%USERPROFILE%\.gemini\config\config.json`. If
     `userSettings.useAiCredits` is `true`, or if the file exists in a corrupted/unparseable state,
     pulse execution MUST abort immediately with state `PAUSED_PAID_CREDITS_ENABLED`.
   - **CLI Billing Config & Environment Lock**: Inspect
     `%USERPROFILE%\.gemini\antigravity-cli\settings.json` and the process/user environment. If
     `useG1Credits` is `true`, or if direct-billing environment variables (`GEMINI_API_KEY`,
     `GOOGLE_API_KEY`, `GOOGLE_GENAI_USE_VERTEXAI`, `ANTHROPIC_API_KEY`) are set, pulse execution
     MUST abort immediately with state `PAUSED_PAID_BILLING_DETECTED`.
   - **Engine-Level CLI Hard Override**: Every `agy.exe` pulse invocation MUST explicitly pass
     `--settings "{\"useG1Credits\":false}"` and verify an active subscription via
     `agy.exe usage --json` (`0` tokens, `status == "SUCCESS"`, target buckets present and not
     disabled) before pulsing.
2. **Codex Quad Fail-Closed Lock (OpenAI / ChatGPT Plus / Pro / Team / Business / Enterprise / Edu):**
   - Block if `OPENAI_API_KEY` or `CODEX_API_KEY` is present in Process/User/Machine environment
     (and strip both from child process environments).
   - Inspect `%USERPROFILE%\.codex\auth.json` read-only (never reading/logging OAuth tokens, refresh
     tokens, or email): require `auth_mode == "chatgpt"` and non-present/empty `OPENAI_API_KEY`.
   - Query `codex app-server --stdio` (`0` tokens: `account/read` + `account/rateLimits/read`):
     require eligible paid `planType`, `ordinaryUsageAllowed == true`, `!spendControlReached`, and
     zero reliance on paid/unlimited credits when ordinary quota is exhausted.
   - Pulse strictly via `codex exec --ephemeral --sandbox read-only --skip-git-repo-check --ignore-user-config --ignore-rules`
     with allowlisted model identifiers and zero persisted session files.

When any provider's subscription is inactive, signed out, exhausted, or unreachable, the engine MUST
enter a passive backoff state for that provider without blocking isolated healthy providers and
without tight polling.

### II. Calibrated ~1% 5-Hour Rolling Window Pulse, Verified Clock-Start & Weekly Preservation

The purpose of the heartbeat pulse is to reliably start a fresh 5-hour quota reset countdown
(`reset_time = T_first_token + 5h`) as soon as an idle window becomes available, consuming a small,
predictable **`~1%`** of the 5-hour bucket so the timer visibly and verifiably starts across both
Antigravity and Codex:

1. **No Redundant Pings on Active Windows**: When `0`-token telemetry reports that the target
   5-hour bucket is already ticking (`reset_time > UtcNow` and active consumption verified),
   `QuotaPulse` MUST NOT send a pulse. It MUST schedule its next evaluation deterministically for
   `reset_time + grace_buffer` (default `30–60s`), never running token-consuming polling loops.
2. **Calibrated `~1%` Pulse & Verified Clock-Start**:
   - Pulses target **`~1%`** of the 5-hour window so both fractional (`agy`) and integer (`codex`)
     counters clearly register window activation and start the 5-hour countdown.
   - Post-pulse verification MUST confirm both `reset_time > UtcNow` and measurable quota movement
     within bounded calibrated safety limits:
     - **Antigravity (`Gemini` / `Claude`)**: calibrated target `~1%`, hard circuit-breaker ceiling
       configurable (default **`3.0%`**, hard cap **`5.0%`**) — replacing the legacy `0.50%` ceiling
       that caused false lockouts at `1.01%`.
     - **Codex (`ChatGPT Plus`)**: calibrated target `~1%` (`used_percent >= 1`), hard circuit-breaker
       ceiling configurable (default **`3%`**, hard cap **`5%`**), with at most bounded micro-steps
       if the first call rounds to `0%` (never exceeding the hard ceiling or looping).
   - If measured cumulative delta exceeds the configured circuit-breaker ceiling, the engine MUST
     trip `CircuitBreakerTripped` and require explicit user acknowledgement before resuming
     automatic pulses for that pool. *(Note: `--effort low` / `model_reasoning_effort="low"` is
     authorized exclusively for runtime heartbeat pulses inside the product, never for software
     engineering or auditing agents under Principle VII.)*
3. **Weekly Quota Reserve Floor**: Because `168h / 5h = 33.6` windows occur per week, automatic
   pulses MUST pause whenever the provider's weekly remaining quota is at or below a configurable
   reserve floor (default **`15%`**, hard minimum **`5%`**) so background maintenance never depletes
   weekly capacity needed for real engineering work.
4. **Spotless Conversation Hygiene**: Every synthetic Antigravity conversation created by a pulse
   (`conversation_id`) MUST be deleted immediately via `agy.exe conversations clean -y <id>` (with
   bounded orphan sweep on failure). Every Codex pulse MUST run `--ephemeral` with zero saved
   session files.

### III. Least Privilege, Decoupled User-Session Service & Sanctioned Interfaces Only

- **User-Session Headless Service (No `Session 0` / No `LocalSystem`):** Because `agy.exe` and
  `codex` depend on per-user DPAPI/OAuth credentials (`%USERPROFILE%\.gemini`, `%USERPROFILE%\.codex`),
  the always-on background engine (`QuotaPulse.Service.exe`, zero WinForms/GUI dependency) MUST run
  strictly as the current interactive Windows user (supervised via user-scoped Windows Task
  Scheduler `ONLOGON` with auto-restart on failure, never `LocalSystem` / `Session 0` and requiring
  no UAC elevation for normal operation).
- **Decoupled Visual-Only UI Client:** `QuotaPulse.exe` acts strictly as a visual client over
  current-user Named Pipe IPC (`QuotaPulse.<SID>`). Closing the UI window or exiting the visual app
  MUST NOT stop `QuotaPulse.Service.exe`; the UI MUST prominently show live service state
  (**Activo / Corriendo** with PID & Uptime, or **Detenido**) and offer explicit Start / Stop /
  Restart service controls.
- **Sanctioned Interfaces & Privacy:** All provider interactions MUST go exclusively through
  documented CLI/JSON-RPC interfaces (`agy.exe usage --json`, `agy.exe --print`, `agy.exe conversations`,
  `codex app-server --stdio`, `codex exec --ephemeral`) and documented read-only config files.
  `QuotaPulse` MUST NEVER read, copy, log, transmit, or mutate OAuth credentials, refresh tokens,
  API key values, CSRF tokens, session cookies, or undocumented internal databases/protobufs.

### IV. Focus Integrity, Bounded Overhead & Power-State Resilience

- **Focus & Full-Screen Integrity**: Background service ticks, quota refreshes, and pulses MUST NOT
  open or activate windows, steal keyboard focus, force top-most z-order, or emit toast/audio alerts
  while another application owns full-screen mode.
- **Bounded Resource Footprint**: Every log, pulse ledger, and in-memory history collection MUST
  enforce an explicit size/count cap and file rotation policy. Background service idle CPU MUST
  remain `< 0.2%`, working set SHOULD remain `< 60 MB`, and native handles MUST NOT grow
  monotonically.
- **Single-Instance & Power-State Resilience**: Service ownership MUST be enforced via a user-scoped
  named `Mutex` and authenticated current-user Named Pipe IPC (`PipeOptions.CurrentUserOnly`).
  Process management MUST validate both `PID` and `Process.StartTime`. The scheduler MUST handle OS
  sleep/resume (`PowerModes.Resume` / wall-clock UTC drift detection) so hibernation never leaves
  stale timers.
- **Reversible Autostart & Service Registration**: Task Scheduler / `HKCU\...\Run` registration MUST
  be cleanly toggleable and 100% removable via `scripts/uninstall.ps1` with zero residual artifacts.

### V. Evidence-Based Completion, Synthetic Safety Tests & Release Truth

- Compilation alone is insufficient. Every feature distinguishes:
  - `[x] [I]`: Implemented with clean Release build (`TreatWarningsAsErrors=true`) and isolated
    automated tests.
  - `[x] [V]`: Verified in real Windows runtime with factual command/IPC/UI evidence on the
    candidate commit SHA.
  - `[ ] [P]`: Pending.
  - `[ ] [B]`: Blocked by an explicitly named external dependency or user decision.
- **Mandatory Synthetic Safety Tests**: Automated tests (`dotnet test`) MUST NEVER invoke real
  token-consuming `agy.exe --print` or `codex exec` calls or mutate real `%USERPROFILE%\.gemini` /
  `%USERPROFILE%\.codex` files. All billing locks, calibrated pulse steps, circuit breakers,
  sleep/resume clock jumps, service IPC health contracts, and conversation cleanup paths MUST be
  verified via deterministic synthetic fakes and temporary `%TEMP%` sandboxes.

### VI. Single-Spec Execution Invariant & Pre-Implementation Deep Analysis

At any given moment, **AT MOST ONE SPEC MAY BE ACTIVELY IMPLEMENTED OR MODIFIED IN CODE**:

1. **Sequential Atomic Lifecycle**: Multiple future specs may be drafted or planned in `specs/`,
   but production code changes are strictly sequential and governed by `.specify/feature.json`.
2. **No Spec Cross-Contamination**: Agents MUST NOT mix changes from multiple specs in one turn or
   branch.
3. **Full Spec Closeout Gate**: Before activating the next spec in `.specify/feature.json`, the
   active spec MUST have: (a) 100% tasks checked (or honestly marked `[B]`), (b) full
   `dotnet build QuotaPulse.sln -c Release` and `dotnet test QuotaPulse.sln -c Release --no-build`
   passing with exact counts recorded, (c) independent **CLI** audit verdict (`RATIFICADO`), (d)
   `speckit-stabilize` passing all gates, (e) an immutable reverse-chronological minute prepended to
   `docs/audit/DEVELOPMENT_LOG.md`, and (f) user-authorized feature-scoped commit.
4. **Pre-Implementation Deep Analysis**: Before writing code, agents MUST inspect shared state,
   IPC contracts, thread-safety/timer disposal, file locking, and Windows lifecycle boundaries.

### VII. CLI-First 3-Pool Multi-Model Routing, Fallback & Quota Discipline

Development of `QuotaPulse` operates under the **Three Independent Quota Pools** architecture with
**`Gemini 4 Neon (High)`** as the default **Master Orchestrator & Disk Integrator (`Local AGY`)**,
and **CLI-First Multi-Agent Execution** as a binding operational rule:

1. **CLI-First Mandatory Execution Doctrine (Anti-Drift Rule)**:
   - **ALL independent engineering, architecture, planning, and adversarial audit delegations MUST
     be executed through documented non-interactive CLI commands** (`agy --model <id> --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print` or
     `codex exec -s read-only --ephemeral ...`) with prompts written to `scratch\<handoff_id>_prompt.md`
     and outputs captured to `scratch\<handoff_id>_verdict.md`.
   - **Prohibition on Silent Subagent Substitution**: The orchestrator MUST NOT silently replace CLI
     multi-agent dispatch with internal `invoke_subagent(research)` when `agy` or `codex` CLI is
     available in the workspace shell.
   - **Permitted Narrow Uses of Internal Subagents**: `invoke_subagent` is reserved strictly for:
     (a) platform-bound interactive tools (`browser`, `image-generator`), or (b) an explicitly
     disclosed fallback ONLY when shell CLI execution is genuinely unavailable/broken (e.g., missing
     binary or invalidated workspace CWD), recording the exact reason in the response and log.
   - **Workspace Rename Hygiene**: If the workspace directory is renamed on disk while a session is
     open, shell commands bound to the old CWD will fail; the orchestrator MUST immediately notify
     the user to rebind/reopen the new directory before executing CLI-based specs.
2. **Integrator Role Discipline (Non-Hoarding Rule)**:
   - `Local AGY` (`Pool B · Gemini 4 Neon (High)`) is the **sole authorized writer on disk**,
     owning code integration, deterministic `.NET` builds/tests, `speckit-stabilize`, canonical
     tracking (`ROADMAP.md`, `DEVELOPMENT_LOG.md`), and serialized `prompt.txt` updates.
3. **Three Independent Quota Pools & Exact CLI Commands**:
   - **Pool B — Antigravity Gemini 4 (`Hydrogen`, `Neon`, `Carbon`)**:
     - `Gemini 4 Neon (High)` (`Medium` only for bounded mechanical edits): Master Orchestrator &
       Disk Integrator.
     - `Gemini 4 Hydrogen (Medium / High)`: High-speed read-only CLI inventories and log scans.
     - `Gemini 4 Carbon (High` default; `xHigh` strictly restricted): Frontier deep-reasoning
       architect, complex concurrency/service/IPC arbitration, and isolated-context CLI auditor:
       `agy --model gemini-4-carbon-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print (Get-Content -Raw "scratch\<id>_prompt.md")`
   - **Pool C — Antigravity Anthropic (`Claude Opus 5.5`, `Claude Sonnet 5.5` — Separate Quota)**:
     - Cross-family adversarial audit (`claude-opus-5-5-high`) and surgical `R2` diff verification
       (`claude-sonnet-5-5-high`):
       `agy --model claude-sonnet-5-5-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print (Get-Content -Raw "scratch\<id>_prompt.md")`
   - **Pool A — Codex CLI / ChatGPT Plus (External Dedicated Channels)**:
     - **Canal 1 (`gpt-6.2-astra`, `high`)**: Security/architecture review & release ratification.
     - **Canal 2 (`gpt-6.2-sol`, `medium`/`high`)**: Concurrency/service/timer hardening & `R2` diffs.
     - **Canal 3 (`gpt-6.2-sol`, `medium`/`high`)**: Atomic micro-task proposals (`2–6` files);
       `Local AGY` integrates.
     - CLI invocation:
       `Get-Content -Raw "scratch\<id>_prompt.md" | codex exec -s read-only --ephemeral -c "model_reasoning_effort=""high""" -o "scratch\<id>_verdict.md" -`
4. **Deterministic Non-Blocking Fallback Chain & Anti-Self-Ratification**:
   - Never self-ratify deliverables in the same producing turn.
   - Preflight quotas with `0` tokens (`agy usage --json` / `QuotaPulse.exe status`):
     1. **Primary (Cross-Family CLI):** `Pool A` (`codex exec`) or `Pool C` (`agy --model claude-opus-5-5-high` / `claude-sonnet-5-5-high`) when funded.
     2. **Secondary (Same-Platform Clean-Context CLI):** `Pool B` via CLI (`agy --model gemini-4-carbon-high --mode plan --sandbox ...`) whenever `Pool A` and `Pool C` are exhausted or below weekly floor.
   - Every audit receipt MUST record Pool, CLI Command, Model, Effort, Handoff ID (`GOB-YYYYMMDD-NN`),
     and SHA.
5. **Unified Effort Discipline & Development Quota Checkpoint (`<= 10%` Rule)**:
   - For all **engineering, planning, and auditing agents**, reasoning effort `Bajo` / `Low` is
     **STRICTLY PROHIBITED**, `Muy Alto` / `xHigh` / `Max` is **STRICTLY RESTRICTED** to exclusive
     security/concurrency arbitration, and legacy/retired models (`Gemini 3.8 Flash`, `6 Luna`,
     `6.1 Terra`, series `5.6`) are **STRICTLY PROHIBITED**.
   - At **`<= 10%` remaining 5-hour quota** in the active development pool, record a clean checkpoint
     in `prompt.txt` and pause long operations until reset or explicit pool switch.
   - Only `Local AGY` writes `prompt.txt`. Every agent response MUST conclude with the standardized
     **Protocolo de Continuidad Operativa** block.

### VIII. Flow Clarity (`Mode L` / `Mode T`) & Mandatory Closeout Traceability

1. **Canonical One-Line Spanish Flow Comment**: Every non-trivial production C# method, worker
   step, IPC handler, or UI controller action SHOULD carry a single-line flow comment immediately
   above its declaration (`<= 110` chars, Spanish prose with English technical identifiers):
   `// <origen o entrada> -> <verbo en presente + decisión> -> <resultado, consumidor o efecto>`
2. **Anti-Bloat Exclusions**: Records, DTOs, POCO configuration models, auto-properties, trivial DI
   constructors, generated WinForms designer files (`*.Designer.cs`), and test suites (`tests/`)
   are EXCLUDED.
3. **Safe Ordering (`Mode L` vs `Mode T`)**: Default to `Mode L` (comments only, zero movement on
   existing delicate lifecycle/IPC/WinForms handle code). `Mode T` is allowed in newly authored
   files or explicitly audited scopes with zero behavioral drift.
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

**Version**: 1.2.0 | **Ratified**: 2026-12-14 | **Last Amended**: 2026-12-15
