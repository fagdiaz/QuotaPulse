# Alcance y Requisitos Canónicos — AgyPulse

**Estado:** Línea Base Aprobada (`v1.0.0` · Bootstrap Arquitectónico `GOB-20261214-01`)
**Ubicación del Proyecto:** `F:\08 - Desarrollo\AgyPulse`
**Stack Objetivo:** C# / `.NET 8` (`net8.0-windows10.0.19041.0`), WinForms nativo modo oscuro, CLI + Residente de sesión de usuario + IPC por Named Pipe.

---

## 1. Problema y Propuesta de Valor

En Google Antigravity (`agy`), cada grupo de modelos (`Gemini Models` — Pool B; `Claude and GPT models` — Pool C) comparte dos ventanas de cuota:
1. **Ventana semanal (`weekly`)** vinculada al nivel de suscripción.
2. **Ventana móvil de 5 horas (`5h`)** cuyo reloj de reinicio (`reset_time = T_primer_token + 5h`) **permanece detenido mientras la cuota está al 100 % sin uso**.

Cuando el desarrollador comienza a trabajar tras varias horas de inactividad, recién en ese instante arranca la cuenta regresiva de 5 horas completas. En cambio, si un servicio ultraligero inicia la ventana apenas se restablece al 100 % consumiendo una fracción mínima (`~0.02 %–0.15 %`, con tope duro constitucional `<= 0.5 %`), el reloj de 5 horas corre de manera continua: al sentarse a programar, el usuario encuentra frecuentemente **~99.8 % de cuota disponible con reinicio en 1h–2h**, obteniendo en la práctica casi **doble tanque consecutivo** sin esperas muertas.

Adicionalmente, en lugar de limitarse a un temporizador pasivo, **`AgyPulse.exe`** actúa como **Centro de Control y Compañero de Estación Antigravity** (ícono en bandeja del sistema + ventana bajo demanda + subcomandos CLI) para monitorear todos los pools de cuota, blindar contra consumo accidental de créditos pagos, despachar comandos multi-agente y mantener limpias las conversaciones locales.

---

## 2. Requisitos Funcionales (`FR`)

### Motor de Pulso de Ventana de 5 Horas (`FR-01`..`FR-06`)
- **`FR-01` Lectura Oficial sin Costo de Tokens:** Consultar estado de cuota exclusivamente mediante `agy.exe usage --json` (`0` tokens consumidos), parseando `groups[].buckets[]` (`gemini-5h`, `gemini-weekly`, `3p-5h`, `3p-weekly`), `remaining_fraction`, `reset_time` (UTC RFC 3339) y `disabled`.
- **`FR-02` No Redundancia en Ventana Activa:** Si `gemini-5h.remaining_fraction < 0.9999` y `reset_time > UtcNow`, el reloj de 5 horas ya está corriendo; el motor **no** dispara ningún pulso y programa la próxima evaluación determinista en `reset_time + graceBufferSeconds` (default `35s`).
- **`FR-03` Disparo Ultraligero con Tope Duro `<= 0.5 %`:** Cuando la ventana de 5 horas está en reposo (`remaining_fraction >= 0.9999` o `reset_time` vencido/ausente) y las 6 compuertas de seguridad están en verde, ejecutar exactamente un pulso mínimo:
  ```powershell
  agy.exe --model gemini-4-hydrogen-low --effort low --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --output-format json --print-timeout 45s --print "Reply only: OK"
  ```
  Medir `delta = before_fraction - after_fraction`. Si `delta > 0.005` (`0.5 %`), abrir disyuntor (`PAUSED_DELTA_CEILING_EXCEEDED`) y suspender pulsos automáticos hasta revisión del usuario.
- **`FR-04` Piso de Reserva de Cuota Semanal:** Pausar automáticamente los pulsos si `gemini-weekly.remaining_fraction <= WeeklyReserveFloor` (configurable, default `0.15` / `15 %`, mínimo duro `0.05` / `5 %`) para no erosionar el último tramo semanal.
- **`FR-05` Modos de Horario (`24/7 Always-Warm` vs `Smart Schedule`):** Soportar modo continuo `24/7` (predeterminado) y modo opcional de franja horaria activa / pre-calentamiento (por ejemplo, iniciar pulsos 3 horas antes del horario habitual de trabajo y pausar de madrugada).
- **`FR-06` Higiene Automática de Conversaciones Sintéticas:** Capturar `conversation_id` de la salida JSON de cada pulso y eliminarlo de inmediato con `agy.exe conversations clean -y <conversation_id>`. Si la limpieza falla transitoriamente, persistir el ID en una cola local acotada de huérfanos para barrido en el siguiente ciclo.

### Escudo Fail-Closed de Suscripción y Cero Créditos Pagos (`FR-07`..`FR-09`)
- **`FR-07` Verificación de Suscripción Activa:** Confirmar que `agy.exe usage --json` devuelva `status == "SUCCESS"` con buckets `gemini-5h` y `gemini-weekly` presentes y habilitados (`disabled != true`). Si la sesión expiró, la suscripción caducó o `agy` está autenticado solo por API Key cruda, pasar a `PAUSED_SUBSCRIPTION_INACTIVE`.
- **`FR-08` Triple Candado Contra Créditos Pagos:** Bloquear todo pulso automático o manual si:
  1. `%USERPROFILE%\.gemini\config\config.json` tiene `userSettings.useAiCredits == true` (o el archivo existe corrupto impidiendo verificarlo);
  2. `%USERPROFILE%\.gemini\antigravity-cli\settings.json` tiene `useG1Credits == true`, o existen variables de entorno de facturación directa (`GEMINI_API_KEY`, `GOOGLE_API_KEY`, `GOOGLE_GENAI_USE_VERTEXAI`, `ANTHROPIC_API_KEY`);
  3. además, inyectar siempre `--settings "{\"useG1Credits\":false}"` en cada invocación CLI del pulso.
- **`FR-09` Auditoría Local Transparente:** Registrar cada evaluación, bloqueo o pulso en un ledger JSONL rotado local (`%LOCALAPPDATA%\AgyPulse\logs\pulse-ledger.jsonl`) con marcas UTC, estado de los 3 candados, fracción previa/posterior, delta `%`, tokens consumidos, `reset_time` nuevo y resultado de limpieza del `conversation_id`.

### Servicio Residente de Usuario, Autostart e IPC (`FR-10`..`FR-13`)
- **`FR-10` Inicio Automático con Windows sin UAC:** Ejecutarse en la sesión interactiva del usuario actual (`AgyPulse.exe --resident`) registrado de forma reversible en `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (con script opcional de Tarea Programada al inicio de sesión).
- **`FR-11` Instancia Única e IPC Local:** Garantizar instancia única por usuario mediante `Mutex` nombrado + servidor Named Pipe restringido al SID del usuario actual (`\\.\pipe\AgyPulse.<UserSid>`). Si el usuario ejecuta `AgyPulse.exe` sin argumentos cuando el residente ya corre, el nuevo proceso solicita por IPC abrir/traer al frente la ventana del Centro de Control y termina limpiamente.
- **`FR-12` Resiliencia ante Suspensión / Hibernación:** Suscribirse a `SystemEvents.PowerModeChanged` (`PowerModes.Resume`) y validar reloj de pared UTC para recalcular inmediatamente el estado de `reset_time` al despertar la PC.
- **`FR-13` Subcomandos CLI Rápidos:** Soportar desde terminal `AgyPulse.exe status [--json]`, `AgyPulse.exe pulse-now`, `AgyPulse.exe pause [--minutes N]`, `AgyPulse.exe resume`, `AgyPulse.exe ui` y `AgyPulse.exe autostart <enable|disable|status>`.

### Bandeja del Sistema y Ventana de Utilidades ("Control Center") (`FR-14`..`FR-18`)
- **`FR-14` Bandeja del Sistema (System Tray HUD):** Ícono dinámico según estado (`Activo / Ventana Óptima`, `Esperando Reset`, `Pausado por Escudo de Créditos / Cuota Semanal`, `Error / Sin Suscripción`), tooltip con resumen instantáneo (`Gemini 5h: 99.8% · Reset en 1h 14m`) y menú contextual rápido (`Abrir Centro de Control`, `Refrescar Cuota`, `Forzar Pulso <= 0.5%`, `Pausar 1h / 5h / Reanudar`, `Iniciar con Windows`, `Salir`).
- **`FR-15` Tablero Dual-Pool & Radar de Ventana Óptima ("Sprint Window Advisor"):** Vista principal en modo oscuro nativo con barras en vivo y cuenta regresiva local exacta para **Pool B (`Gemini 4`: 5h + Semanal)** y **Pool C (`Claude / GPT`: 5h + Semanal)**, indicador destacado de **"Ventana Dulce de Trabajo"** (ej. cuota `>= 90 %` y reinicio en `< 90 min`) y aviso preventivo cuando la cuota cae a `<= 10 %` (regla constitucional de checkpoint).
- **`FR-16` Panel de Escudo de Facturación e Historial de Pulsos:** Visualización en tiempo real de `useAiCredits` (IDE), `useG1Credits` (CLI), variables de entorno de API Key, estado de suscripción, configuración de piso semanal/horario y tabla de últimos pulsos (consumo real en `%` y tokens).
- **`FR-17` Utilidad — Despachador Rápido Multi-Agente 3-Pools:** Asistente integrado que, leyendo la cuota real disponible en Pool B y Pool C, recomienda la ruta óptima según la doctrina 3-Pools (`Local AGY Neon`, `Carbon`, `Claude Opus/Sonnet` o `Codex Astra/Sol`) y copia al portapapeles o lanza en terminal los comandos CLI exactos de auditoría/ejecución y plantillas de Handoff (`GOB-YYYYMMDD-NN`).
- **`FR-18` Utilidad — Higiene de Conversaciones `agy` y Monitor de Workspaces Spec Kit:**
  1. Gestor visual sobre `agy conversations list`, `compact` y `clean --keep-recent N` (con vista previa `--dry-run` antes de limpiar conversaciones viejas).
  2. Selector rápido de proyectos locales (`F:\08 - Desarrollo\*` y `trustedWorkspaces`), mostrando la spec activa en `.specify/feature.json`, rama Git actual, antigüedad de `prompt.txt` y botones para abrir terminal con `agy` en ese directorio o inspeccionar el último relevo.

---

## 3. Requisitos No Funcionales (`NFR`)

- **`NFR-01` Integridad de Foco y Pantalla Completa:** Prohibido abrir ventanas espontáneamente, robar foco o emitir notificaciones sonoras/visuales mientras otra aplicación está en pantalla completa (juegos, presentaciones, video).
- **`NFR-02` Huella Acotada:** CPU en reposo `< 0.2 %`, Working Set residente `< 60 MB` con ventana cerrada, logs JSONL rotados con límite máximo en disco (`<= 5 MB` totales).
- **`NFR-03` Privacidad y Cero Secretos:** Nunca leer ni persistir `oauth_creds.json`, tokens OAuth ni claves de API (solo verificar existencia booleana de nombres de variable de entorno sin registrar jamás su valor).
- **`NFR-04` Pruebas Herméticas Cero-Cuota:** `100 %` de la suite automatizada xUnit debe ejecutarse contra dobles sintéticos (`IAgyCliRunner` fake y directorios temporales), consumiendo `0` tokens reales y `0` escrituras en `%USERPROFILE%\.gemini`.
- **`NFR-05` Compilación Determinista:** `TreatWarningsAsErrors=true`, `Nullable=enable`, publicación portable `win-x64` reproducible.
