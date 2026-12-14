# Tasks 001: Core Pulse Engine & Fail-Closed Billing Guard

- [x] **T001** Create `AgyPulse.sln`, `src/AgyPulse.Core/AgyPulse.Core.csproj`, and `tests/AgyPulse.Tests/AgyPulse.Tests.csproj` (with xUnit packages) aligned with `Directory.Build.props`.
- [x] **T002** Implement `src/AgyPulse.Core/Cli/` (`IAgyCliRunner`, `AgyCliResult`, `AgyCommandBuilder`, `ProcessAgyCliRunner` with `ArgumentList`, parallel stdout/stderr reading, and timeout tree-kill).
- [x] **T003** Implement `src/AgyPulse.Core/Quota/` (`QuotaModels`, `AgyUsageParser` matching real `agy usage --json` schema, and `SprintWindowAdvisor`).
- [x] **T004** Implement `src/AgyPulse.Core/Billing/` (`IBillingEnvironmentProbe`, `FileSystemBillingProbe`, `BillingAndSubscriptionGuard` implementing the Triple Fail-Closed Paid-Credits & Active Subscription Lock).
- [x] **T005** Implement `src/AgyPulse.Core/Storage/` (`AgyPulseConfig`, `AgyPulseState`, `PulseLedgerEntry`, `AppConfigStore`, `PulseStateStore`, and `RotatedJsonlLedger` capped at `1 MB x 5` files).
- [x] **T006** Implement `src/AgyPulse.Core/Pulse/` (`OrphanConversationCleaner` and `PulseEngine` state machine with no-op on active window, weekly floor, schedule window, `0.5%` delta circuit breaker, and forced manual pulse respecting billing lock).
- [x] **T007** Implement hermetic xUnit test suite in `tests/AgyPulse.Tests/` covering `AC-01`..`AC-08` (parsing, all 6 billing/subscription gates, malformed JSON, env var flags, active window no-op, weekly floor, schedule window, `>0.5%` circuit breaker, orphan retry queue, and JSONL rotation).
- [x] **T008** Run `dotnet build AgyPulse.sln -c Release`, `dotnet test AgyPulse.sln -c Release --no-build`, `speckit-stabilize`, record `evidence.md`, update `ROADMAP.md` and `DEVELOPMENT_LOG.md`.
