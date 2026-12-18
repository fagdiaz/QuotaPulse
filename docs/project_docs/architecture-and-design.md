# Arquitectura y Diseño Técnico — AgyPulse

**Versión de Diseño:** `1.0.0` (`GOB-20261214-01` · Análisis Inicial `Gemini 4 Carbon High`)
**Plataforma:** Windows 10/11 x64 · `.NET 8` (`net8.0-windows10.0.19041.0`) · WinForms Nativo + CLI + Named Pipe IPC.

---

## 1. Decisiones Arquitectónicas Fundamentales

### ADR-01: Proceso Residente en Sesión de Usuario vs. Windows Service (`Session 0`)
Se elige un **proceso residente de instancia única en la sesión interactiva del usuario** (`WinExe` iniciado al logon vía `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` o Tarea Programada de usuario) en lugar de un servicio `Session 0` (`sc.exe` / `LocalSystem`), por cuatro razones técnicas verificadas:
1. **Contexto de Credenciales de `agy.exe`:** Toda la configuración y sesión de Antigravity reside en `%USERPROFILE%\.gemini\` (`config\config.json`, `antigravity-cli\settings.json`, `antigravity-cli\conversations\`). Un servicio `LocalSystem` en `Session 0` carece del perfil interactivo del usuario y requeriría elevación UAC innecesaria (violando *Least Privilege*).
2. **UI Bajo Demanda sin Duplicar Binarios:** El mismo ejecutable `AgyPulse.exe` aloja el ícono de bandeja (`NotifyIcon`), abre instantáneamente la ventana de Centro de Control al hacer clic (destruyendo o liberando controles pesados al cerrarla para mantener `< 60 MB` RAM) y responde a invocaciones CLI (`AgyPulse.exe status`) por Named Pipe.
3. **Eventos de Energía y Pantalla Completa:** En la sesión interactiva puede suscribirse directamente a `SystemEvents.PowerModeChanged` (`Resume`) y consultar `SHQueryUserNotificationState` / ventana foreground para respetar la **Integridad de Pantalla Completa**.
4. **Autostart Reversible sin Administrador:** Se activa y desactiva limpiamente desde la UI o CLI sin permisos de administrador.

### ADR-02: Estrategia de Pulso Mínimo (`<= 0.5 %`) Basada en el Contrato Real de `agy usage --json`
El relevamiento empírico en esta estación demostró que:
- `agy.exe usage --json` devuelve en `0s` y con **`0` tokens** la estructura exacta de `command.data.groups[].buckets[]`, incluyendo `remaining_fraction` (`double` `0.0..1.0`), `reset_time` (ISO-8601 UTC) y `disabled` (`bool`).
- La cuenta regresiva de 5 horas se inicia con **cualquier consumo no nulo de tokens** sobre un bucket en reposo y fija `reset_time = T_primer_token + 5h`.
- Por lo tanto, no hace falta quemar un `0.5 %` completo: se ejecuta un micro-turno con `gemini-4-hydrogen-low` (`~0.02 %–0.15 %`), usando **`0.5 %` (`0.005`) como techo máximo de seguridad (circuit breaker)**. Esto deja **~99.8 %** de la ventana de 5 horas disponible para trabajar y protege la cuota semanal (`33.6` ventanas de 5h por semana).

---

## 2. Topología de Componentes y Solución `.NET`

```mermaid
flowchart TD
    subgraph UserSession["Sesión Interactiva de Windows (Usuario Actual · Sin UAC)"]
        CLI["AgyPulse.exe (Modo CLI)\nstatus | pulse-now | pause | resume | ui | autostart"]
        PIPE["Named Pipe IPC (ACL Usuario Actual)\n\\\\.\\pipe\\AgyPulse.<UserSid>"]

        subgraph Resident["AgyPulse.exe --resident (Mutex de Instancia Única)"]
            SCHED["PulseSchedulerWorker\nTimer UTC + PowerModes.Resume"]
            GUARD["BillingAndSubscriptionGuard\nTriple Candado Cero Créditos Pagos"]
            RUNNER["AgyCliAdapter (IAgyCliRunner)\nusage --json | --print | conversations"]
            CLEAN["OrphanConversationCleaner\nconversations clean -y <id>"]
            LEDGER["RotatedJsonlLedger\n%LOCALAPPDATA%\\AgyPulse\\logs"]
            TRAY["TrayHudController\nNotifyIcon + FocusIntegrityGuard"]
            WIN["ControlCenterForm (On-Demand UI)\n1. Cuotas 3-Pools & Radar Sprint\n2. Escudo Créditos & Ledger\n3. Despachador CLI Multi-Agente\n4. Higiene Conversaciones & Specs"]
        end
    end

    subgraph AgyEcosystem["Interfaces Oficiales Sancionadas de Antigravity"]
        AGY["agy.exe CLI"]
        IDECFG["~/.gemini/config/config.json\n(userSettings.useAiCredits)"]
        CLICFG["~/.gemini/antigravity-cli/settings.json\n(useG1Credits)"]
        SPECS["Repositorios Locales\nF:\\08 - Desarrollo\\* (.specify/feature.json)"]
    end

    CLI <-->|"JSON RPC local"| PIPE
    PIPE <--> SCHED
    PIPE <--> WIN
    TRAY --> WIN
    SCHED --> GUARD
    GUARD -->|"Read-only"| IDECFG
    GUARD -->|"Read-only"| CLICFG
    GUARD --> RUNNER
    RUNNER -->|"Subproceso finito con timeout"| AGY
    SCHED --> CLEAN
    CLEAN --> RUNNER
    SCHED --> LEDGER
    WIN --> SCHED
    WIN -->|"Read-only"| SPECS
```

### Estructura de Proyectos Planeada (`AgyPulse.sln`)

```text
F:\08 - Desarrollo\AgyPulse\
├── Directory.Build.props            # net8.0-windows10.0.19041.0, Nullable, TreatWarningsAsErrors
├── AgyPulse.sln                     # Creado en Spec 001
├── src/
│   ├── AgyPulse.Core/               # Dominio puro sin acoplamiento a WinForms (100% testeable)
│   │   ├── Billing/                 # BillingAndSubscriptionGuard (Triple Lock + env vars check)
│   │   ├── Quota/                   # AgyUsageParser, QuotaSnapshot, SprintWindowAdvisor
│   │   ├── Pulse/                   # PulseStateMachine, PulseCircuitBreaker, OrphanCleaner
│   │   ├── Cli/                     # IAgyCliRunner, ProcessAgyCliRunner (timeouts + kill tree)
│   │   ├── Ipc/                     # NamedPipeServer/Client contracts (User-SID ACL)
│   │   ├── Storage/                 # AppConfigStore, RotatedJsonlLedger (%LOCALAPPDATA%\AgyPulse)
│   │   └── Workspaces/              # MultiPoolCommandBuilder, SpecKitWorkspaceScanner
│   └── AgyPulse.App/                # Ejecutable unificado (Residente + Bandeja + Ventana + CLI)
│       ├── Program.cs               # Parseo CLI -> IPC attach o arranque ResidentApplicationContext
│       ├── Tray/                    # TrayHudController, DynamicIconRenderer, FullScreenDetector
│       ├── Autostart/               # RegistryRunAutostartManager (HKCU Run reversible)
│       └── Forms/                   # ControlCenterForm y pestañas de utilidades en modo oscuro
└── tests/
    └── AgyPulse.Tests/              # Suite xUnit hermética (0 consumo de tokens reales)
```

---

## 3. Máquina de Estados del Motor de Pulso y 6 Compuertas

```mermaid
stateDiagram-v2
    [*] --> Evaluating: Arranque / Timer UTC / PowerModes.Resume / Manual
    Evaluating --> PausedBilling: Gate 1/2 FAIL (useAiCredits=true, useG1Credits=true o API Key env)
    Evaluating --> PausedSubscription: Gate 3 FAIL (agy usage != SUCCESS o bucket disabled)
    Evaluating --> WaitingForReset: Ventana 5h ya activa (remaining < 0.9999 y reset_time > UtcNow)
    Evaluating --> PausedWeeklyFloor: Gate 4 FAIL (gemini-weekly <= piso 15%)
    Evaluating --> PausedSchedule: Gate 5 Fuera de horario activo (si Smart Schedule está ON)
    Evaluating --> Pulsing: Ventana en reposo (100%) y 6 compuertas PASS
    Pulsing --> CleaningAndVerifying: Pulso OK (--settings useG1Credits:false)
    CleaningAndVerifying --> CircuitBreakerTripped: Gate 6 FAIL (delta > 0.5%)
    CleaningAndVerifying --> WaitingForReset: Conversación borrada + nuevo reset_time programado
    WaitingForReset --> Evaluating: UtcNow >= reset_time + 35s (o Resume de suspensión)
    PausedBilling --> Evaluating: Cambio detectado / Reintento pasivo (15 min) / Manual
    PausedSubscription --> Evaluating: Backoff pasivo (15–30 min) / Manual
    PausedWeeklyFloor --> Evaluating: En reset_time semanal o cambio de piso
```

### Contratos JSON Oficiales Verificados (`agy.exe`)

1. **Lectura de Cuota (`agy.exe usage --json`):**
   - `status`: `"SUCCESS"`
   - `command.data.groups[]`:
     - `Gemini Models` -> buckets `gemini-weekly` y `gemini-5h`
     - `Claude and GPT models` -> buckets `3p-weekly` y `3p-5h`
   - Campos por bucket: `id`, `window` (`"5h"` | `"weekly"`), `remaining_fraction` (`0.0..1.0`), `reset_time` (RFC 3339 UTC, opcional cuando `disabled == true`), `disabled` (`bool`, opcional).

2. **Pulso Ultraligero (`agy.exe --print --output-format json`):**
   ```text
   agy.exe --model gemini-4-hydrogen-low --effort low --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --output-format json --print-timeout 45s --print "Reply only: OK"
   ```
   - Extrae `conversation_id` y `usage.total_tokens`.
   - Inmediatamente invoca: `agy.exe conversations clean -y <conversation_id>`.

---

## 4. Diseño del Centro de Control (Ventana Bajo Demanda)

La ventana `ControlCenterForm` se instancia únicamente cuando el usuario la abre (clic en bandeja o `AgyPulse.exe ui`) y se libera al cerrarse (el residente continúa en bandeja con huella mínima). Consta de **4 módulos prácticos**:

1. **Dashboard de Cuotas & Radar de Sprint:**
   - Tarjetas visuales para **Pool B (Gemini 4)** y **Pool C (Claude / 3P)** con porcentaje exacto (`99.3 %`), hora local de reinicio (`17:50:02`) y tiempo restante (`Faltan 0h 58m`).
   - Indicador **"⚡ Ventana Dulce"**: resalta cuando tienes alta cuota disponible (`>= 90 %`) y el reinicio ocurrirá pronto (`<= 90 min`), ideal para lanzar sesiones intensas sabiendo que el tanque se rellena enseguida.
   - Controles directos: `Refrescar Ahora`, `Forzar Pulso Manual (<= 0.5 %)`, `Pausar 1h / 5h / Reanudar`.
2. **Escudo de Facturación & Auditoría de Pulsos:**
   - Semáforo en tiempo real de los 3 candados (`config.json -> useAiCredits`, `settings.json -> useG1Credits`, variables de entorno de API Key y estado de suscripción).
   - Configuración de piso de reserva semanal (`15 %` default), modo `24/7` vs franja horaria y arranque con Windows.
   - Tabla con los últimos pulsos registrados en `pulse-ledger.jsonl` (hora, fracción antes/después, `%` consumido, tokens, limpieza de conversación).
3. **Despachador Multi-Agente 3-Pools (Orquestación CLI):**
   - Cruza la cuota actual de `Pool B` y `Pool C` con la matriz constitucional de modelos y genera con 1 clic el comando listo para terminal o portapapeles (`agy --model ... --mode plan --sandbox --print ...` o `codex exec -s read-only ...`) y el bloque de Handoff `GOB-YYYYMMDD-NN`.
4. **Higiene de Conversaciones & Workspaces Spec Kit:**
   - Visor de almacenamiento de `agy conversations list` con acciones seguras de compactación (`agy conversations compact`) y limpieza con vista previa (`--dry-run` / `--keep-recent 20`).
   - Tarjetas de proyectos en `F:\08 - Desarrollo` y `trustedWorkspaces` mostrando `.specify/feature.json`, rama Git, estado de `prompt.txt` y botón para abrir consola/proyecto.

---

## 5. Seguridad, Almacenamiento Local y Límites

- **Directorio de Datos de Usuario:** `%LOCALAPPDATA%\AgyPulse\`
  - `config.json`: preferencias locales de `AgyPulse` (piso semanal, modo horario, notificaciones, rutas de workspaces).
  - `state.json`: último snapshot de cuota, estado del disyuntor y lista acotada (`<= 50`) de `orphan_conversation_ids` pendientes de limpieza.
  - `logs\pulse-ledger.jsonl`: rotación automática al superar `1 MB` (máximo `5` archivos retenidos).
- **Seguridad IPC:** El servidor `NamedPipeServerStream` se crea con `PipeSecurity` permitiendo lectura/escritura exclusivamente al `WindowsIdentity.GetCurrent().User` (SID del propietario) y `PipeOptions.CurrentUserOnly`, impidiendo inyección de comandos por otros usuarios locales.

---

## 6. Invariante Cero Destellos de Consola en Windows (Subprocesos Headless)

En Windows, cuando un binario `WinExe` (`QuotaPulse.Service.exe` / `QuotaPulse.exe`) lanza un proceso hijo CLI con `UseShellExecute = false` y `CreateNoWindow = true`, ese hijo corre **sin consola adjunta**. Sin embargo, `CREATE_NO_WINDOW` **no se hereda** automáticamente por procesos nietos: si el hijo ejecuta otro binario CUI (`IMAGE_SUBSYSTEM_WINDOWS_CUI`) sin pasar `CREATE_NO_WINDOW` (`HideWindow` / `windowsHide: true`), Windows crea una ventana visible de Terminal/Consola (`CASCADIA_HOSTING_WINDOW_CLASS` / `ConsoleWindowClass`) que parpadea ~1 segundo y se cierra.

### Causas Raíz Empíricamente Verificadas y Mitigaciones Obligatorias

1. **`agy.exe` (`auto_updater.go` -> `agy.exe --bg-updater` cada 15 min):**
   - **Causa:** `agy.exe` consulta `%USERPROFILE%\.gemini\antigravity-cli\last_check.timestamp` con un cooldown de 15 minutos — exactamente igual a `PulseSchedulerHost.MaxSleepSlice` (`15 min`). En cada despertar periódico del servicio, el cooldown ya expiró y `agy.exe` lanza un subproceso desacoplado `agy.exe --bg-updater` sin `CREATE_NO_WINDOW`, abriendo una ventana visible de Windows Terminal (`Title=...\agy.exe`) por ~1 segundo.
   - **Mitigación obligatoria (`ProcessAgyCliRunner.CreateStartInfo`):** Inyectar `AGY_CLI_DISABLE_AUTO_UPDATE=true` en `ProcessStartInfo.Environment` (verificado en `auto_updater.go:285`: *"Auto-update disabled via environment variable AGY_CLI_DISABLE_AUTO_UPDATE"*), junto con `UseShellExecute = false`, `CreateNoWindow = true` y `WindowStyle = ProcessWindowStyle.Hidden`. No afecta el auto-updater cuando el usuario ejecuta `agy` manualmente en su propia terminal.
   - **Prueba de regresión:** `ProcessAgyCliRunner_DisablesAutoUpdaterAndHidesWindow_ToPreventBgUpdaterConsoleFlash`.

2. **Wrapper `npm` de Codex (`node.exe` + `codex.js` -> `codex.exe`):**
   - **Causa:** `codex.js` invoca `child_process.spawn(binaryPath, ..., { stdio: "inherit", env })` sin `windowsHide: true`, provocando una ventana de consola visible para `codex.exe` en cada consulta.
   - **Mitigación obligatoria (`ProcessCodexCliRunner.ResolveLaunchSpec`):** Resolver y ejecutar directamente el binario nativo `codex.exe` dentro de `@openai/codex-win32-x64` / `arm64` (layouts hoisted, anidado y vendor) con `CreateNoWindow = true` y `WindowStyle = ProcessWindowStyle.Hidden`, salteando `node.exe + codex.js`.
   - **Prueba de regresión:** `ProcessCodexCliRunner_PrefersNativeNpmCodexExeOverNodeWrapper_ToPreventConsoleFlash`.

### Regla para Futuros Cambios
Ningún subproceso periódico del servicio puede depender de wrappers intermedios (`.cmd`, `.bat`, `.js`, lanzadores con auto-updater desacoplado) sin comprobar que **ni el hijo ni sus nietos** creen ventanas visibles en Windows.
