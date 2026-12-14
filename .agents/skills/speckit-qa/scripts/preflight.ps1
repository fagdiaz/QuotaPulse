param(
    [switch]$RunBuilds
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..\..")).Path
Set-Location $repoRoot

$featureFile = Join-Path $repoRoot ".specify\feature.json"
$activeFeature = $null
if (Test-Path $featureFile) {
    $activeFeature = (Get-Content $featureFile -Raw | ConvertFrom-Json).feature_directory
}

$featurePath = if ($activeFeature) { Join-Path $repoRoot $activeFeature } else { $null }
$artifacts = [ordered]@{
    ActiveFeature = $activeFeature
    FeatureDirExists = [bool]($featurePath -and (Test-Path $featurePath))
    SpecExists = [bool]($featurePath -and (Test-Path (Join-Path $featurePath "spec.md")))
    PlanExists = [bool]($featurePath -and (Test-Path (Join-Path $featurePath "plan.md")))
    TasksExists = [bool]($featurePath -and (Test-Path (Join-Path $featurePath "tasks.md")))
    GitDiffCheck = "SKIPPED"
    BuildStatus = "SKIPPED"
}

git diff --check 2>&1 | Out-Null
$artifacts.GitDiffCheck = if ($LASTEXITCODE -eq 0) { "PASS" } else { "FAIL" }

$sln = Join-Path $repoRoot "AgyPulse.sln"
if ($RunBuilds -and (Test-Path $sln)) {
    dotnet build $sln -c Release --nologo | Out-Null
    $artifacts.BuildStatus = if ($LASTEXITCODE -eq 0) { "PASS" } else { "FAIL" }
} elseif ($RunBuilds) {
    $artifacts.BuildStatus = "NO_SLN_YET"
}

$artifacts | ConvertTo-Json -Depth 4
