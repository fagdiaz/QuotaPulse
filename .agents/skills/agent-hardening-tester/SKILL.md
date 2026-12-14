---
name: "agent-hardening-tester"
description: "Hardening, Concurrency & Hermetic xUnit Testing skill for AgyPulse. Designs synthetic edge-case tests for quota state transitions, UTC clock jumps, PowerModes.Resume wakeups, >0.5% delta circuit breakers, corrupted config files, IPC races, and handle/GDI disposal without burning real tokens."
compatibility: "Used in Pool C (Claude Sonnet 5.5 High/Medium), Pool A (6.2 Sol High/Medium), or Pool B isolated session (Gemini 4 Neon/Carbon High)."
metadata:
  author: "AgyPulse Architecture"
  source: ".agents/skills/agent-hardening-tester/SKILL.md"
---

# Agent Hardening & Testing Skill (AgyPulse)

Diseña pruebas extremas, deterministas y 100 % herméticas en xUnit para `tests/AgyPulse.Tests`.

## 1. Casos de Borde Obligatorios

1. **Invariante Cero-Cuota en Tests:** Todo test debe inyectar `FakeAgyCliRunner` y reloj virtual `TimeProvider` / `IClock`, operando sobre carpetas `%TEMP%` efímeras.
2. **Escudo de Facturación y Cuotas:**
   - `useAiCredits = true`, `useG1Credits = true`, JSON malformado, archivo inexistente, variable `GEMINI_API_KEY` presente.
   - `gemini-5h` ya corriendo (`remaining_fraction = 0.97`, `reset_time > UtcNow`) -> `0` pulsos emitidos.
   - `gemini-weekly <= 0.15` -> pausa automática por piso semanal.
   - Consumo anómalo `delta = 0.006` (`0.6 % > 0.5 %`) -> disparo inmediato del disyuntor `CircuitBreakerTripped`.
3. **Energía, Concurrencia y Limpieza:**
   - Salto de reloj por suspensión/hibernación (`PowerModes.Resume` con `reset_time` ya vencido en el pasado).
   - Fallo transitorio de `agy conversations clean -y <id>` -> persistencia en cola acotada de huérfanos y barrido exitoso en el siguiente ciclo.
   - Ráfaga de clientes simultáneos sobre Named Pipe IPC y cancelación limpia con `CancellationToken`.
