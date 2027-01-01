# LumenGuard release packager.
# Usage:
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-release.ps1 -Build
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package-release.ps1 -Version 1.11.0 -Build -OutputDir D:\dshwork
# The GitHub Release must use the fixed asset names produced in dist\:
#   LumenGuard-win64.zip
#   LumenGuard-win64.zip.sha256
param(
    [string]$Version = "",
    [string]$OutputDir = "",
    [switch]$Build
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

if (-not $Version) {
    $programText = Get-Content (Join-Path $root "src\Program.cs") -Raw -Encoding UTF8
    if ($programText -match 'public const string Version = "([^"]+)"') { $Version = $Matches[1] }
    else { throw "Cannot read App.Version from src\Program.cs" }
}
$Version = $Version.Trim().TrimStart('v', 'V')
if ($Version -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') { throw "Invalid version: $Version" }
$parts = $Version.Split('.')
$expected4 = if ($parts.Length -eq 2) { "${Version}.0.0" } elseif ($parts.Length -eq 3) { "${Version}.0" } else { $Version }

$programText = Get-Content (Join-Path $root "src\Program.cs") -Raw -Encoding UTF8
if ($programText.IndexOf('public const string Version = "' + $Version + '"') -lt 0) {
    throw "src\Program.cs App.Version does not match $Version"
}
$assemblyText = Get-Content (Join-Path $root "src\AssemblyInfo.cs") -Raw -Encoding UTF8
foreach ($needle in @(
    ('[assembly: AssemblyVersion("' + $expected4 + '")]'),
    ('[assembly: AssemblyFileVersion("' + $expected4 + '")]'),
    ('[assembly: AssemblyInformationalVersion("' + $Version + '")]'))) {
    if ($assemblyText.IndexOf($needle) -lt 0) { throw "src\AssemblyInfo.cs does not match ${Version}: missing $needle" }
}
$versionJson = Get-Content (Join-Path $root "version.json") -Raw -Encoding UTF8 | ConvertFrom-Json
if ([string]$versionJson.version -ne $Version) { throw "version.json does not match $Version" }

$sourceExe = Join-Path $root "LumenGuard.exe"
$tempExe = Join-Path $root "LumenGuard.release.tmp.exe"
if ($Build) {
    Write-Host "[1/4] Building LumenGuard $Version ..."
    if (Test-Path $tempExe) { Remove-Item $tempExe -Force }
    & (Join-Path $root "build.cmd") "LumenGuard.release.tmp.exe"
    if ($LASTEXITCODE -ne 0) { throw "build.cmd failed" }
    $sourceExe = $tempExe
} else {
    Write-Host "[1/4] Skipping build (-Build not specified)"
}
if (-not (Test-Path $sourceExe)) { throw "Built executable not found. Run with -Build first." }
$fileVersion = (Get-Item $sourceExe).VersionInfo.FileVersion
if ($fileVersion -ne $expected4) { throw "Built LumenGuard.exe file version is $fileVersion, expected $expected4. Rebuild first." }

$cfgPath = Join-Path $root "update-source.json"
if (-not (Test-Path $cfgPath)) { throw "update-source.json is missing" }
$cfg = Get-Content $cfgPath -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $cfg.github_repo -or [string]$cfg.github_repo -eq 'OWNER/LumenGuard') {
    Write-Warning "update-source.json still uses the placeholder repo OWNER/LumenGuard. Fill in your GitHub repo and rebuild before releasing."
}

Write-Host "[2/4] Staging files ..."
$dist = Join-Path $root "dist"
$stage = Join-Path $dist "LumenGuard"
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $stage | Out-Null
$topFiles = @("LumenGuard.ico", "LICENSE", "NOTICE.md", "README.md", "version.json", "update-source.json")
foreach ($name in $topFiles) {
    $from = Join-Path $root $name
    if (-not (Test-Path $from)) { throw "Missing release file: $name" }
    Copy-Item $from (Join-Path $stage $name) -Force
}
Copy-Item $sourceExe (Join-Path $stage "LumenGuard.exe") -Force
Copy-Item (Join-Path $root "tools") (Join-Path $stage "tools") -Recurse -Force
Copy-Item (Join-Path $root "docs") (Join-Path $stage "docs") -Recurse -Force
if ($Build -and (Test-Path $tempExe)) { Remove-Item $tempExe -Force }

Write-Host "[3/4] Creating fixed-name release assets ..."
$zip = Join-Path $dist "LumenGuard-win64.zip"
$shaPath = Join-Path $dist "LumenGuard-win64.zip.sha256"
if (Test-Path $zip) { Remove-Item $zip -Force }
if (Test-Path $shaPath) { Remove-Item $shaPath -Force }
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
$hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -Path $shaPath -Value ($hash + '  LumenGuard-win64.zip') -Encoding ASCII

Write-Host "[4/4] Copying human-friendly release archive ..."
if (-not $OutputDir) { $OutputDir = Split-Path -Parent $root }
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$friendlyName = "LumenGuard-$Version-win64.zip"
$friendly = Join-Path $OutputDir $friendlyName
Copy-Item $zip $friendly -Force
Copy-Item $shaPath ($friendly + '.sha256') -Force

Write-Host ""
Write-Host "Release package ready:"
Write-Host "  Upload asset 1: $zip"
Write-Host "  Upload asset 2: $shaPath"
Write-Host "  SHA-256: $hash"
Write-Host "  Friendly copy: $friendly"
Write-Host ""
Write-Host "Create a GitHub Release for tag v$Version and attach the two dist assets with their fixed names."
