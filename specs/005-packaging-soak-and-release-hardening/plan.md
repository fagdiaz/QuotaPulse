# Plan 005: Packaging, Resource Footprint & Release Hardening

- Create `scripts/publish.ps1` (`dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true`).
- Create `scripts/install-autostart.ps1` (clean IPC shutdown of prior resident, promote to `%LOCALAPPDATA%\AgyPulse\bin\AgyPulse.exe`, Start Menu shortcut, `HKCU Run` autostart, optional start).
- Create `scripts/uninstall.ps1` (clean IPC shutdown, remove `HKCU Run` entry, Start Menu shortcut, stable bin, optional `-PurgeData`).
- Publish portable binary, measure live resident RAM/handles & verify JSON status output + clean shutdown (`0` tokens consumed).
- Dispatch independent read-only audit (`GOB-20261214-06`) and close out via `speckit-stabilize`.
