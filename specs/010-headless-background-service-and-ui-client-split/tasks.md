# Tasks — Spec 010 (`010-headless-background-service-and-ui-client-split`)

- [x] **T01:** Extender `NamedPipeIpc.cs` (`ServiceHealthInfo`, `UpdatedConfig`), agregar detector de wake/resume por salto UTC en `PulseSchedulerHost.cs` y crear `ServiceLifecycleManager.cs`.
- [x] **T02:** Crear proyecto headless `src/QuotaPulse.Service` (`QuotaPulse.Service.csproj`, `QuotaPulseServiceHost.cs`, `Program.cs`) y registrarlo en `QuotaPulse.sln`.
- [x] **T03:** Refactorizar `src/QuotaPulse.App` (`Program.cs`, `ControlCenterForm.cs`, `TrayHudController.cs`) a cliente visual puro con indicador en vivo `Servicio: ACTIVO/DETENIDO` y botones Iniciar/Detener/Reiniciar.
- [x] **T04:** Actualizar `Directory.Build.props` (`v2.1.0`), `scripts/publish.ps1`, `scripts/install-autostart.ps1` (Task Scheduler `ONLOGON` + `HKCU`) y `scripts/uninstall.ps1`.
- [x] **T05:** Crear `tests/QuotaPulse.Tests/HeadlessServiceAndUiSplitTests.cs` y validar build Release + suite xUnit completa (`54/54 PASS`, `0` tokens reales).
- [x] **T06:** Ejecutar auditoría independiente por CLI (`GOB-20261215-S010-AUDIT` + `R2 RATIFICADO`), remediar los 5 hallazgos (`3 P1 + 2 P2`), correr `speckit-stabilize` (`7/7 PASS`), publicar/instalar ambos binarios, verificar runtime en vivo y registrar minuta en `DEVELOPMENT_LOG.md`.
