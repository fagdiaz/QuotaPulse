# Runbook de Desarrollo y Verificación — QuotaPulse

**Ámbito:** Comandos deterministas de compilación, pruebas, diagnóstico oficial de `agy` / `codex` y protocolo de evidencia para cierre de specs.

---

## 1. Regla de Oro para Pruebas Automatizadas (Cero Quema de Cuota Real)

- **Ningún test automatizado (`dotnet test`) puede invocar `agy.exe --print` ni `codex exec` reales, ni escribir en `%USERPROFILE%\.gemini` o `%USERPROFILE%\.codex`.**
- Toda prueba unitaria o de integración local usa implementaciones falsas/sintéticas de `IAgyCliRunner` / `ICodexCliRunner` y directorios temporales bajo `%TEMP%\QuotaPulse.Tests.<Guid>` que se eliminan en `Dispose()`.
- Las consultas `agy.exe usage --json` y `codex app-server --stdio` (`account/read`, `account/rateLimits/read`) en terminal de desarrollo son de **solo lectura y consumen `0` tokens**, por lo que están permitidas para diagnóstico real de estado.

---

## 2. Comandos Base de Validación

Ejecutar desde la raíz del repositorio (`F:\08 - Desarrollo\QuotaPulse`):

```powershell
# 1. Compilación Release estricta (TreatWarningsAsErrors=true)
dotnet build QuotaPulse.sln -c Release

# 2. Suite completa de pruebas herméticas xUnit (0 tokens consumidos)
dotnet test QuotaPulse.sln -c Release --no-build --logger "console;verbosity=normal"

# 3. Higiene de formato y espacios en Git
git diff --check

# 4. Compuerta integral de cierre de spec
Set-ExecutionPolicy -Scope Process -ExecutionPolicy Bypass -Force
& ".agents/skills/speckit-stabilize/scripts/preflight_stabilize.ps1" -RunTests $true -Certify
```

---

## 3. Diagnóstico Oficial de Proveedores en la Estación Local (`0` Tokens)

```powershell
# Estado consolidado (Antigravity + Codex + Planes + Escudos, 0 tokens)
& "$env:LOCALAPPDATA\QuotaPulse\bin\QuotaPulse.exe" status

# Estado de cuota de Antigravity en texto y JSON
agy usage
agy usage --json

# Inspección de conversaciones guardadas en disco por agy CLI
agy conversations list --limit 20 --sort age

# Verificación en solo lectura de los flags de créditos pagos (deben ser False para habilitar pulsos)
$ideCfg = Get-Content "$env:USERPROFILE\.gemini\config\config.json" -Raw | ConvertFrom-Json
[pscustomobject]@{
    IdeUseAiCredits = [bool]$ideCfg.userSettings.useAiCredits
    CliSettingsPath = "$env:USERPROFILE\.gemini\antigravity-cli\settings.json"
}
```

---

## 4. Seguridad de Procesos Residentes Durante el Desarrollo

- Al probar `QuotaPulse.exe --resident` en runtime (`[V]`):
  1. Verificar antes si ya existe una instancia activa (`Get-Process QuotaPulse -ErrorAction SilentlyContinue | Select-Object Id, StartTime, Path`).
  2. Distinguir claramente entre el binario compilado en `src/QuotaPulse.App/bin/Release/...`, el binario publicado en `publish/win-x64/`, la instalación estable en `%LOCALAPPDATA%\QuotaPulse\bin\QuotaPulse.exe` y el proceso residente realmente en ejecución.
  3. Detener procesos de prueba únicamente validando `Id` + `StartTime` o mediante el comando IPC limpio (`QuotaPulse.exe shutdown`), documentando la limpieza en la evidencia de la spec.

---

## 5. Campos Obligatorios de Evidencia por Spec (`Constitución §V y §VI`)

Cada cierre de spec debe registrar en su carpeta `specs/<NNN>-.../evidence.md` (y resumir en `docs/audit/DEVELOPMENT_LOG.md`):
- **Commit SHA base / árbol de trabajo** (`git rev-parse HEAD`, `git status --short`).
- **Entorno**: SDK `.NET` (`dotnet --version`), OS Windows, estado de candados de facturación (sin exponer secretos).
- **Comandos exactos ejecutados** y conteo real `Descubiertos / Aprobados / Fallidos / Omitidos` (`0` fallidos, `0` omitidos para certificar).
- **Evidencia de limpieza** de procesos temporales, pipes o claves de registro sintéticas.
- **Lo no ejecutado y su motivo exacto** (nunca presentar `[I]` como `[V]`).
