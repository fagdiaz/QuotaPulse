# Compuertas de Riesgo Pre-Implementación — AgyPulse

## HIGH: Facturación Cero Créditos Pagos y Ejecución `agy.exe`
- [ ] ¿`tasks.md` exige verificar `config.json` (`useAiCredits`), `settings.json` (`useG1Credits`), variables de entorno de API Key y `agy usage --json` antes de cualquier pulso?
- [ ] ¿Se fuerza `--settings "{\"useG1Credits\":false}"` usando `ProcessStartInfo.ArgumentList` con timeout explícito y `Kill(entireProcessTree: true)`?
- [ ] ¿Existe disyuntor para `delta > 0.005` (`0.5 %`), piso semanal (`15 %` default) y limpieza inmediata `agy conversations clean -y <id>`?
- [ ] ¿Las pruebas xUnit son 100 % sintéticas (`FakeAgyCliRunner`), con `0` consumo real de cuota y `0` acceso al `%USERPROFILE%\.gemini` real?

## HIGH: Residente Windows, IPC y Autostart
- [ ] ¿`NamedPipeServerStream` restringe acceso a `PipeOptions.CurrentUserOnly` / SID del usuario actual y acota el tamaño máximo del payload?
- [ ] ¿Se suscribe y desuscribe limpiamente de `SystemEvents.PowerModeChanged` (`PowerModes.Resume`)?
- [ ] ¿El autostart en `HKCU\...\Run` es reversible y sus tests operan sobre una ruta/clave sintética inyectada?

## MEDIUM: WinForms UI, Bandeja y Foco
- [ ] ¿Se libera explícitamente todo `HICON` dinámico (`DestroyIcon`) y el formulario al cerrarse para sostener `< 60 MB` RAM?
- [ ] ¿Se respeta `FullScreenDetector` (cero robo de foco ni alertas intrusivas en pantalla completa)?
