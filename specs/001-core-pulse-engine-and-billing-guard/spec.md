# Spec 001: Core Pulse Engine & Fail-Closed Billing Guard

**Feature Directory:** `specs/001-core-pulse-engine-and-billing-guard`
**Status:** Active (`Single-Spec §VI`)
**Risk Classification:** `HIGH` (Billing shield, `agy.exe` process invocation, quota delta circuit breaker, local persistence)
**Canonical References:** `FR-01..FR-09`, `NFR-02..NFR-05`, Constitution `v1.0.0` §I, §II, §III, §V, §VIII.

---

## 1. Objective

Implement `AgyPulse.sln`, `src/AgyPulse.Core`, and the 100% hermetic xUnit test suite `tests/AgyPulse.Tests` delivering:
1. Official `agy.exe usage --json` parser (`AgyUsageParser`) and `SprintWindowAdvisor`.
2. **Triple Fail-Closed Billing & Subscription Guard** (`BillingAndSubscriptionGuard`) reading IDE `config.json` (`userSettings.useAiCredits`), CLI `settings.json` (`useG1Credits`), direct-billing environment variable names, and active Google subscription buckets.
3. **Pulse State Machine** (`PulseEngine`) enforcing no-op when a 5-hour window is already ticking (`remaining_fraction < 0.9999 && reset_time > UtcNow`), weekly reserve floor (`15%` default, `5%` hard minimum), optional active-hours schedule, ultra-frugal `gemini-4-hydrogen-low` pulse with mandatory `--settings "{\"useG1Credits\":false}"`, and `0.5%` (`0.005`) hard delta circuit breaker.
4. **Spotless Conversation Hygiene** (`OrphanConversationCleaner`) invoking `agy.exe conversations clean -y <conversation_id>` with bounded crash-safe orphan retry persistence (`<= 50` entries).
5. **Bounded Local Persistence** (`AppConfigStore`, `PulseStateStore`, `RotatedJsonlLedger` capped at `1 MB` × `5` files) under `%LOCALAPPDATA%\AgyPulse\`.

## 2. Acceptance Scenarios

- **AC-01 (No Redundant Pulse):** When `gemini-5h` has `remaining_fraction = 0.97` and `reset_time = UtcNow + 4h`, `EvaluateAndPulseAsync` executes `0` `--print` calls and schedules next check at `reset_time + graceBufferSeconds`.
- **AC-02 (Paid Credits Triple Lock):** When `useAiCredits == true`, OR `useG1Credits == true`, OR `config.json`/`settings.json` is malformed JSON, OR `GEMINI_API_KEY` / `GOOGLE_API_KEY` / `GOOGLE_GENAI_USE_VERTEXAI` / `ANTHROPIC_API_KEY` is non-empty, `EvaluateAndPulseAsync` returns `PausedBilling` and executes `0` `--print` calls.
- **AC-03 (Inactive Subscription):** When `agy usage --json` returns non-zero exit code, `status != "SUCCESS"`, missing `gemini-5h`/`gemini-weekly`, or `disabled == true`, engine returns `PausedSubscription` with passive backoff (`15 min`) and executes `0` `--print` calls.
- **AC-04 (Weekly Floor):** When `gemini-weekly.remaining_fraction <= WeeklyReserveFloor` (`0.15` default), engine returns `PausedWeeklyFloor` and schedules next check at `gemini-weekly.reset_time` (capped by periodic check).
- **AC-05 (Clean Pulse & Auto-Cleanup):** When `gemini-5h` is idle (`remaining_fraction >= 0.9999` or `reset_time <= UtcNow`) and all gates pass, engine invokes `agy` with `ArgumentList` containing `--model gemini-4-hydrogen-low`, `--effort low`, `--mode plan`, `--sandbox`, `--disable-slash-commands`, `--settings {"useG1Credits":false}`, `--output-format json`, `--print-timeout 45s`, `--print "Reply only: OK"`. It then cleans `<conversation_id>` via `conversations clean -y <id>`, re-reads `usage --json`, records a JSONL ledger entry, and schedules `newResetTime + graceBuffer`.
- **AC-06 (`0.5%` Delta Circuit Breaker):** If `before_fraction - after_fraction > 0.005`, engine trips `CircuitBreakerTripped = true` in persisted state and blocks subsequent automatic pulses until explicitly cleared by the user.
- **AC-07 (Orphan Cleanup Retry):** If `conversations clean -y <id>` fails transiently, `<id>` is persisted in `state.json` (`<= 50` bounded queue) and retried automatically on the next evaluation cycle.
- **AC-08 (Zero-Token Hermetic Tests):** `dotnet test AgyPulse.sln -c Release` runs with `0` invocations of real `agy.exe` and `0` reads/writes to real `%USERPROFILE%\.gemini`.
