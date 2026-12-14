# Evidence — Spec 001 (`001-core-pulse-engine-and-billing-guard`)

- **Date (UTC):** `2026-12-14`
- **Handoff ID:** `GOB-20261214-02`
- **Environment:** Windows x64, `.NET SDK 9.0.314`, target `net8.0-windows10.0.19041.0` (`TreatWarningsAsErrors=true`, `Nullable=enable`).
- **Build Command:** `dotnet build AgyPulse.sln -c Release` -> **PASS (`0` warnings, `0` errors)**.
- **Test Command:** `dotnet test AgyPulse.sln -c Release --no-build` -> **PASS (`13/13` discovered/passed, `0` failed, `0` skipped, `0` real tokens consumed)**.
- **Safety Verification:** Static + unit tests confirmed `--settings {"useG1Credits":false}` injected via `ArgumentList`, fail-closed abort on `useAiCredits=true`, `useG1Credits=true`, malformed JSON, `GEMINI_API_KEY`, disabled subscription, weekly floor `<= 15%`, active 5h no-op, `> 0.5%` circuit breaker, orphan conversation cleanup retry, and JSONL rotation.
- **Cleanup:** All temp test directories (`%TEMP%\AgyPulse.Tests.*`) disposed automatically; zero mutations to real `%USERPROFILE%\.gemini`.
