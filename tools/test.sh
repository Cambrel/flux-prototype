#!/usr/bin/env bash
# Hidden self-test: starts modded Beat Saber in a sealed headless session (nothing on the monitor, no sound),
# starts one song as FLUX, a bot plays it, pictures and results land in test/.
# FLUX_LEVEL="Lifelike" FLUX_DIFF=Expert FLUX_SHOTS="8,14" FLUX_LEN=36 tools/test.sh
set -u
cd "$(dirname "$0")/.."
S="$HOME/.steam/debian-installation"; BS="$S/steamapps/common/Beat Saber"; PROTON_DIR="$S/steamapps/common/Proton 11.0"
OUT="$PWD/test${FLUX_PLAN:+-$FLUX_PLAN}"; mkdir -p "$OUT" "$OUT/.session"; rm -f "$OUT"/*.png "$OUT/game.log" "$OUT/scores.json"
if pgrep -f 'Beat Saber\.exe' >/dev/null; then echo "Beat Saber is already running (someone is playing) - not touching it"; exit 3; fi
export FLUX_RUN="run-$$-$RANDOM" FLUX_PLAN="${FLUX_PLAN:-}"
export FLUX_OUT="Z:$OUT" FLUX_LEVEL="${FLUX_LEVEL:-Lifelike}" FLUX_DIFF="${FLUX_DIFF:-}" FLUX_SHOTS="${FLUX_SHOTS:-4,8,12,16,20,24,28,32}" FLUX_LEN="${FLUX_LEN:-36}" FLUX_BOT="${FLUX_BOT:-1}" FLUX_ON="${FLUX_ON:-1}"
export STEAM_COMPAT_DATA_PATH="$S/steamapps/compatdata/620980" STEAM_COMPAT_CLIENT_INSTALL_PATH="$S" SteamAppId=620980 SteamGameId=620980
export WINEPREFIX="$STEAM_COMPAT_DATA_PATH/pfx" XR_RUNTIME_JSON="$OUT/no-openxr-runtime.json" BS PROTON_DIR OUT
# the tests use the real save: keep a copy and put it back afterwards
SAVE="$WINEPREFIX/drive_c/users/steamuser/AppData/LocalLow/Hyperbolic Magnetism/Beat Saber"; KEEP="$OUT/save-before"; mkdir -p "$KEEP"; cp -p "$SAVE/PlayerData.dat" "$SAVE/PlayerData.dat.bak" "$KEEP/"
CONF="$BS/UserData/FLUX PROTOTYPE.json"; [[ -f $CONF ]] && cp -p "$CONF" "$KEEP/conf.json"
sink=$(pactl load-module module-null-sink sink_name=flux_test_null 2>/dev/null); export PULSE_SINK=flux_test_null
cat >"$OUT/inner.sh" <<'I'
#!/usr/bin/env bash
cd "$BS" && exec "$PROTON_DIR/proton" run "$BS/Beat Saber.exe" fpfc --flux-test >"$OUT/game.log" 2>&1
I
chmod +x "$OUT/inner.sh"
# stop only what this run started: every process that carries this run's own token
mine() { [[ -O /proc/$1 ]] && grep -qazx "FLUX_RUN=$FLUX_RUN" "/proc/$1/environ" 2>/dev/null; }
mine_stop() { local d p; for d in /proc/[0-9]*; do p=${d#/proc/}; [[ $p != "$$" && $p != "$BASHPID" ]] && mine "$p" && kill "$p" 2>/dev/null; done; }
# the user comes first: the moment they start the game themselves, this test goes away
guard() { local p; while sleep 2; do for p in $(pgrep -f 'Beat Saber\.exe'); do if [[ -O /proc/$p ]] && ! mine "$p" && [[ -r /proc/$p/environ ]] && grep -qaz '^SteamAppId=\|^SteamGameId=' "/proc/$p/environ" 2>/dev/null; then echo "STOPPED: the user started Beat Saber"; mine_stop; return; fi; done; done; }
guard & GUARD=$!
timeout -k 8 "${FLUX_TIMEOUT:-85}" nice -n 5 env -u WAYLAND_DISPLAY -u DISPLAY XDG_CURRENT_DESKTOP= XDG_CONFIG_HOME="$OUT/.session" dbus-run-session -- \
	kwin_wayland --virtual --no-lockscreen --no-global-shortcuts --width "${W:-1280}" --height "${H:-720}" --socket "flux-test-$$" --xwayland --exit-with-session "$OUT/inner.sh" >"$OUT/kwin.log" 2>&1
echo "exit $?"; kill "$GUARD" 2>/dev/null
mine_stop
[[ -n ${sink:-} ]] && pactl unload-module "$sink" 2>/dev/null
sleep 1
if pgrep -f 'Beat Saber\.exe' >/dev/null; then echo "the game was started meanwhile: save NOT put back, copy is in $KEEP"
else cp -p "$KEEP/PlayerData.dat" "$KEEP/PlayerData.dat.bak" "$SAVE/"; [[ -f $KEEP/conf.json ]] && cp -p "$KEEP/conf.json" "$CONF"; echo "save put back"; fi
cp "$BS/Logs/_latest.log" "$OUT/ipa.log" 2>/dev/null
grep -a -E "FluxPrototype|FLUX|TEST|CHECK" "$OUT/ipa.log" | sed 's/\x1b\[[0-9;]*m//g' | grep -v 'stage off\|Beat Saber IPA(\|Generated impl\|Adding info' | cut -c1-260 | tail -40
echo "--- errors"; grep -a -E "ERROR|CRITICAL|Exception" "$OUT/ipa.log" | sed 's/\x1b\[[0-9;]*m//g' | sort | uniq -c | sort -rn | head -20
ls "$OUT"
