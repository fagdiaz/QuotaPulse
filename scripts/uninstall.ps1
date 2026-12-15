param(
    [switch]$PurgeData
)

$ErrorActionPreference = "Stop"
$installDir = Join-Path $env:LOCALAPPDATA "QuotaPulse\bin"
$targetExe = Join-Path $installDir "QuotaPulse.exe"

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

foreach ($procName in @("QuotaPulse", "AgyPulse")) {
    $stillRunning = @(Get-Process -Name $procName -ErrorAction SilentlyContinue)
    if ($stillRunning.Count -gt 0) {
        $stillRunning | Stop-Process -Force -ErrorAction SilentlyContinue
        $stillRunning | Wait-Process -Timeout 3 -ErrorAction SilentlyContinue
    }
}

$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
foreach ($valName in @("QuotaPulse", "AgyPulse")) {
    if (Get-ItemProperty -Path $runKey -Name $valName -ErrorAction SilentlyContinue) {
        Remove-ItemProperty -Path $runKey -Name $valName -Force
    }
}

foreach ($lnk in @("QuotaPulse.lnk", "AgyPulse.lnk")) {
    $shortcutPath = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\$lnk"
    if (Test-Path $shortcutPath) {
        Remove-Item -Path $shortcutPath -Force
    }
}

if (Test-Path $installDir) {
    Remove-Item -Path $installDir -Recurse -Force
}

if ($PurgeData) {
    $dataDir = Join-Path $env:LOCALAPPDATA "QuotaPulse"
    if (Test-Path $dataDir) {
        Remove-Item -Path $dataDir -Recurse -Force
    }
    Write-Host "QuotaPulse desinstalado por completo (incluyendo datos/logs locales)."
} else {
    Write-Host "QuotaPulse desinstalado limpiamente (autostart, acceso directo y binarios removidos; datos conservados en %LOCALAPPDATA%\QuotaPulse)."
}
