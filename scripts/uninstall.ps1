param(
    [switch]$PurgeData
)

$ErrorActionPreference = "Stop"
$installDir = Join-Path $env:LOCALAPPDATA "AgyPulse\bin"
$targetExe = Join-Path $installDir "AgyPulse.exe"

if (Test-Path $targetExe) {
    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        & $targetExe shutdown | Out-Null
        & $targetExe autostart disable | Out-Null
    } catch {}
    $ErrorActionPreference = $prevPref
    Start-Sleep -Milliseconds 700
}

$stillRunning = @(Get-Process -Name "AgyPulse" -ErrorAction SilentlyContinue)
if ($stillRunning.Count -gt 0) {
    $stillRunning | Stop-Process -Force -ErrorAction SilentlyContinue
    $stillRunning | Wait-Process -Timeout 3 -ErrorAction SilentlyContinue
}

# Limpieza garantizada de HKCU Run por si el ejecutable ya había sido borrado
$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
if (Get-ItemProperty -Path $runKey -Name "AgyPulse" -ErrorAction SilentlyContinue) {
    Remove-ItemProperty -Path $runKey -Name "AgyPulse" -Force
}

$shortcutPath = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\AgyPulse.lnk"
if (Test-Path $shortcutPath) {
    Remove-Item -Path $shortcutPath -Force
}

if (Test-Path $installDir) {
    Remove-Item -Path $installDir -Recurse -Force
}

if ($PurgeData) {
    $dataDir = Join-Path $env:LOCALAPPDATA "AgyPulse"
    if (Test-Path $dataDir) {
        Remove-Item -Path $dataDir -Recurse -Force
    }
    Write-Host "AgyPulse desinstalado por completo (incluyendo datos/logs locales)."
} else {
    Write-Host "AgyPulse desinstalado limpiamente (autostart, acceso directo y binarios removidos; datos conservados en %LOCALAPPDATA%\AgyPulse)."
}
