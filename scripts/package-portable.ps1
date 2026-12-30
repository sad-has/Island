<#
.SYNOPSIS
    Builds portable (self-contained single-file) and lightweight framework-dependent Windows ZIP distributions of ISLAND.
#>
param(
    [string]$Version = "1.0.0",
    [string]$Runtime = "win-x64",
    [string]$OutputDir = ""
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $repoRoot "artifacts"
}

$cleanVersion = $Version.TrimStart('v', 'V').Trim()
if ([string]::IsNullOrWhiteSpace($cleanVersion)) {
    $cleanVersion = "1.0.0"
}

$appProject = Join-Path $repoRoot "src\Island.App\Island.App.csproj"
$licensePath = Join-Path $repoRoot "LICENSE"
$readmePath = Join-Path $repoRoot "README.md"

if (Test-Path $OutputDir) {
    Remove-Item $OutputDir -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null

$portableStage = Join-Path $OutputDir "stage-portable"
$liteStage = Join-Path $OutputDir "stage-framework-dependent"

Write-Host "Publishing portable self-contained build ($Runtime, v$cleanVersion)..."
dotnet publish $appProject `
    -c Release `
    -r $Runtime `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:Version=$cleanVersion `
    -o $portableStage
if ($LASTEXITCODE -ne 0) { throw "Portable publish failed." }

Copy-Item $licensePath, $readmePath -Destination $portableStage
$portableZip = Join-Path $OutputDir "ISLAND-v$cleanVersion-$Runtime-portable.zip"
Compress-Archive -Path (Join-Path $portableStage "*") -DestinationPath $portableZip -CompressionLevel Optimal

Write-Host "Publishing framework-dependent build ($Runtime, v$cleanVersion)..."
dotnet publish $appProject `
    -c Release `
    -r $Runtime `
    --self-contained false `
    -p:DebugType=None `
    -p:DebugSymbols=false `
    -p:Version=$cleanVersion `
    -o $liteStage
if ($LASTEXITCODE -ne 0) { throw "Framework-dependent publish failed." }

Copy-Item $licensePath, $readmePath -Destination $liteStage
$liteZip = Join-Path $OutputDir "ISLAND-v$cleanVersion-$Runtime-framework-dependent.zip"
Compress-Archive -Path (Join-Path $liteStage "*") -DestinationPath $liteZip -CompressionLevel Optimal

$checksumFile = Join-Path $OutputDir "checksums.txt"
$hashLines = Get-ChildItem $OutputDir -Filter "*.zip" | ForEach-Object {
    $hash = (Get-FileHash -Path $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $($_.Name)"
}
Set-Content -Path $checksumFile -Value $hashLines -Encoding UTF8

Write-Host "Created release packages in ${OutputDir}:"
Get-ChildItem $OutputDir -File | ForEach-Object {
    $sizeMb = [Math]::Round($_.Length / 1MB, 2)
    Write-Host " - $($_.Name) ($sizeMb MB)"
}
