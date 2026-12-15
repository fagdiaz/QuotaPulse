param(
    [bool]$RunTests = $true,
    [switch]$Certify
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..\..")).Path
Set-Location $repoRoot

$gates = [ordered]@{}
$failed = $false

# Gate 1: git diff --check
$prevPref = $ErrorActionPreference
$ErrorActionPreference = "Continue"
git diff --check 2>&1 | Out-Null
$diffExit = $LASTEXITCODE
$ErrorActionPreference = $prevPref
$gates["Gate1_GitDiffCheck"] = if ($diffExit -eq 0) { "PASS" } else { $failed = $true; "FAIL" }

# Gate 2: Secret & credential file scan
$forbiddenFiles = Get-ChildItem -Path $repoRoot -Recurse -File -Force -ErrorAction SilentlyContinue |
    Where-Object {
        $_.FullName -notmatch "\\(\.git|bin|obj|scratch|\.tmp)(\\|$)" -and
        ($_.Name -match "^(\.env(\..+)?|.*oauth_creds.*|.*credentials.*\.json|.*\.(pfx|p12))$" -and $_.Name -ne ".env.example")
    }
$gates["Gate2_SecretFileScan"] = if (@($forbiddenFiles).Count -eq 0) { "PASS" } else { $failed = $true; "FAIL: $($forbiddenFiles.Name -join ', ')" }

# Gate 3: Paid-credits hardlock static guard on src/
$srcDir = Join-Path $repoRoot "src"
if (Test-Path $srcDir) {
    $csFiles = Get-ChildItem -Path $srcDir -Recurse -Filter "*.cs" -File -ErrorAction SilentlyContinue
    $printRefs = @($csFiles | Select-String -Pattern "--print" -SimpleMatch)
    $hardlockRefs = @($csFiles | Select-String -Pattern "useG1Credits" -SimpleMatch)
    $codexExecRefs = @($csFiles | Select-String -Pattern "codex" -SimpleMatch | Where-Object { $_.Line -match "exec" })
    $codexEphemeralRefs = @($csFiles | Select-String -Pattern "--ephemeral" -SimpleMatch)
    $codexApiKeyGuardRefs = @($csFiles | Select-String -Pattern "OPENAI_API_KEY" -SimpleMatch)
    if ($printRefs.Count -gt 0 -and $hardlockRefs.Count -eq 0) {
        $gates["Gate3_PaidCreditsHardlock"] = "FAIL: '--print' detected in src/ without 'useG1Credits' hardlock."
        $failed = $true
    } elseif ($codexExecRefs.Count -gt 0 -and ($codexEphemeralRefs.Count -eq 0 -or $codexApiKeyGuardRefs.Count -eq 0)) {
        $gates["Gate3_PaidCreditsHardlock"] = "FAIL: Codex exec detected without '--ephemeral' and 'OPENAI_API_KEY' guard."
        $failed = $true
    } else {
        $gates["Gate3_PaidCreditsHardlock"] = "PASS"
    }
} else {
    $gates["Gate3_PaidCreditsHardlock"] = "PASS (no src/ yet)"
}

# Gate 4 & Gate 5: .NET Release Build & Hermetic xUnit Suite
$sln = Join-Path $repoRoot "QuotaPulse.sln"
if (-not (Test-Path $sln)) { $sln = Join-Path $repoRoot "AgyPulse.sln" }
if (Test-Path $sln) {
    dotnet build $sln -c Release --nologo
    if ($LASTEXITCODE -eq 0) {
        $gates["Gate4_DotnetReleaseBuild"] = "PASS"
    } else {
        $gates["Gate4_DotnetReleaseBuild"] = "FAIL"
        $failed = $true
    }

    if ($RunTests -and $gates["Gate4_DotnetReleaseBuild"] -eq "PASS") {
        dotnet test $sln -c Release --no-build --nologo
        if ($LASTEXITCODE -eq 0) {
            $gates["Gate5_XunitHermeticSuite"] = "PASS"
        } else {
            $gates["Gate5_XunitHermeticSuite"] = "FAIL"
            $failed = $true
        }
    } else {
        $gates["Gate5_XunitHermeticSuite"] = if ($RunTests) { "BLOCKED_BY_BUILD" } else { "SKIPPED" }
    }
} else {
    $gates["Gate4_DotnetReleaseBuild"] = "PASS (bootstrap phase - no AgyPulse.sln yet)"
    $gates["Gate5_XunitHermeticSuite"] = "PASS (bootstrap phase - no AgyPulse.sln yet)"
}

# Gate 6: Canonical governance documents check
$requiredDocs = @(
    ".specify\memory\constitution.md",
    "AGENTS.md",
    "GUIA_SPECKIT.md",
    "docs\project_docs\ROADMAP.md",
    "docs\project_docs\MULTI_AGENT_FRAMEWORK.md",
    "docs\audit\DEVELOPMENT_LOG.md",
    "docs\audit\DOCUMENTATION_STATUS.md"
)
$missingDocs = @($requiredDocs | Where-Object { -not (Test-Path (Join-Path $repoRoot $_)) })
$gates["Gate6_CanonicalDocs"] = if ($missingDocs.Count -eq 0) { "PASS" } else { $failed = $true; "FAIL: Missing $($missingDocs -join ', ')" }

# Gate 7: Spec Kit DoD compliance on active feature (when tasks.md exists)
$featureJson = Join-Path $repoRoot ".specify\feature.json"
if (Test-Path $featureJson) {
    $featDir = (Get-Content $featureJson -Raw | ConvertFrom-Json).feature_directory
    $tasksFile = Join-Path $repoRoot (Join-Path $featDir "tasks.md")
    if ($Certify -and (Test-Path $tasksFile)) {
        $openUnblocked = @(Select-String -Path $tasksFile -Pattern "^\s*-\s*\[\s\]\s*(?!\[B\])")
        $gates["Gate7_SpecKitDoD"] = if ($openUnblocked.Count -eq 0) { "PASS" } else { $failed = $true; "FAIL: $($openUnblocked.Count) open unblocked tasks in $tasksFile" }
    } else {
        $gates["Gate7_SpecKitDoD"] = "PASS (pre-spec or tasks.md not yet created)"
    }
} else {
    $gates["Gate7_SpecKitDoD"] = "FAIL: Missing .specify\feature.json"
    $failed = $true
}

$result = [ordered]@{
    TimestampUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
    Overall      = if ($failed) { "BLOCKED" } else { "PASS" }
    Gates        = $gates
}

$result | ConvertTo-Json -Depth 4
if ($failed) { exit 1 }
