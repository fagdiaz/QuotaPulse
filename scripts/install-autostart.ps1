param(
    [switch]$StartNow
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$sourceExe = Join-Path $repoRoot "publish\win-x64\QuotaPulse.exe"

if (-not (Test-Path $sourceExe)) {
    Write-Host "No existe binario publicado; ejecutando publish.ps1..."
    & (Join-Path $PSScriptRoot "publish.ps1")
}

# Detener limpiamente residente previo (QuotaPulse o AgyPulse heredado) antes de reemplazar binario
$installDir = Join-Path $env:LOCALAPPDATA "QuotaPulse\bin"
$targetExe = Join-Path $installDir "QuotaPulse.exe"
$legacyExe = Join-Path $env:LOCALAPPDATA "AgyPulse\bin\AgyPulse.exe"
foreach ($existingExe in @($targetExe, $legacyExe)) {
    if (Test-Path $existingExe) {
        $prevPref = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        try {
            & $existingExe shutdown | Out-Null
            if ($existingExe -eq $legacyExe) { & $existingExe autostart disable | Out-Null }
        } catch {}
        $ErrorActionPreference = $prevPref
        Start-Sleep -Milliseconds 600
    }
}
foreach ($procName in @("AgyPulse", "QuotaPulse")) {
    $running = @(Get-Process -Name $procName -ErrorAction SilentlyContinue)
    if ($running.Count -gt 0) {
        $running | ForEach-Object { try { $_.CloseMainWindow() | Out-Null } catch {} }
        Start-Sleep -Milliseconds 500
        $stillRunning = @(Get-Process -Name $procName -ErrorAction SilentlyContinue)
        if ($stillRunning.Count -gt 0) {
            $stillRunning | Stop-Process -Force -ErrorAction SilentlyContinue
            $stillRunning | Wait-Process -Timeout 3 -ErrorAction SilentlyContinue
        }
    }
}

$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (Get-ItemProperty -Path $runKey -Name "AgyPulse" -ErrorAction SilentlyContinue) {
    Remove-ItemProperty -Path $runKey -Name "AgyPulse" -Force
}

$startMenuDir = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs"
$legacyShortcut = Join-Path $startMenuDir "AgyPulse.lnk"
if (Test-Path $legacyShortcut) {
    Remove-Item -Path $legacyShortcut -Force
}
$legacyBinDir = Join-Path $env:LOCALAPPDATA "AgyPulse\bin"
if (Test-Path $legacyBinDir) {
    Remove-Item -Path $legacyBinDir -Recurse -Force -ErrorAction SilentlyContinue
}

$installDir = Join-Path $env:LOCALAPPDATA "QuotaPulse\bin"
$targetExe = Join-Path $installDir "QuotaPulse.exe"

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -Path $sourceExe -Destination $targetExe -Force

# Registrar autostart reversible en HKCU\...\Run verificando código de salida
& $targetExe autostart enable | Out-String | Write-Host
if ($LASTEXITCODE -ne 0) {
    throw "Fallo al registrar autostart (exit code $LASTEXITCODE)."
}

# Crear acceso directo en Menú Inicio del usuario actual (sin UAC)
$shortcutPath = Join-Path $startMenuDir "QuotaPulse.lnk"
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $targetExe
$shortcut.IconLocation = "$targetExe,0"
$shortcut.WorkingDirectory = $installDir
$shortcut.Description = "QuotaPulse — Monitor Multi-Proveedor de Cuotas 5h/Semanal (Antigravity + Codex)"
$shortcut.Save()
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shortcut) | Out-Null
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) | Out-Null

Write-Host "Instalado en ruta estable: $targetExe"
Write-Host "Acceso directo creado: $shortcutPath"

if ($StartNow) {
    Start-Process -FilePath $targetExe -ArgumentList "--resident"
    Write-Host "Residente QuotaPulse iniciado en bandeja del sistema."
}
