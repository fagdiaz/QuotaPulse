$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..\..")).Path

foreach ($rel in @("scratch", ".tmp", "TestResults")) {
    $target = Join-Path $repoRoot $rel
    if (Test-Path $target) {
        Remove-Item -Path $target -Recurse -Force -ErrorAction SilentlyContinue
    }
}
Write-Host "Transient directories cleaned safely."
