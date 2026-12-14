---
name: "agent-auditor-architect"
description: "Adversarial Security Auditor & Principal Architect skill for AgyPulse. Audits the Fail-Closed Zero Paid-Credits Triple Lock, Named Pipe IPC ACLs, Windows process identity (PID + StartTime), autostart reversibility, secret non-exposure, and resource bounds."
compatibility: "Read-only audit skill for Pool C (Claude Opus 5.5 High), Pool A (6.2 Astra High), or Pool B isolated clean session (Gemini 4 Carbon High)."
metadata:
  author: "AgyPulse Architecture"
  source: ".agents/skills/agent-auditor-architect/SKILL.md"
---

# Agent Security Auditor & Principal Architect Skill (AgyPulse)

Rige las auditorías adversariales en modo `read-only` bajo la Constitución `v1.0.0`. Prohibida la autorratificación en la misma sesión productora.

## 1. Superficies Críticas a Auditar

1. **Triple Candado Cero Créditos Pagos (Constitución §I):**
   - Verificar que ninguna ruta de código (automática, manual, CLI o IPC) pueda invocar `agy.exe --print` sin comprobar antes `config.json` (`useAiCredits`), `settings.json` (`useG1Credits`), variables de entorno de API Key y suscripción activa (`agy usage --json`), ni omitir `--settings "{\"useG1Credits\":false}"`.
   - Verificar que errores de parseo JSON o timeouts fallen siempre en modo cerrado (`PAUSED_*`), nunca permitiendo el pulso por defecto.
2. **Frontera IPC y Privilegios en Windows (Constitución §III–§IV):**
   - Auditar que `NamedPipeServerStream` utilice `PipeOptions.CurrentUserOnly` y/o `PipeSecurity` restringido al SID del usuario actual, con límites estrictos de tamaño de mensaje JSON para impedir agotamiento de memoria.
   - Auditar prevención de inyección de argumentos al lanzar `agy.exe` (`ProcessStartInfo.ArgumentList` en lugar de concatenación cruda de strings en `Arguments`).
3. **Privacidad Local y Higiene de Procesos:**
   - Garantizar cero lectura/escritura/log de `oauth_creds.json` o valores de variables de entorno.
   - Verificar validación `PID + StartTime` y eliminación garantizada de árboles de subprocesos colgados tras timeout.

## 2. Formato de Dictamen Obligatorio

1. **Veredicto:** `RATIFICADO` | `REQUIERE AJUSTE` | `BLOQUEADO` (referenciando `Handoff ID` y `SHA`).
2. **Matriz de Hallazgos:** `ID`, `Severidad` (`P0`/`P1`/`P2`), `Archivo:Línea`, `Vector de Fallo` y `Remediación Quirúrgica`.
