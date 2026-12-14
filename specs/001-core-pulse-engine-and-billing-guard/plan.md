# Plan 001: Core Pulse Engine & Fail-Closed Billing Guard

## 1. Architecture & Components

- **Solution:** `AgyPulse.sln` referencing `src/AgyPulse.Core/AgyPulse.Core.csproj` (`net8.0-windows10.0.19041.0`) and `tests/AgyPulse.Tests/AgyPulse.Tests.csproj` (`net8.0-windows10.0.19041.0`, `xUnit`).
- **Abstractions for Determinism & Zero-Quota Testing:**
  - `IAgyCliRunner`: executes `agy.exe` arguments via `ProcessStartInfo.ArgumentList`, UTF-8 redirected stdout/stderr read asynchronously in parallel, explicit timeout with `Kill(entireProcessTree: true)`.
  - `IBillingEnvironmentProbe`: reads configured paths for IDE `config.json`, CLI `settings.json`, and checks boolean presence (never values) of paid API-key environment variables.
  - `TimeProvider` (`System.TimeProvider`, built into .NET 8) for deterministic UTC clock testing without flaky `Task.Delay`.
- **Modules in `src/AgyPulse.Core`:**
  - `Cli/`: `AgyCliResult`, `IAgyCliRunner`, `ProcessAgyCliRunner`, `AgyCommandBuilder`.
  - `Quota/`: `QuotaModels` (`QuotaSnapshot`, `QuotaGroup`, `QuotaBucket`, `SprintWindowAssessment`), `AgyUsageParser`, `SprintWindowAdvisor`.
  - `Billing/`: `BillingGuardStatus`, `BillingGuardResult`, `IBillingEnvironmentProbe`, `FileSystemBillingProbe`, `BillingAndSubscriptionGuard`.
  - `Storage/`: `AgyPulseConfig`, `AgyPulseState`, `PulseLedgerEntry`, `AppConfigStore`, `PulseStateStore`, `RotatedJsonlLedger`.
  - `Pulse/`: `PulseEngineStatus`, `PulseEvaluationResult`, `OrphanConversationCleaner`, `PulseEngine`.

## 2. Constitutional Compliance Check

- **§I (Zero Paid Credits):** Hard lock verified statically (`useG1Credits` present in `AgyCommandBuilder`) and dynamically in unit tests.
- **§II (`<= 0.5%` Ceiling & Cleanup):** `MaxAllowedDeltaFraction = 0.005` enforced with persistent circuit breaker; `OrphanConversationCleaner` bounded to `50` IDs.
- **§III (No Secrets):** `FileSystemBillingProbe` checks `!string.IsNullOrWhiteSpace(val)` only; never stores or logs env variable contents or reads `oauth_creds.json`.
- **§V (Synthetic Tests):** Every negative path tested using `FakeAgyCliRunner` + temp directories + `FakeTimeProvider`.
- **§VIII (Flow Clarity):** Every non-trivial production method documented with single-line Spanish flow comment (`<= 110` chars).
