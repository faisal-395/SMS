# Builds both Windows installers in one go (run from anywhere, on Windows):
#
#   pwsh build\build-installers.ps1 [-Version 1.0.0] [-SkipSchool] [-SkipLicenseGen]
#
#   publish\SchoolMS-Setup-<version>.exe                   for schools: app + .NET runtime + PostgreSQL, works offline
#   publish\SchoolMS-LicenseGenerator-Setup-<version>.exe  for YOU only: the desktop licence generator
#
# Needs (once): Inno Setup 6.3+ (ISCC.exe), the .NET 11 SDK, and
#               installer\redist\postgresql-16-windows-x64.exe (see installer\redist\README.md).
param(
    [string] $Version = '1.0.0',
    [switch] $SkipSchool,
    [switch] $SkipLicenseGen
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

function Find-Iscc {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    foreach ($dir in "${env:ProgramFiles(x86)}\Inno Setup 6", "$env:ProgramFiles\Inno Setup 6", "$env:LOCALAPPDATA\Programs\Inno Setup 6") {
        $path = Join-Path $dir 'ISCC.exe'
        if (Test-Path $path) { return $path }
    }
    throw 'Inno Setup 6 was not found. Install it from https://jrsoftware.org/isdl.php (one time), then run this again.'
}
$iscc = Find-Iscc

if (-not $SkipSchool) {
    $pg = Join-Path $root 'installer\redist\postgresql-16-windows-x64.exe'
    if (-not (Test-Path $pg)) {
        throw "Missing $pg. Download the PostgreSQL 16 Windows x86-64 installer once and save it under that name (see installer\redist\README.md). It is packed into the school installer so schools need no internet."
    }
    & (Join-Path $PSScriptRoot 'publish.ps1') -Version $Version
    & $iscc "/DAppVersion=$Version" (Join-Path $root 'installer\setup.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Building the school installer failed.' }
}

if (-not $SkipLicenseGen) {
    Remove-Item (Join-Path $root 'publish\licensegen') -Recurse -Force -ErrorAction SilentlyContinue
    dotnet publish (Join-Path $root 'tools\SchoolMS.LicenseGen.Desktop') -p:PublishProfile=win-x64 "-p:Version=$Version"
    if ($LASTEXITCODE -ne 0) { throw 'Publishing the licence generator failed.' }
    & $iscc "/DAppVersion=$Version" (Join-Path $root 'installer\licensegen.iss')
    if ($LASTEXITCODE -ne 0) { throw 'Building the licence generator installer failed.' }
}

Write-Host ''
Write-Host "Done. Installers are in $(Join-Path $root 'publish'):"
Get-ChildItem (Join-Path $root 'publish') -Filter '*Setup-*.exe' | ForEach-Object { Write-Host ("  {0}  ({1:N0} MB)" -f $_.Name, ($_.Length / 1MB)) }
