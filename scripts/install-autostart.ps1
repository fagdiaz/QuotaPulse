param(
    [switch]$StartNow
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$sourceServiceExe = Join-Path $repoRoot "publish\win-x64\QuotaPulse.Service.exe"
$sourceAppExe = Join-Path $repoRoot "publish\win-x64\QuotaPulse.exe"

if (-not (Test-Path $sourceServiceExe) -or -not (Test-Path $sourceAppExe)) {
    Write-Host "Faltan binarios publicados; ejecutando publish.ps1..."
    & (Join-Path $PSScriptRoot "publish.ps1")
}

# Detener limpiamente servicio/app previos antes de reemplazar binarios
$installDir = Join-Path $env:LOCALAPPDATA "QuotaPulse\bin"
$targetServiceExe = Join-Path $installDir "QuotaPulse.Service.exe"
$targetAppExe = Join-Path $installDir "QuotaPulse.exe"
$legacyExe = Join-Path $env:LOCALAPPDATA "AgyPulse\bin\AgyPulse.exe"

foreach ($existingCli in @($targetAppExe, $legacyExe)) {
    if (Test-Path $existingCli) {
        $prevPref = $ErrorActionPreference
        $ErrorActionPreference = "Continue"
        try {
            if ($existingCli -eq $targetAppExe) {
                & $existingCli service stop | Out-Null
            } else {
                & $existingCli shutdown | Out-Null
                & $existingCli autostart disable | Out-Null
            }
        } catch {}
        $ErrorActionPreference = $prevPref
        Start-Sleep -Milliseconds 800
    }
}

$currentSessionId = (Get-Process -Id $PID).SessionId
foreach ($procName in @("AgyPulse", "QuotaPulse.Service", "QuotaPulse")) {
    $running = @(Get-Process -Name $procName -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $currentSessionId })
    if ($running.Count -gt 0) {
        $running | ForEach-Object { try { $_.CloseMainWindow() | Out-Null } catch {} }
        Start-Sleep -Milliseconds 600
        $stillRunning = @(Get-Process -Name $procName -ErrorAction SilentlyContinue | Where-Object { $_.SessionId -eq $currentSessionId })
        if ($stillRunning.Count -gt 0) {
            $stillRunning | Stop-Process -Force -ErrorAction SilentlyContinue
            $stillRunning | Wait-Process -Timeout 5 -ErrorAction SilentlyContinue
            Start-Sleep -Milliseconds 400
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

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -Path $sourceServiceExe -Destination $targetServiceExe -Force
Copy-Item -Path $sourceAppExe -Destination $targetAppExe -Force

# Registrar autostart HKCU\...\Run apuntando al servicio headless (QuotaPulse.Service.exe)
& $targetAppExe autostart enable | Out-String | Write-Host
if ($LASTEXITCODE -ne 0) {
    throw "Fallo al registrar autostart HKCU (exit code $LASTEXITCODE)."
}

# Registrar Tarea Programada supervisada de sesión de usuario (ONLOGON + auto-reinicio ante fallo, sin límite de tiempo)
$taskName = "QuotaPulseService"
try {
    $action = New-ScheduledTaskAction -Execute $targetServiceExe -WorkingDirectory $installDir
    $trigger = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
    $settings = New-ScheduledTaskSettingsSet `
        -AllowStartIfOnBatteries `
        -DontStopIfGoingOnBatteries `
        -ExecutionTimeLimit ([TimeSpan]::Zero) `
        -RestartCount 3 `
        -RestartInterval (New-TimeSpan -Minutes 1) `
        -MultipleInstances IgnoreNew `
        -Hidden
    Register-ScheduledTask -TaskName $taskName -Action $action -Trigger $trigger -Settings $settings -Description "QuotaPulse Headless 5h Quota Keeper Service (Antigravity + Codex)" -Force | Out-Null
    Write-Host "Tarea programada supervisada registrada: $taskName (ONLOGON + auto-reinicio)"
} catch {
    Write-Warning "No se pudo registrar Tarea Programada ($($_.Exception.Message)); HKCU\...\Run queda activo como respaldo."
}

# Acceso directo en Menú Inicio apuntando a la app visual pura (QuotaPulse.exe)
$shortcutPath = Join-Path $startMenuDir "QuotaPulse.lnk"
$shell = New-Object -ComObject WScript.Shell
$shortcut = $shell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $targetAppExe
$shortcut.IconLocation = "$targetAppExe,0"
$shortcut.WorkingDirectory = $installDir
$shortcut.Description = "QuotaPulse — Centro de Control Visual (Servicio Independiente)"
$shortcut.Save()
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shortcut) | Out-Null
[System.Runtime.InteropServices.Marshal]::ReleaseComObject($shell) | Out-Null

Write-Host "Servicio instalado: $targetServiceExe"
Write-Host "App visual instalada: $targetAppExe"
Write-Host "Acceso directo creado: $shortcutPath"

if ($StartNow) {
    Start-Process -FilePath $targetServiceExe -WorkingDirectory $installDir -WindowStyle Hidden
    Start-Sleep -Milliseconds 1200
    & $targetAppExe service status | Out-String | Write-Host
}
