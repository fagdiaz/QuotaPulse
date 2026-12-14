# Marco de Trabajo Multi-Agente y Órdenes de Ejecución CLI — AgyPulse

**Versión:** `1.0.0` (`GOB-20261214-01`)
**Doctrina Constitucional:** Principios VI, VII y VIII (`.specify/memory/constitution.md`)
**Shell de Estación Local:** Windows PowerShell `5.1` (`F:\08 - Desarrollo\AgyPulse`)

---

## 1. Arquitectura de 3 Pools de Cuota Independientes

`AgyPulse` aplica la versión más evolucionada del marco multi-agente de `OneITB23` combinada con la disciplina de preservación de cuota de `ResourceOptimizer`:

```mermaid
flowchart TD
    subgraph PoolB["POOL B · ANTIGRAVITY GEMINI 4 (Orquestación, Integración y Escaneos)"]
        ORCH["Orquestador & Integrador Maestro\nGemini 4 Neon (High)\nÚnico escritor en disco, builds .NET, speckit-stabilize y prompt.txt"]
        HYD["Escaneos & Subagentes Rápidos\nGemini 4 Hydrogen (Medio/Alto)\nInventarios read-only y lectura de logs"]
        CARB["Frontera Arquitectónica & Fallback Aislado\nGemini 4 Carbon (Alto; xHigh restringido)\nDiseño profundo, IPC/concurrencia y auditoría aislada"]
        ORCH --- HYD
        ORCH --- CARB
    end

    subgraph PoolC["POOL C · ANTIGRAVITY ANTHROPIC (Cuota Separada en agy.exe)"]
        OPUS["Auditoría Adversarial Cross-Family\nClaude Opus 5.5 (Alto)"]
        SONNET["Re-verificación R2, C#/WinForms y Docs\nClaude Sonnet 5.5 (Medio / Alto)"]
    end

    subgraph PoolA["POOL A · CODEX CLI / CHATGPT PLUS (Canales Externos)"]
        ASTRA["Canal 1: Seguridad & Arquitectura\n6.2 Astra (Alto; Muy Alto solo seguridad crítica)"]
        SOL["Canales 2 y 3: Hardening, xUnit & Micro-lotes\n6.2 Sol (Medio / Alto)"]
    end

    ORCH ==>|"Auditoría Cross-Family CLI / Handoff"| PoolC
    ORCH ==>|"Auditoría & Hardening Externo"| PoolA
    PoolC -.->|"Dictamen Independiente Read-Only"| ORCH
    PoolA -.->|"Dictamen Adversarial / Tests"| ORCH
```

---

## 2. Catálogo de Modelos, Roles y Reglas de Esfuerzo

| Pool | Modelo (ID CLI exacto en `agy` / `codex`) | Esfuerzo Permitido | Rol Principal | Restricción Estricta |
| :--- | :--- | :---: | :--- | :--- |
| **Pool B** | `gemini-4-neon-high` / `gemini-4-neon-medium` | **`Alto`** *(default)* / `Medio` | **Orquestador & Integrador Maestro (`Local AGY`)**: escritura en disco, `dotnet build/test`, `speckit-stabilize`, `ROADMAP.md`, `prompt.txt`. | Único escritor en disco. Prohibido `Low`. |
| **Pool B** | `gemini-4-hydrogen-medium` / `gemini-4-hydrogen-high` | `Medio` / `Alto` | Escaneos masivos de archivos, búsqueda documental, parseo de logs. *(Nota: `gemini-4-hydrogen-low` está reservado **únicamente** al ping de 1 palabra del producto `AgyPulse`, jamás a agentes de desarrollo).* | No usar para decisiones de seguridad o arquitectura. |
| **Pool B** | `gemini-4-carbon-high` | **`Alto`** (`xhigh` restringido) | Diseño fundacional, depuración raíz de concurrencia/pipes/timers y **auditoría independiente en sesión CLI limpia** si Pool A y Pool C están en `0 %`. | `xHigh` solo ante crisis técnica justificada. |
| **Pool C** | `claude-opus-5-5-high` | **`Alto`** | Auditoría adversarial cross-family (Triple Candado de facturación, ACLs de Named Pipes, autostart, fugas) y ratificación de cierre cuando Pool A no está disponible. | Cuota semanal/5h separada (`3p-*` en `agy usage`). |
| **Pool C** | `claude-sonnet-5-5-high` / `claude-sonnet-5-5-medium` | `Medio` / **`Alto`** | Re-verificación quirúrgica `R2` de diffs C#/WinForms, diseño de casos de borde xUnit y revisión documental. | Acotar siempre a `1–2` módulos o diff exacto. |
| **Pool A** | `gpt-6.2-astra` *(Canal 1 Codex)* | **`Alto`** (`Muy Alto` solo seguridad) | Threat modeling externo, arbitraje constitucional y ratificación de release. | `Muy Alto` reservado a seguridad profunda; `Ultra` solo crisis. |
| **Pool A** | `gpt-6.2-sol` *(Canales 2 y 3 Codex)* | `Medio` / **`Alto`** | Pruebas extremas de concurrencia/energía (`Canal 2`) y micro-tareas atómicas de `2–6` archivos (`Canal 3`). | Compilaciones completas corren en `Local AGY` (`0` tokens Codex). |

**Modelos Vetados Constitucionalmente:** `Gemini 3.8 Flash`, `6 Luna`, `6.1 Terra` y serie `5.6`.

---

## 3. Órdenes Exactas de Ejecución CLI (Windows PowerShell 5.1)

> **Regla Crítica de PowerShell 5.1:** No usar `&&` ni `||` (usar `;` y verificar `$LASTEXITCODE`). Para prompts largos o con comillas, escribir primero el prompt saneado en `scratch\<handoff_id>_prompt.md` y enviarlo por `stdin` (`Get-Content -Raw ... | agy ...`), incluyendo siempre `--settings "{\"useG1Credits\":false}"` para garantizar **cero consumo de créditos pagos** también durante auditorías CLI.

### 3.1 Paso 0 Obligatorio — Preflight de Cuotas Disponibles (`0` Tokens)

Antes de despachar cualquier agente CLI, verificar qué pools tienen cuota activa y que el pool actual supere el umbral del `10 %`:

```powershell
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
# 1. Preparar prompt acotado (Handoff ID + SHA + archivos exactos, sin secretos)
New-Item -ItemType Directory -Force -Path "scratch" | Out-Null

# 2A. Revisión quirúrgica R2 / Código C# / Tests con Claude Sonnet 5.5 (High)
Get-Content -Raw "scratch\GOB-20261214-R2_prompt.md" |
    agy --model claude-sonnet-5-5-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print |
    Tee-Object -FilePath "scratch\GOB-20261214-R2_verdict.md"

# 2B. Auditoría de seguridad / arquitectura / cierre con Claude Opus 5.5 (High)
Get-Content -Raw "scratch\GOB-20261214-AUDIT_prompt.md" |
    agy --model claude-opus-5-5-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print |
    Tee-Object -FilePath "scratch\GOB-20261214-AUDIT_verdict.md"
```

### 3.3 Ejecución CLI — Pool B en Sesión Limpia Aislada (`Gemini 4 Carbon` / `Neon` / `Hydrogen`)

Obligatorio como **fallback secundario sin auto-ratificación** cuando tanto `Pool A` (Codex) como `Pool C` (`3p-weekly == 0%`) no están disponibles, o para escaneos rápidos fuera del contexto principal:

```powershell
# Auditoría independiente en contexto aislado limpio con Gemini 4 Carbon (High)
Get-Content -Raw "scratch\GOB-20261214-CARBON_prompt.md" |
    agy --model gemini-4-carbon-high --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print |
    Tee-Object -FilePath "scratch\GOB-20261214-CARBON_verdict.md"

# Relevamiento mecánico rápido de solo lectura con Gemini 4 Hydrogen (Medium)
Get-Content -Raw "scratch\scan_prompt.md" |
    agy --model gemini-4-hydrogen-medium --mode plan --sandbox --disable-slash-commands --settings "{\"useG1Credits\":false}" --print
```

### 3.4 Ejecución CLI — Pool A (`Codex CLI` en Solo Lectura)

Cuando `codex` está instalado y con cuota activa en la estación:

```powershell
if (Get-Command codex -ErrorAction SilentlyContinue) {
    Get-Content -Raw "scratch\GOB-20261214-CODEX_prompt.md" |
        codex exec -s read-only --ephemeral -c "model_reasoning_effort=""high""" -o "scratch\GOB-20261214-CODEX_verdict.md" -
} else {
    Write-Warning "codex CLI no detectado en PATH: enrutar auditoría a Pool C (Claude) o Pool B Aislado (Carbon High)."
}
```

### 3.5 Delegación Interna por Subagentes en Chat de Antigravity

Dentro de una sesión interactiva del Orquestador (`Local AGY`):
- **`research` subagent:** para inspeccionar múltiples archivos, comparar specs o auditar en contexto aislado de solo lectura sin inflar la ventana del Orquestador.
- **`browser` subagent (`Model: "flash"`):** únicamente si se requiere verificar documentación web interactiva o flujos web.
- **`image-generator` subagent:** para generar íconos `.png`/activos visuales de alta resolución cuando una spec de UI lo requiera.

---

## 4. Cadena Determinista de Fallback y Prohibición de Auto-Ratificación

1. **La sesión productora (`Local AGY`) jamás auto-ratifica su propio código.**
2. **Orden de enrutamiento para revisión independiente (`read-only`):**
   - **Opción 1 (Cross-Family):** `Pool A` (`Codex 6.2 Astra/Sol`) o `Pool C` (`Claude Opus/Sonnet 5.5`), priorizando el pool cross-family con cuota disponible verificada.
   - **Opción 2 (Misma Plataforma, Contexto Limpio Aislado):** Si `Pool A` no está disponible y `Pool C` tiene `remaining_fraction == 0` (como ocurre cuando `3p-weekly` aguarda su `reset_time`), ejecutar el comando de la sección **3.3** (`agy --model gemini-4-carbon-high --mode plan --sandbox ...`) o un subagente `research` limpio, dejando constancia explícita en el acta: `Verificación Independiente: Pool B Aislado · Gemini 4 Carbon (High)`.

---

## 5. Contrato de Handoff, Ledger Atómico y Checkpoint `<= 10 %`

1. **Todo despacho lleva:** `Handoff ID` (`GOB-YYYYMMDD-NN`), rama Git, `HEAD` SHA, spec activa (`.specify/feature.json`), lista exacta de archivos (`1–2` módulos) y veredicto esperado (`RATIFICADO` | `REQUIERE AJUSTE` | `BLOQUEADO`).
2. **Registro Atómico:** Usar `.agents/skills/agent-orchestrator/scripts/PersistentHandoffLedger.ps1` sobre `docs/audit/evidencias/handoff_ledger.json` para evitar reprocesar entregas duplicadas.
3. **Checkpoint Preventivo por Cuota Baja (`<= 10 %`):** Si `agy usage --json` muestra `gemini-5h.remaining_fraction <= 0.10`, el Orquestador detiene el inicio de fases largas, escribe el estado exacto en `prompt.txt` y reporta el `reset_time` verificado.
4. **Escritura Serializada:** Solo `Local AGY` actualiza `prompt.txt`.
