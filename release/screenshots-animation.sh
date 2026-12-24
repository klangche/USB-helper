#!/usr/bin/env bash
# One looping animated WebP that fades softly between the light and the dark screenshot of a system.
# Usage: release/screenshots-animation.sh <light.png> <dark.png> <out.webp>. Needs ffmpeg with libwebp.
# 5 seconds: light holds, fades to dark in one second, dark holds, fades back; the loop starts on light again.
# 1280 pixels wide (half of the 2560 screenshot): the README shows it smaller, and the file stays small.
set -euo pipefail
[ "$#" -eq 3 ] || { echo "Usage: $0 <light.png> <dark.png> <out.webp>" >&2; exit 1; }
light=$1
dark=$2
out=$3
fps=15
ffmpeg -hide_banner -loglevel error -y \
  -loop 1 -framerate "$fps" -t 2.5 -i "$light" \
  -loop 1 -framerate "$fps" -t 3.5 -i "$dark" \
  -loop 1 -framerate "$fps" -t 1.5 -i "$light" \
  -filter_complex "[0]scale=1280:-2,format=rgb24[a];[1]scale=1280:-2,format=rgb24[b];[2]scale=1280:-2,format=rgb24[c];[a][b]xfade=transition=fade:duration=1:offset=1.5[ab];[ab][c]xfade=transition=fade:duration=1:offset=4[v]" \
  -map "[v]" -c:v libwebp_anim -quality 80 -compression_level 6 -loop 0 "$out"
test -s "$out"
