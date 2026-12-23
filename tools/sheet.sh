#!/usr/bin/env bash
# tools/sheet.sh out.png a.png b.png c.png d.png - four test pictures on one sheet
o=$1; shift; cd "$(dirname "$0")/../test"
ffmpeg -v error -y -i "$1" -i "$2" -i "$3" -i "$4" -filter_complex "[0]scale=960:-1[a];[1]scale=960:-1[b];[2]scale=960:-1[c];[3]scale=960:-1[d];[a][b]hstack[x];[c][d]hstack[y];[x][y]vstack" "$o"
