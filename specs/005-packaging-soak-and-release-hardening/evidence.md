# Evidence — Spec 005 (`005-packaging-soak-and-release-hardening`)

- **Date (UTC):** `2026-12-14`
- **Handoff ID:** `GOB-20261214-06` / `GOB-20261214-06-R2` (Independent Read-Only Audit · Pool B Isolated)
- **Build:** `dotnet build AgyPulse.sln -c Release` -> **PASS (`0` warnings, `0` errors)** (`TreatWarningsAsErrors=true`, `Nullable=enable`).
- **Tests:** `dotnet test AgyPulse.sln -c Release --no-build` -> **PASS (`27/27` discovered/passed, `0` failed, `0` skipped, `0` real tokens burned)**.
- **Portable Publication:** `scripts/publish.ps1` -> `publish/win-x64/AgyPulse.exe` (`~25.1 MB` single-file `win-x64`).
- **Live Runtime Verification (`[V]`):**
  - Resident footprint measured: **`WorkingSet = 48.64 MB`** (`< 60 MB` Constitutional bound), **`PrivateMem = 12.03 MB`**, **`Handles = 342`**.
  - IPC JSON `status --json` returned `"success": true`, verified `residentPid` and active billing shield (`0` tokens consumed).
  - IPC `shutdown` returned `"Deteniendo residente AgyPulse limpiamente."` with **`0` orphan processes**.
- **Independent Audit (`GOB-20261214-06` + `R2`):** `0` P0 defects; all 9 P1/P2 findings (`AUD-01`..`AUD-09`, including PS 5.1 CRT escaping `--settings '{\"useG1Credits\":false}'` and test hermiticity) remediated and verified with dedicated regression tests (`AuditRemediationRegressionTests.cs`).
- **Stabilization Gate:** `speckit-stabilize` -> **`7/7` PASS**.
- **Not Executed / User Decision:** Automatic `git commit`/`git push` and permanent installation to `HKCU\...\Run` (`scripts/install-autostart.ps1 -StartNow`) are left explicitly to user authorization per Constitution Governance.
