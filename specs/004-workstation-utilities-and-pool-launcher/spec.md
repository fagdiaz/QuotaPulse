# Spec 004: Workstation Utilities — 3-Pool CLI Dispatcher, Conversations Hygiene & Spec Kit Monitor

**Feature Directory:** `specs/004-workstation-utilities-and-pool-launcher`
**Status:** Active (`Single-Spec §VI`)
**Risk Classification:** `MEDIUM` (Read-only workspace scanning, `agy conversations` wrapper with explicit confirmation, CLI command builder)
**Canonical References:** `FR-17`, `FR-18`, Constitution `v1.0.0` §III, §VII, §VIII.

## Objective
Add two high-value utility tabs to `ControlCenterForm`:
1. **Tab 3 — Despachador Multi-Agente 3-Pools:** Live quota-aware routing recommendation across Pool B (Gemini 4), Pool C (Claude Opus/Sonnet 5.5), and Pool A (Codex) with copy-ready PowerShell 5.1 CLI commands (always including `--settings "{\"useG1Credits\":false}"`), Handoff `GOB-YYYYMMDD-NN` templates, and 1-click PowerShell launch in selected workspace.
2. **Tab 4 — Higiene de Conversaciones & Workspaces Spec Kit:** Wrapper for `agy conversations list`, `compact`, and `clean --keep-recent N` (mandatory `--dry-run` preview or explicit confirmation), plus fast `.specify/feature.json` + `.git/HEAD` + `prompt.txt` scanner across configured development roots (`F:\08 - Desarrollo`, `F:\React`).
