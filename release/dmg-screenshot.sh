#!/usr/bin/env bash
# Takes the README screenshot of the opened disk image (#711): mounts the .dmg as a user would, lets Finder open its
# window (background, icon positions and size from its .DS_Store, release/macos/dmg-layout.py), and captures that
# window. Usage: release/dmg-screenshot.sh <file.dmg> <out.png>. macOS only.
set -euo pipefail
dmg=$1
out=$2
volume=/Volumes/USB-helper

hdiutil attach -noverify "$dmg" >/dev/null
trap 'hdiutil detach -force "$volume" >/dev/null || true' EXIT
osascript -e 'tell application "Finder" to close every window' || true
open "$volume"
sleep 5
# The window's frame as Finder places it: left, top, right, bottom. Without Finder's answer, the layout's own bounds
# (dmg-layout.py: 640x480 content at 200,120 plus the title bar).
if ! bounds=$(osascript -e 'tell application "Finder"
  activate
  get bounds of front window
end tell'); then
  bounds="200, 120, 840, 628"
fi
IFS=', ' read -r left top right bottom <<< "$bounds"
echo "Finder window: $bounds"
screencapture -x -R "$left,$top,$((right - left)),$((bottom - top))" "$out"
test -s "$out"
