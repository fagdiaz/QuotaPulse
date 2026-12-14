---
name: "agent-debugger"
description: "Forensic runtime & Windows desktop diagnostic skill for AgyPulse. Troubleshoots Named Pipe IPC deadlocks, timer/sleep drift, agy.exe subprocess timeouts/exit codes, WinForms thread affinity, and rotated JSONL ledger traces."
compatibility: "Used across Pool B (Gemini 4 Neon/Carbon High), Pool C (Claude Sonnet 5.5 High), or Pool A (6.2 Sol High)."
metadata:
  author: "AgyPulse Architecture"
  source: ".agents/skills/agent-debugger/SKILL.md"
---

# Agent Forensic Debugger Skill (AgyPulse)

Guía el diagnóstico estructurado basado en evidencia (Constitución §V): nunca adivinar causas sin aislar el evento temporal y cuantitativo.

## Protocolo de Diagnóstico

1. **Subprocesos `agy.exe`:** Verificar redirección asíncrona simultánea de `StandardOutput` y `StandardError` (evitar deadlock de buffer de pipe OS), codificación UTF-8 sin BOM y terminación por timeout (`Kill(entireProcessTree: true)`).
2. **Afinidad de Hilo UI (WinForms):** Confirmar que ningún callback de `PeriodicTimer`, `SystemEvents.PowerModeChanged` o servidor Named Pipe muta controles WinForms o `NotifyIcon` fuera del `SynchronizationContext` del hilo STA.
3. **Fugas de Recursos Windows:** Auditar liberación explícita (`DestroyIcon` / `Dispose`) al regenerar íconos dinámicos de bandeja y desuscripción de `SystemEvents` al cerrar la aplicación (evitando retención estática en GC).
