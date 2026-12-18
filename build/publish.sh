#!/usr/bin/env bash
# Same steps as build/publish.ps1, for checking an obfuscated build on Linux/macOS.
# Usage: build/publish.sh [runtime]   (default linux-x64; the school release is win-x64 via publish.ps1)
set -euo pipefail
root="$(cd "$(dirname "$0")/.." && pwd)"
rid="${1:-linux-x64}"
publish="$root/publish/$rid"
obf="$root/publish/obfuscated-$rid"
rm -rf "$publish" "$obf"
dotnet publish "$root/src/SchoolMS.Web" -c Release -r "$rid" --self-contained -o "$publish" \
  -p:DebugType=none -p:DebugSymbols=false -p:CopyOutputSymbolsToPublishDirectory=false
dotnet tool restore >/dev/null
mkdir -p "$obf"
sed -e "s#{{IN}}#$publish#g" -e "s#{{OUT}}#$obf#g" "$root/build/obfuscar.xml" > "$obf/obfuscar.generated.xml"
dotnet tool run obfuscar.console "$obf/obfuscar.generated.xml"
for dll in SchoolMS.Domain.dll SchoolMS.Application.dll SchoolMS.Infrastructure.dll SchoolMS.Licensing.dll; do
  cp "$obf/$dll" "$publish/$dll"
done
find "$publish" -name '*.pdb' -delete
rm -f "$publish/appsettings.Development.json"
echo "Release ready in $publish"
