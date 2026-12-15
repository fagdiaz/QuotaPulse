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
Write-Host "Publicando QuotaPulse portable (win-x64, SelfContained=$scArg)..."
dotnet publish "src\QuotaPulse.App\QuotaPulse.App.csproj" `
    -c Release `
    -r win-x64 `
    --self-contained $scArg `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -o $outDir

if ($LASTEXITCODE -ne 0) {
    throw "Fallo dotnet publish con exit code $LASTEXITCODE"
}

$exe = Join-Path $outDir "QuotaPulse.exe"
if (-not (Test-Path $exe)) {
    throw "No se encontró el ejecutable publicado en $exe"
}

$sizeKb = [Math]::Round((Get-Item $exe).Length / 1KB, 1)
$hash = (Get-FileHash -Path $exe -Algorithm SHA256).Hash
Write-Host "Publicado OK: $exe ($sizeKb KB)"
Write-Host "SHA-256: $hash"
