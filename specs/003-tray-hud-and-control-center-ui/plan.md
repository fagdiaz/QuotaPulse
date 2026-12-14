# Plan 003: System Tray HUD & Dark-Mode Control Center UI

- `src/AgyPulse.App/Tray/DynamicTrayIconFactory.cs`: GDI+ icon generator with mandatory `DestroyIcon` cleanup.
- `src/AgyPulse.App/Tray/TrayHudController.cs`: `NotifyIcon`, context menu actions, full-screen-safe notifications.
- `src/AgyPulse.App/Forms/DarkTheme.cs`: palette + DWM dark title bar (`DWMWA_USE_IMMERSIVE_DARK_MODE`).
- `src/AgyPulse.App/Forms/ControlCenterForm.cs`: on-demand tabbed Control Center with Tab 1 (Dual-Pool HUD & Sprint Radar) and Tab 2 (Billing Shield, Config & Ledger), plus extensible tab host for Spec 004.
- Wire `ResidentApplicationContext.cs` to `TrayHudController` + on-demand `ControlCenterForm`, and fix `Program.cs` console redirect check (`!Console.IsOutputRedirected`).
- Add hidden-fixture STA WinForms tests in `tests/AgyPulse.Tests/TrayAndControlCenterUiTests.cs`.
