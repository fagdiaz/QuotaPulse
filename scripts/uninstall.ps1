param(
    [switch]$PurgeData
)

$ErrorActionPreference = "Stop"
$installDir = Join-Path $env:LOCALAPPDATA "QuotaPulse\bin"
$targetAppExe = Join-Path $installDir "QuotaPulse.exe"

if (Test-Path $targetAppExe) {
    $prevPref = $ErrorActionPreference
    $ErrorActionPreference = "Continue"
    try {
        & $targetAppExe service stop | Out-Null
        & $targetAppExe autostart disable | Out-Null
    } catch {}
    $ErrorActionPreference = $prevPref
    Start-Sleep -Milliseconds 700
}

try {
    if (Get-ScheduledTask -TaskName "QuotaPulseService" -ErrorAction SilentlyContinue) {
        Unregister-ScheduledTask -TaskName "QuotaPulseService" -Confirm:$false -ErrorAction SilentlyContinue
    }
} catch {}

foreach ($procName in @("QuotaPulse.Service", "QuotaPulse", "AgyPulse")) {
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
    Write-Host "QuotaPulse (servicio + app visual + datos) desinstalado por completo."
} else {
    Write-Host "QuotaPulse desinstalado limpiamente (tarea programada, autostart, acceso directo y binarios removidos; datos conservados en %LOCALAPPDATA%\QuotaPulse)."
}
