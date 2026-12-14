---
name: "speckit-stabilize"
description: "Mandatory 7-gate QA audit, Release .NET 8 build & hermetic xUnit verification, zero paid-credit hardlock audit, secret scan, documentary normalization, transient cleanup, and release closeout gate for AgyPulse specs."
compatibility: "Requires AgyPulse Spec Kit layout and Windows PowerShell 5.1."
metadata:
  author: "AgyPulse Architecture"
  source: ".agents/skills/speckit-stabilize/SKILL.md"
---

# Speckit Stabilize & Closeout Gate — AgyPulse

Ejecuta la verificación integral de cierre antes de presentar cualquier spec como lista para commit.

## Las 7 Compuertas Obligatorias (`preflight_stabilize.ps1`)

1. **`Gate 1 — git-diff-check`**: Cero errores de whitespace o conflictos de marcadores en Git.
2. **`Gate 2 — secret-and-credential-scan`**: Cero archivos `.env`, `*oauth_creds*`, `*.pfx` o tokens expuestos en el árbol versionado.
3. **`Gate 3 — paid-credits-hardlock-audit`**: Si existe código productivo que invoca `--print` en `src/`, verifica que esté presente el bloqueo explícito `useG1Credits` (`false`) y que `tests/` no invoque `agy.exe` real sin doble sintético.
4. **`Gate 4 — dotnet-release-build`**: `dotnet build AgyPulse.sln -c Release` con `0` errores y `0` warnings (`TreatWarningsAsErrors=true`).
5. **`Gate 5 — xunit-hermetic-suite`**: `dotnet test AgyPulse.sln -c Release --no-build` con `0` fallos y `0` omitidos sin justificación documentada.
6. **`Gate 6 — canonical-docs-presence`**: Verifica presencia e integridad de `constitution.md`, `AGENTS.md`, `ROADMAP.md`, `DEVELOPMENT_LOG.md` y `DOCUMENTATION_STATUS.md`.
7. **`Gate 7 — speckit-dod-compliance`**: Verifica que la spec activa en `.specify/feature.json` no tenga tareas `[ ]` abiertas sin bloqueo explícito `[B]`.

## Ejecución

```powershell
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& ".agents/skills/speckit-stabilize/scripts/preflight_stabilize.ps1" -RunTests $true -Certify
& ".agents/skills/speckit-stabilize/scripts/cleanup_transients.ps1"
```

Si **todas** las compuertas devuelven `PASS`:
1. Actualizar `docs/project_docs/ROADMAP.md` y `specs/<active>/evidence.md`.
2. Insertar la minuta obligatoria en la parte superior de `docs/audit/DEVELOPMENT_LOG.md` (sin editar entradas previas).
3. Sincronizar `prompt.txt` y presentar el resumen al usuario **sin ejecutar `git commit` ni `git push` automáticamente**.
