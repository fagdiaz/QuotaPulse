# Evidence — Spec 002 (`002-resident-daemon-ipc-and-autostart`)

- **Date (UTC):** `2026-12-14`
- **Handoff ID:** `GOB-20261214-03`
- **Build:** `dotnet build AgyPulse.sln -c Release` -> **PASS (`0` warnings, `0` errors)** across `Core`, `App`, and `Tests`.
- **Tests:** `dotnet test AgyPulse.sln -c Release --no-build` -> **PASS (`16/16` discovered/passed, `0` failed, `0` skipped, `0` real tokens)**.
- **Defect Caught & Fixed:** Hardening test exposed a Windows Named Pipe `FlushFileBuffers` deadlock on oversized (`> 64 KB`) payloads; fixed with bounded `CancellationTokenSource` write timeouts and removing blocking `FlushAsync` on aborted streams.
- **Runtime Verification (`[V]`):** Launched `AgyPulse.exe --resident`, queried live `status` over Named Pipe (`CurrentUserOnly`), confirmed `WaitingForReset` + `useAiCredits=false` (`0` tokens burned), and verified clean exit via `AgyPulse.exe shutdown` (`0` orphan processes).
