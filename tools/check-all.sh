#!/usr/bin/env bash
# All hidden checks one after another (there is only one game installation, so they cannot run side by side). Results: checks/*.log + pictures.
cd "$(dirname "$0")/.."; mkdir -p checks; f='CHECK|TEST: good|TEST: fin|TEST: [0-9]+|FLUX results|FLUX misses|STOPPED|already running|CRITICAL|menu hands|test crashed'
run() { local n=$1; shift; echo "== $n"; env W=1920 H=1080 "$@" tools/test.sh >"checks/$n.log" 2>&1; mkdir -p "checks/$n"; rm -f "checks/$n"/*.png; mv test/*.png test-*/*.png "checks/$n/" 2>/dev/null
	grep -aE "$f" "checks/$n.log" | grep -v "TEST: bloom\|LibraryLoader" | sed 's/^.*FLUX PROTOTYPE\] //' | cut -c1-330; if grep -q "STOPPED\|already running" "checks/$n.log"; then exit 1; fi; }
for n in "$@"; do case $n in
old-way) run old-way FLUX_LEVEL=Lifelike FLUX_STAND=0.35,-0.7 FLUX_OLDWAY=1 FLUX_LEN=22 FLUX_TIMEOUT=75 ;;
stand) run stand FLUX_LEVEL=Tomorrow FLUX_DIFF=Expert FLUX_STAND=0.35,-0.7 FLUX_LEN=30 FLUX_TIMEOUT=85 ;;
lifelike) run lifelike FLUX_LEVEL=Lifelike FLUX_STAND=0.35,-0.7 FLUX_LEN=0 FLUX_TIMEOUT=160 FLUX_SHOTS=6,14,25,36,45,60,68,76,85 ;;
moves) run moves FLUX_LEVEL=Tomorrow FLUX_DIFF=Hard FLUX_DENSITY=Wild FLUX_LEN=36 FLUX_TIMEOUT=82 ;;     # everything must be hit
yellow) run yellow FLUX_LEVEL=Tomorrow FLUX_DIFF=ExpertPlus FLUX_DENSITY=Wild FLUX_SHORT=1 FLUX_LEN=34 FLUX_TIMEOUT=80 ;;     # the first yellow wire (string too short) and the first normal rod (yellow string) must be missed, everything else hit
intro) run intro FLUX_PLAN=intro FLUX_INTRO=1 FLUX_TIMEOUT=130 ;;
flow) run flow FLUX_PLAN=flow FLUX_INTRO=1 FLUX_LEVEL=Magic FLUX_TIMEOUT=150 ;;       # not Lifelike: it asks a question first
normal|menu) run "$n" FLUX_PLAN="$n" FLUX_INTRO=1 FLUX_TIMEOUT=150 ;;
all) M="$HOME/.steam/debian-installation/steamapps/common/Beat Saber/Beat Saber_Data/CustomLevels/FLUX CHECK MAP (temporary)"
	[[ -e $M ]] && { echo "the test map folder already exists, not touching it"; exit 1; }
	trap 'rm -f "$M"/{Info.dat,Easy.dat,Hard.dat,song.egg,cover.png}; rmdir "$M" 2>/dev/null' EXIT; python3 tools/make-testmap.py "$M" || exit 1
	run all FLUX_PLAN=all FLUX_TIMEOUT=480 ;;
net) C="$HOME/.steam/debian-installation/steamapps/common/Beat Saber/Beat Saber_Data/CustomLevels"; ls "$C" | grep -q '^FLUX NET CHECK ' && { echo "old test levels are still there, not touching them"; exit 1; }      # levels from tools/map-get.py, linked in for the test only
	trap 'for d in "$C/FLUX NET CHECK "*; do rm -f "$d"/*; rmdir "$d"; done 2>/dev/null' EXIT; for d in ${NET:-$(ls checks/maps/x)}; do cp -rl "checks/maps/x/$d" "$C/FLUX NET CHECK $d"; done
	run net FLUX_PLAN=all FLUX_PATH="FLUX NET CHECK" FLUX_TIMEOUT=590 ;;
esac; done
