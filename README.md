# QuotaPulse

**Compañero Residente Multi-Proveedor de Cuota de 5 Horas, Escudo Cero Créditos Pagos y Centro de Control 3-Pools para Google Antigravity (`agy`) y OpenAI Codex CLI (`codex` / ChatGPT Plus) en Windows.**

---

## Qué Resuelve

1. **Reloj Móvil de 5 Horas Siempre Activo (Antigravity + Codex):** Tanto en Antigravity (`Gemini 4` y `Claude / 3P`) como en OpenAI Codex (`ChatGPT Plus`), la ventana móvil de 5 horas solo comienza a descontar cuando hay actividad. `QuotaPulse` consulta ambos proveedores con **`0` tokens** (`agy usage --json` y `codex app-server --stdio` JSON-RPC), detecta qué suscripción está vigente (**`Antigravity Pro`**, **`ChatGPT Plus`**, etc.) y envía un único micro-pulso ultraligero cuando una ventana está al `100 %` en reposo:
   - **Antigravity:** `gemini-4-hydrogen-low` (`<= 0.5 %` techo duro) + purga inmediata de la conversación sintética (`agy conversations clean -y <id>`).
   - **Codex:** `codex exec --ephemeral` (`<= 2 %` techo duro por defecto, máximo `5 %`) sin persistir sesiones en disco.
2. **Escudo Fail-Closed Contra Créditos Pagos (Triple Candado AGY + Cuádruple Candado Codex):**
   - **Antigravity:** Aborta ante `useAiCredits`, `useG1Credits`, variables de entorno de API Key (`GEMINI_API_KEY`, `GOOGLE_API_KEY`, `GOOGLE_GENAI_USE_VERTEXAI`, `ANTHROPIC_API_KEY`), suscripción inactiva o piso semanal (`15 %`), inyectando siempre `--settings "{\"useG1Credits\":false}"`.
   - **Codex:** Exige `auth_mode == "chatgpt"` (sin `OPENAI_API_KEY` ni `CODEX_API_KEY`), plan pago elegible (`plus`, `pro`, `team`, `business`, `enterprise`, `edu`), `ordinaryUsageAllowed == true` y bloquea cualquier uso de créditos pagos o gasto excedente.
3. **Centro de Control y Utilidades Bajo Demanda (`QuotaPulse.exe`):**
   - **Bandeja del Sistema con Ícono Tri-Arco + Tablero 3-Pools:** Porcentaje, cuenta regresiva local exacta y badges de plan activo para **Pool B (`Gemini 4`)**, **Pool C (`Claude / 3P`)** y **Pool A (`Codex`)**, con detector de **"⚡ Ventana Dulce de Sprint"**.
   - **Inspector de Escudos de Facturación y Ledger JSONL:** Estado en vivo de los candados AGY y Codex e historial auditado en `%LOCALAPPDATA%\QuotaPulse\logs\pulse-ledger.jsonl`.
   - **Despachador CLI Multi-Agente 3-Pools:** Recomendación en tiempo real según cuota disponible y lanzamiento en 1 clic de comandos CLI (`agy` / `codex`).
   - **Higiene de Conversaciones y Monitor Spec Kit:** Gestión visual de `agy conversations list/compact/clean` y monitoreo de specs activas en `F:\08 - Desarrollo`.

---

## Instalación y Compilación Rápida (Windows)

```powershell
# Compilar y ejecutar pruebas herméticas (0 tokens reales)
dotnet build QuotaPulse.sln -c Release
dotnet test QuotaPulse.sln -c Release --no-build

# Publicar ejecutable autocontenido e instalar inicio automático + Menú Inicio
.\scripts\publish.ps1
.\scripts\install-autostart.ps1
```

---

## Navegación Rápida del Repositorio

- **Constitución (`v1.1.0`):** [`.specify/memory/constitution.md`](.specify/memory/constitution.md)
- **Instrucciones Operativas para Agentes:** [`AGENTS.md`](AGENTS.md)
- **Guía de Flujo Spec Kit:** [`GUIA_SPECKIT.md`](GUIA_SPECKIT.md)
- **Marco Multi-Agente y Órdenes CLI 3-Pools:** [`docs/project_docs/MULTI_AGENT_FRAMEWORK.md`](docs/project_docs/MULTI_AGENT_FRAMEWORK.md)
- **Alcance y Requisitos (`FR` / `NFR`):** [`docs/project_docs/scope-and-requirements.md`](docs/project_docs/scope-and-requirements.md)
- **Arquitectura y Diseño `.NET 8`:** [`docs/project_docs/architecture-and-design.md`](docs/project_docs/architecture-and-design.md)
- **Roadmap Oficial (`Specs 001..008`):** [`docs/project_docs/ROADMAP.md`](docs/project_docs/ROADMAP.md)
- **Runbook de Compilación y Verificación:** [`docs/audit/RUNBOOK_DEV.md`](docs/audit/RUNBOOK_DEV.md)
- **Bitácora Histórica de Desarrollo:** [`docs/audit/DEVELOPMENT_LOG.md`](docs/audit/DEVELOPMENT_LOG.md)
