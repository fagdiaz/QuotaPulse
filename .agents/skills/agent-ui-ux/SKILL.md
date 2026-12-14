---
name: "agent-ui-ux"
description: "Windows Desktop Dark-Mode UX, Tray HUD, and High-DPI ergonomics skill for AgyPulse. Ensures crisp native WinForms dark theme, WCAG AA contrast, zero GDI handle leaks, and strict Full-Screen Focus Integrity."
compatibility: "Used for Spec 003 and Spec 004 UI design and review."
metadata:
  author: "AgyPulse Architecture"
  source: ".agents/skills/agent-ui-ux/SKILL.md"
---

# Agent Windows Desktop UI/UX Skill (AgyPulse)

Rige la calidad visual y ergonómica del ícono de bandeja y de `ControlCenterForm` en `.NET 8` WinForms.

## Estándares de Interfaz

1. **Modo Oscuro Nativo de Alta Legibilidad:** Superficie base `#0F172A` / `#1E293B`, bordes sutiles `#334155`, texto primario `#F8FAFC`, acentos semánticos WCAG AA (`#10B981` Escudo Activo / Ventana Dulce, `#3B82F6` Esperando Reset, `#F59E0B` Pausado Preventivo, `#EF4444` Bloqueo por Créditos Pagos / Disyuntor).
2. **Escalado High-DPI (`PerMonitorV2`):** Configurar `ApplicationHighDpiMode.PerMonitorV2`, layouts elásticos (`TableLayoutPanel` / `FlowLayoutPanel`) sin coordenadas fijas que se recorten al `125 %` o `150 %` de escala en Windows 11.
3. **Integridad de Foco (Constitución §IV):** La ventana solo se abre ante acción explícita del usuario (`clic` en bandeja o `AgyPulse.exe ui`). Nunca usar `TopMost = true` permanente ni interrumpir aplicaciones full-screen.
4. **Huella Cero en Bandeja:** Liberar `ControlCenterForm` al cerrarla (`FormClosing` cierra y libera la ventana mientras `ResidentApplicationContext` sigue corriendo en segundo plano con `< 60 MB` RAM).
