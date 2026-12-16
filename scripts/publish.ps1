param(
    [switch]$SelfContained
)

$ErrorActionPreference = "Stop"
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
Set-Location $repoRoot

$outDir = Join-Path $repoRoot "publish\win-x64"
if (Test-Path $outDir) {
    Remove-Item -Path $outDir -Recurse -Force
}

$scArg = if ($SelfContained) { "true" } else { "false" }
Write-Host "Publicando QuotaPulse.Service (servicio headless) + QuotaPulse (app visual) (win-x64, SelfContained=$scArg)..."

foreach ($proj in @("src\QuotaPulse.Service\QuotaPulse.Service.csproj", "src\QuotaPulse.App\QuotaPulse.App.csproj")) {
    dotnet publish $proj `
        -c Release `
        -r win-x64 `
        --self-contained $scArg `
        -p:PublishSingleFile=true `
        -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=None `
        -p:DebugSymbols=false `
        -o $outDir
    if ($LASTEXITCODE -ne 0) {
        throw "Fallo dotnet publish en $proj con exit code $LASTEXITCODE"
    }
}

foreach ($binName in @("QuotaPulse.Service.exe", "QuotaPulse.exe")) {
    $exe = Join-Path $outDir $binName
    if (-not (Test-Path $exe)) {
        throw "No se encontró el ejecutable publicado en $exe"
    }
    $sizeKb = [Math]::Round((Get-Item $exe).Length / 1KB, 1)
    $hash = (Get-FileHash -Path $exe -Algorithm SHA256).Hash
    Write-Host "Publicado OK: $exe ($sizeKb KB)"
    Write-Host "SHA-256 ($binName): $hash"
}
