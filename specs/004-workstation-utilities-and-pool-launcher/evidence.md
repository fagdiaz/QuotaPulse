# Evidence — Spec 004 (`004-workstation-utilities-and-pool-launcher`)

- **Date (UTC):** `2026-12-14`
- **Handoff ID:** `GOB-20261214-05`
- **Build:** `dotnet build AgyPulse.sln -c Release` -> **PASS (`0` warnings, `0` errors)**.
- **Tests:** `dotnet test AgyPulse.sln -c Release --no-build` -> **PASS (`23/23` discovered/passed, `0` failed, `0` skipped, `0` real tokens)**.
- **Verified Features:** Live quota-aware 3-Pool routing (Pool C Claude Opus/Sonnet when funded, isolated Pool B Carbon High when `3p-weekly == 0%`), hardlocked `--settings {"useG1Credits":false}` in every generated CLI command, fast `.specify/feature.json` + `.git/HEAD` scanner, `agy conversations` hygiene tab with explicit confirmation, and 4-tab STA WinForms handle test.
