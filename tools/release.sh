#!/usr/bin/env bash
# Makes the public package: release/FluxPrototype-<version>-bs1.40.8.zip (unzip into the Beat Saber folder).
set -euo pipefail
cd "$(dirname "$0")/.."
T="$HOME/beatsaber-modding/toolchain"; export DOTNET_ROOT="$T/dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
V=$(python3 -c 'import json;print(json.load(open("manifest.json"))["version"])')
O=release/stage; mkdir -p "$O/Plugins"
"$T/dotnet/dotnet" build FluxPrototype.csproj -c Release -v q -clp:NoSummary -p:Public=true -p:BaseIntermediateOutputPath=obj-public/ -p:IntermediateOutputPath=obj-public/Release/ -o build-public
cp build-public/FluxPrototype.dll "$O/Plugins/"
if grep -aqiE "$USER|/home/" "$O/Plugins/FluxPrototype.dll" || iconv -f utf-16le -t utf-8 -c "$O/Plugins/FluxPrototype.dll" | grep -aqE "/home/|--flux-test"; then echo "PRIVATE TEXT INSIDE THE DLL - not packing"; exit 1; fi
(cd "$O" && python3 -c "
import zipfile; z=zipfile.ZipFile('../FluxPrototype-$V-bs1.40.8.zip','w',zipfile.ZIP_DEFLATED); z.write('Plugins/FluxPrototype.dll'); z.close()")
ls -la release/*.zip
