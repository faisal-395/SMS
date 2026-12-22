# Builds the release that goes into the installer:
#   1. dotnet publish (Release, win-x64, self-contained, no PDBs)
#   2. Obfuscar on Domain, Application, Infrastructure and Licensing
#   3. copies the obfuscated DLLs over the published ones
# Usage (from the repo root, on Windows):  pwsh build/publish.ps1
# Then build the installer:                 ISCC installer/setup.iss
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $root 'publish/win-x64'
$obf = Join-Path $root 'publish/obfuscated'

Remove-Item $publish, $obf -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish (Join-Path $root 'src/SchoolMS.Web') -p:PublishProfile=win-x64
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }

dotnet tool restore
$config = Join-Path $obf 'obfuscar.generated.xml'
New-Item -ItemType Directory -Force $obf | Out-Null
(Get-Content (Join-Path $PSScriptRoot 'obfuscar.xml') -Raw).Replace('{{IN}}', $publish).Replace('{{OUT}}', $obf) |
    Set-Content $config -Encoding UTF8
dotnet tool run obfuscar.console $config
if ($LASTEXITCODE -ne 0) { throw 'Obfuscar failed' }

foreach ($dll in 'SchoolMS.Domain.dll', 'SchoolMS.Application.dll', 'SchoolMS.Infrastructure.dll', 'SchoolMS.Licensing.dll') {
    Copy-Item (Join-Path $obf $dll) (Join-Path $publish $dll) -Force
}
# No symbols or development settings in the shipped folder.
Get-ChildItem $publish -Recurse -Include *.pdb | Remove-Item -Force
Remove-Item (Join-Path $publish 'appsettings.Development.json') -ErrorAction SilentlyContinue
foreach ($forbidden in 'licensegen.dll', 'SchoolMS.LicenseGen.Core.dll', 'SchoolMS License Generator.exe', 'SchoolMS License Generator.dll') {
    if (Test-Path (Join-Path $publish $forbidden)) { throw 'The licence generator must never be in the school release folder.' }
}
Write-Host "Release ready in $publish"
