# Requirements Checklist — Spec 001

- [x] `FR-01`..`FR-09` mapped to `T001`..`T007`.
- [x] Triple Fail-Closed Billing Lock (`useAiCredits`, `useG1Credits`, API-key env vars, `--settings {"useG1Credits":false}`) explicitly specified.
- [x] Hard `<= 0.5%` delta circuit breaker and `15%` weekly reserve floor specified.
- [x] Zero real token burn in xUnit tests enforced via `IAgyCliRunner` fakes and temp directories.
- [x] `speckit-qa` risk classification (`HIGH`) gates verified in `tasks.md`.
