# Plan Técnico — Spec 010 (`010-headless-background-service-and-ui-client-split`)

1. **Contratos IPC y Gestión de Ciclo de Vida (`QuotaPulse.Core`):**
   - Extender `IpcRequest`/`IpcResponse` en `NamedPipeIpc.cs` con `ServiceHealthInfo` y `UpdatedConfig`.
   - Agregar detección de salto de reloj UTC por suspensión/hibernación en `PulseSchedulerHost.cs` (para servicio headless sin WinForms `SystemEvents`).
   - Crear `ServiceLifecycleManager.cs` (`QuotaPulse.Core/Autostart/`) para consultar salud por IPC, iniciar `QuotaPulse.Service.exe` oculto, detener por IPC (con validación PID+StartTime), reiniciar y gestionar autostart apuntando a `QuotaPulse.Service.exe`.
2. **Proyecto Headless `src/QuotaPulse.Service` (`QuotaPulse.Service.exe`):**
   - Crear `QuotaPulse.Service.csproj` (`WinExe`, sin `UseWindowsForms`), `Program.cs` y `QuotaPulseServiceHost.cs` (Mutex de servicio, `PulseEngine`, `PulseSchedulerHost`, `ResidentIpcServer` con `health`, `status`, `refresh`, `pulse-now`, `pause`, `resume`, `save-config`, `shutdown`).
   - Agregar `QuotaPulse.Service.csproj` a `QuotaPulse.sln`.
3. **App Visual Pura (`src/QuotaPulse.App`):**
   - Refactorizar `Program.cs` para operar como cliente visual puro (y CLI con subcomando `service status|start|stop|restart`), sin correr el motor local al abrir la ventana.
   - Actualizar `ControlCenterForm.cs` con banner prominente de estado del servicio (`🟢 SERVICIO ACTIVO · Corriendo` / `🔴 SERVICIO DETENIDO`), PID/Uptime en vivo, botones `Iniciar` / `Reiniciar` / `Detener Servicio`, y polling ligero IPC (`3s`, `0` tokens).
   - Actualizar `TrayHudController.cs` (manteniendo compatibilidad de pruebas) para reflejar estado del servicio.
4. **Empaquetado, Scripts y Despliegue (`Directory.Build.props`, `scripts/*.ps1`):**
   - Subir `<Version>2.1.0</Version>`, publicar ambos binarios (`QuotaPulse.Service.exe` + `QuotaPulse.exe`), registrar tarea programada `QuotaPulseService` (`ONLOGON` + auto-reinicio) + `HKCU Run`, y limpiar completamente en `uninstall.ps1`.
5. **Pruebas Herméticas + Auditoría CLI + Verificación en Vivo:**
   - Crear `tests/QuotaPulse.Tests/HeadlessServiceAndUiSplitTests.cs` (`0` tokens reales).
   - Ejecutar auditoría adversarial independiente vía CLI, `speckit-stabilize` (`7/7 PASS`), publicar, instalar y verificar servicio activo en runtime real (`0` tokens).
