#!/usr/bin/env bash
# Builds the mod. "tools/build.sh install" also copies it into the game's Plugins folder.
set -euo pipefail
cd "$(dirname "$0")/.."
T="$HOME/beatsaber-modding/toolchain"
export DOTNET_ROOT="$T/dotnet" DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1
"$T/dotnet/dotnet" build FluxPrototype.csproj -c Release -v q -clp:NoSummary -o build
if [[ ${1:-} == install ]]; then
	P="$HOME/.steam/debian-installation/steamapps/common/Beat Saber/Plugins"
	cp build/FluxPrototype.dll build/FluxPrototype.pdb "$P/"
	echo "installed: $P/FluxPrototype.dll"
fi
