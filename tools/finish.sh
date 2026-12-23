#!/usr/bin/env bash
# (NET="id id" checks downloaded levels from checks/maps/x instead.) Last step of a version: waits for running checks, short check of the levels in $1 ("name|name"), then public build, install and load check.
cd "$(dirname "$0")/.."; BS="$HOME/.steam/debian-installation/steamapps/common/Beat Saber"
while pgrep -f 'tools/check-all\.sh' >/dev/null; do sleep 1; done
if [[ -n ${NET:-} ]]; then tools/when-closed.sh bash -c "tools/build.sh install 2>&1 | grep -E 'error|installed'; tools/check-all.sh net"; grep -aE "exit|save put" checks/net.log; grep -aoE "FLUX (colors|misses).*" checks/net.log
else tools/when-closed.sh bash -c "tools/build.sh install 2>&1 | grep -E 'error|installed'; FLUX_ONLY='$1' tools/check-all.sh all"; grep -aoE "FLUX colors:.*" checks/all.log; fi
echo "== public build"; tools/release.sh 2>&1 | grep -E "error|PRIVATE|\.zip" | tail -2; pgrep -f 'Beat Saber\.exe' >/dev/null && { echo "game is running, public build NOT installed"; exit 1; }
cp release/stage/Plugins/FluxPrototype.dll "$BS/Plugins/FluxPrototype.dll" && rm -f "$BS/Plugins/FluxPrototype.pdb"; cmp release/stage/Plugins/FluxPrototype.dll "$BS/Plugins/FluxPrototype.dll" && echo "public build installed"
FLUX_TIMEOUT=28 tools/test.sh >checks/public.log 2>&1; sed 's/\x1b\[[0-9;]*m//g' "$BS/Logs/_latest.log" | grep -aE "FLUX PROTOTYPE \(Flux|FluxPrototype.MenuInstaller|(ERROR|CRITICAL).*(Flux|FLUX)" | cut -c1-200; grep -E "save|STOPPED" checks/public.log
ls "$BS/Beat Saber_Data/CustomLevels" | grep "FLUX CHECK" || echo "test map is gone"; date +%T
