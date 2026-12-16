# Marco de Trabajo Multi-Agente y Órdenes de Ejecución CLI — QuotaPulse

**Versión:** `2.0.0` (`GOB-20261215-01`)
**Doctrina Constitucional:** Principios VI, VII y VIII (`.specify/memory/constitution.md` `v1.2.0`)
**Shell de Estación Local:** Windows PowerShell `5.1` (`F:\08 - Desarrollo\QuotaPulse`)

---

## 1. Regla Rectora: Operación Multi-Agente CLI-First (Obligatoria)

En **QuotaPulse**, toda operación de agentes independientes (diseño arquitectónico, revisión cross-family, auditoría adversarial, `R2` de diffs, hardening de concurrencia o escaneos masivos) **DEBE ejecutarse por línea de comandos (`agy` / `codex`)** con prompts versionables en `scratch\<handoff_id>_prompt.md` y dictámenes guardados en `scratch\<handoff_id>_verdict.md`.

- **Prohibida la sustitución silenciosa por subagentes internos (`invoke_subagent(research)`):** cuando el shell tiene acceso a `agy.exe` y/o `codex`, el Orquestador (`Local AGY`) **debe despachar por CLI** para asegurar aislamiento real de contexto, selección explícita de modelo/pool (`gemini-4-carbon-high`, `claude-opus-5-5-high`, `claude-sonnet-5-5-high`, `gpt-6.2-astra`, `gpt-6.2-sol`) y trazabilidad verificable.
- **Únicas excepciones válidas para `invoke_subagent`:** herramientas ligadas a la plataforma (`browser`, `image-generator`) o un bloqueo técnico explícitamente reportado donde la terminal no puede correr comandos (por ejemplo, tras renombrar la carpeta raíz del workspace en caliente).

```mermaid
flowchart TD
    subgraph PoolB["POOL B · ANTIGRAVITY GEMINI 4 (Orquestación, Integración y CLI Aislado)"]
        ORCH["Orquestador & Integrador Maestro\nGemini 4 Neon (High)\nÚnico escritor en disco, builds .NET, speckit-stabilize y prompt.txt"]
        HYD["Escaneos & Lectura CLI\nGemini 4 Hydrogen (Medio/Alto)\nagy --model gemini-4-hydrogen-medium --mode plan --sandbox --print"]
        CARB["Frontera Arquitectónica & Auditoría CLI Aislada\nGemini 4 Carbon (Alto; xHigh restringido)\nagy --model gemini-4-carbon-high --mode plan --sandbox --print"]
        ORCH -->|"CLI Read-Only"| HYD
        ORCH -->|"CLI Read-Only"| CARB
    end

    subgraph PoolC["POOL C · ANTIGRAVITY ANTHROPIC (Cuota Separada en agy.exe)"]
        OPUS["Auditoría Adversarial Cross-Family CLI\nClaude Opus 5.5 (Alto)"]
        SONNET["Re-verificación R2, C#/WinForms y Docs CLI\nClaude Sonnet 5.5 (Medio / Alto)"]
    end

    subgraph PoolA["POOL A · CODEX CLI / CHATGPT PLUS (Canales Externos)"]
        ASTRA["Canal 1 CLI: Seguridad & Arquitectura\ngpt-6.2-astra (Alto)"]
        SOL["Canales 2 y 3 CLI: Hardening, xUnit & Micro-lotes\ngpt-6.2-sol (Medio / Alto)"]
    end

    ORCH ==>|"CLI Cross-Family (agy --print)"| PoolC
    ORCH ==>|"CLI Externo (codex exec)"| PoolA
    PoolC -.->|"Dictamen Independiente en scratch/*.md"| ORCH
    PoolA -.->|"Dictamen Adversarial en scratch/*.md"| ORCH
```

---

## 2. Catálogo de Modelos, Roles y Reglas de Esfuerzo

| Pool | Modelo (ID CLI exacto en `agy` / `codex`) | Esfuerzo Permitido | Rol Principal | Restricción Estricta |
| :--- | :--- | :---: | :--- | :--- |
| **Pool B** | `gemini-4-neon-high` / `gemini-4-neon-medium` | **`Alto`** *(default)* / `Medio` | **Orquestador & Integrador Maestro (`Local AGY`)**: escritura en disco, `dotnet build/test`, `speckit-stabilize`, `ROADMAP.md`, `prompt.txt`. | Único escritor en disco. Prohibido `Low`. |
| **Pool B** | `gemini-4-hydrogen-medium` / `gemini-4-hydrogen-high` | `Medio` / `Alto` | Escaneos masivos de archivos, búsqueda documental, parseo de logs vía CLI. *(Nota: `gemini-4-hydrogen-low` está reservado **únicamente** a pulsos runtime del producto `QuotaPulse`, jamás a agentes de desarrollo).* | No usar para decisiones de seguridad o arquitectura. |
| **Pool B** | `gemini-4-carbon-high` | **`Alto`** (`xhigh` restringido) | Diseño fundacional, depuración raíz de servicios/concurrencia/pipes/timers y **auditoría independiente en sesión CLI limpia** si Pool A y Pool C están agotados o en piso semanal. | `xHigh` solo ante crisis técnica justificada. |
| **Pool C** | `claude-opus-5-5-high` | **`Alto`** | Auditoría adversarial cross-family CLI (candados de facturación, ACLs de Named Pipes, servicio headless, fugas) y ratificación de cierre cuando Pool A no está disponible. | Cuota semanal/5h separada (`3p-*` en `agy usage`). |
| **Pool C** | `claude-sonnet-5-5-high` / `claude-sonnet-5-5-medium` | `Medio` / **`Alto`** | Re-verificación quirúrgica `R2` de diffs C#/WinForms, diseño de casos de borde xUnit y revisión documental vía CLI. | Acotar siempre a `1–2` módulos o diff exacto. |
| **Pool A** | `gpt-6.2-astra` *(Canal 1 Codex CLI)* | **`Alto`** (`Muy Alto` solo seguridad) | Threat modeling externo, arbitraje constitucional y ratificación de release vía `codex exec`. | `Muy Alto` reservado a seguridad profunda; `Ultra` solo crisis. |
| **Pool A** | `gpt-6.2-sol` *(Canales 2 y 3 Codex CLI)* | `Medio` / **`Alto`** | Pruebas extremas de servicio/energía (`Canal 2`) y micro-tareas atómicas de `2–6` archivos (`Canal 3`) vía `codex exec`. | Compilaciones completas corren en `Local AGY` (`0` tokens Codex). |

**Modelos Vetados Constitucionalmente:** `Gemini 3.8 Flash`, `6 Luna`, `6.1 Terra` y serie `5.6`.

---

## 3. Órdenes Exactas de Ejecución CLI (Windows PowerShell 5.1)

> **Regla Crítica de PowerShell 5.1:** No usar `&&` ni `||` (usar `;` y verificar `$LASTEXITCODE`). Para prompts largos en `agy`, escribir el prompt saneado en `scratch\<handoff_id>_prompt.md` y pasarlo como argumento a `--print (Get-Content -Raw "scratch\<handoff_id>_prompt.md")` (en `codex exec` sí se envía por `stdin` con `-`), incluyendo siempre `--settings "{\"useG1Credits\":false}"` para garantizar **cero consumo de créditos pagos** también durante auditorías CLI.

### 3.1 Paso 0 Obligatorio — Preflight de Cuotas Disponibles (`0` Tokens)

Antes de despachar cualquier agente CLI, verificar qué pools tienen cuota activa y que el pool actual supere el umbral del `10 %`:

```powershell
& "$env:LOCALAPPDATA\QuotaPulse\bin\QuotaPulse.exe" status
agy usage --json | ConvertFrom-Json | ForEach-Object {
    foreach ($g in $_.command.data.groups) {
        foreach ($b in $g.buckets) {
            [pscustomobject]@{
                Group     = $g.name
                BucketId  = $b.id
                Remaining = "{0:P1}" -f $b.remaining_fraction
                Disabled  = [bool]$b.disabled
                ResetUtc  = $b.reset_time
            }
        }
    }
} | Format-Table -AutoSize
```

### 3.2 Ejecución CLI — Pool C (`Claude Sonnet 5.5` / `Claude Opus 5.5` en Solo Lectura)

Ideal para auditoría adversarial cross-family (`Opus`) o re-verificación `R2` de un diff (`Sonnet`) cuando `3p-weekly` y `3p-5h` tienen cuota disponible:

```powershell
New-Item -ItemType Directory -Force -Path "scratch" | Out-Null

# Revisión quirúrgica R2 / Código C# / Tests con Claude Sonnet 5.5 (High)
agy --model claude-sonnet-5-5-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print (Get-Content -Raw "scratch\GOB-20261215-R2_prompt.md") |
    Tee-Object -FilePath "scratch\GOB-20261215-R2_verdict.md"

# Auditoría de seguridad / arquitectura / cierre con Claude Opus 5.5 (High)
agy --model claude-opus-5-5-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print (Get-Content -Raw "scratch\GOB-20261215-AUDIT_prompt.md") |
    Tee-Object -FilePath "scratch\GOB-20261215-AUDIT_verdict.md"
```

### 3.3 Ejecución CLI — Pool B en Sesión Limpia Aislada (`Gemini 4 Carbon` / `Hydrogen`)

Obligatorio como **fallback secundario CLI sin auto-ratificación** cuando tanto `Pool A` (Codex) como `Pool C` (`3p-weekly == 0%`) no están disponibles, o cuando el usuario solicita explícitamente análisis profundo con `Carbon`:

```powershell
New-Item -ItemType Directory -Force -Path "scratch" | Out-Null

# Diseño profundo / Auditoría independiente en contexto aislado limpio con Gemini 4 Carbon (High)
agy --model gemini-4-carbon-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print (Get-Content -Raw "scratch\GOB-20261215-CARBON_prompt.md") |
    Tee-Object -FilePath "scratch\GOB-20261215-CARBON_verdict.md"

# Relevamiento mecánico rápido de solo lectura con Gemini 4 Hydrogen (Medium)
agy --model gemini-4-hydrogen-medium --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print (Get-Content -Raw "scratch\scan_prompt.md")
```

### 3.4 Ejecución CLI — Pool A (`Codex CLI` en Solo Lectura)

Cuando `codex` está instalado y con cuota semanal sobre el piso de reserva:

```powershell
if (Get-Command codex -ErrorAction SilentlyContinue) {
    Get-Content -Raw "scratch\GOB-20261215-CODEX_prompt.md" |
        codex exec -s read-only --ephemeral -c "model_reasoning_effort=""high""" -o "scratch\GOB-20261215-CODEX_verdict.md" -
} else {
    Write-Warning "codex CLI no detectado en PATH: enrutar auditoría a Pool C CLI (Claude) o Pool B CLI Aislado (Carbon High)."
}
```

### 3.5 Uso Restringido de Subagentes Internos en Chat de Antigravity

- **`browser` subagent (`Model: "flash"`):** únicamente para flujos web interactivos.
- **`image-generator` subagent:** únicamente para generar activos visuales/íconos `.png`.
- **`research` subagent:** **NO usar en reemplazo de CLI (`agy` / `codex`)** para auditorías o agentes independientes; solo admisible como contingencia explícitamente declarada si el shell CLI está bloqueado.

---

## 4. Cadena Determinista de Fallback y Prohibición de Auto-Ratificación

1. **La sesión productora (`Local AGY`) jamás auto-ratifica su propio código.**
2. **Orden de enrutamiento CLI obligatorio (`read-only`):**
   - **Opción 1 (Cross-Family CLI):** `Pool A` (`codex exec`) o `Pool C` (`agy --model claude-opus-5-5-high` / `claude-sonnet-5-5-high`), priorizando el pool cross-family con cuota disponible verificada.
   - **Opción 2 (Misma Plataforma, Contexto Limpio Aislado por CLI):** Si `Pool A` está agotado/pausado y `Pool C` está en `0 %`, ejecutar obligatoriamente el comando CLI de la sección **3.3** (`agy --model gemini-4-carbon-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print`), dejando constancia exacta en el acta: `Verificación Independiente CLI: Pool B Aislado · Gemini 4 Carbon (High)`.

---

## 5. Contrato de Handoff, Ledger Atómico y Checkpoint `<= 10 %`

1. **Todo despacho CLI lleva:** `Handoff ID` (`GOB-YYYYMMDD-NN`), rama Git, `HEAD` SHA, spec activa (`.specify/feature.json`), lista exacta de archivos (`1–2` módulos) y veredicto esperado (`RATIFICADO` | `REQUIERE AJUSTE` | `BLOQUEADO`).
2. **Registro Atómico:** Usar `.agents/skills/agent-orchestrator/scripts/PersistentHandoffLedger.ps1` sobre `docs/audit/evidencias/handoff_ledger.json` para evitar reprocesar entregas duplicadas.
3. **Checkpoint Preventivo por Cuota Baja (`<= 10 %`):** Si `agy usage --json` muestra `gemini-5h.remaining_fraction <= 0.10`, el Orquestador detiene el inicio de fases largas, escribe el estado exacto en `prompt.txt` y reporta el `reset_time` verificado.
4. **Escritura Serializada:** Solo `Local AGY` actualiza `prompt.txt`.
