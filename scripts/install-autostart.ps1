param(
    [switch]$StartNow
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$sourceExe = Join-Path $repoRoot "publish\win-x64\AgyPulse.exe"

if (-not (Test-Path $sourceExe)) {
    Write-Host "No existe binario publicado; ejecutando publish.ps1..."
    & (Join-Path $PSScriptRoot "publish.ps1")
}

$installDir = Join-Path $env:LOCALAPPDATA "AgyPulse\bin"
$targetExe = Join-Path $installDir "AgyPulse.exe"

# Detener limpiamente cualquier residente previo por IPC sin abortar ante stderr transitorio
if (Test-Path $targetExe) {
    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        & $targetExe shutdown | Out-Null
    } catch {}
    $ErrorActionPreference = $prevPref
    Start-Sleep -Milliseconds 700
}

$running = @(Get-Process -Name "AgyPulse" -ErrorAction SilentlyContinue)
if ($running.Count -gt 0) {
    $running | ForEach-Object { try { $_.CloseMainWindow() | Out-Null } catch {} }
    Start-Sleep -Milliseconds 500
    $stillRunning = @(Get-Process -Name "AgyPulse" -ErrorAction SilentlyContinue)
    if ($stillRunning.Count -gt 0) {
        $stillRunning | Stop-Process -Force -ErrorAction SilentlyContinue
        $stillRunning | Wait-Process -Timeout 3 -ErrorAction SilentlyContinue
    }
}

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -Path $sourceExe -Destination $targetExe -Force

# Registrar autostart reversible en HKCU\...\Run verificando código de salida
& $targetExe autostart enable | Out-String | Write-Host
if ($LASTEXITCODE -ne 0) {
    throw "Fallo al registrar autostart (exit code $LASTEXITCODE)."
}

# Crear acceso directo en Menú Inicio del usuario actual (sin UAC)
$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$shortcutPath = Join-Path $startMenuDir "AgyPulse.lnk"
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $targetExe
$shortcut.WorkingDirectory = $installDir
$shortcut.Description = "AgyPulse — Monitor de Cuota 5h y Centro de Control Antigravity"
$shortcut.Save()
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shortcut) | Out-Null
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) | Out-Null

Write-Host "Instalado en ruta estable: $targetExe"
Write-Host "Acceso directo creado: $shortcutPath"

if ($StartNow) {
    Start-Process -FilePath $targetExe -ArgumentList "--resident"
    Write-Host "Residente AgyPulse iniciado en bandeja del sistema."
}
