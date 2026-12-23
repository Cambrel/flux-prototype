#!/usr/bin/env bash
# Renders the preview: video.sh out.mp4 [width] [samples] [parts]. Parts are rendered side by side.
set -eu; cd "$(dirname "$0")"; OUT=$1; W=${2:-1280}; SPP=${3:-16}; N=${4:-3}; T=$(mktemp -d /tmp/flux-intro/render.XXXX); TOTAL=$(python3 -c 'import motion as m; print(int(m.LEN*60))')
for ((k = 0; k < N; k++)); do nice flatpak run --filesystem=/tmp --filesystem=home org.blender.Blender -b -t 4 -P "$PWD/scene.py" -- "$T" "$W" "$SPP" "$(seq -s, "$k" "$N" $((TOTAL - 1)))" >"$T/log$k" 2>&1 & done; wait
[[ $(ls "$T"/f*.jpg | wc -l) == "$TOTAL" ]] || { echo "frames missing"; grep -h "Error" "$T"/log* | head; exit 1; }
A=(); [[ -f intro.wav ]] && A=(-i intro.wav -c:a aac -b:a 192k -shortest)
ffmpeg -y -loglevel error -framerate 60 -i "$T/f%04d.jpg" "${A[@]}" -vf "format=gbrp,split=3[a][b][d];[b]gblur=sigma=$((W / 130))[c];[d]gblur=sigma=$((W / 28))[e];[a][c]blend=all_mode=screen:all_opacity=0.35[f];[f][e]blend=all_mode=screen:all_opacity=0.55,format=yuv420p" -c:v libx264 -crf 16 -preset medium -movflags +faststart "$OUT"
rm -r "$T"; ls -la "$OUT" | cut -c20-
