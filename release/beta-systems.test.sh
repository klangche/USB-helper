#!/usr/bin/env bash
# Tests release/beta-systems.sh in a repository of its own.
set -euo pipefail
script=$(cd "$(dirname "$0")" && pwd)/beta-systems.sh
repo=$(mktemp -d)
trap 'rm -rf "$repo"' EXIT
cd "$repo"
git init -q
commit() {
  mkdir -p "$(dirname "$1")"
  echo "$2" >> "$1"
  git add -A
  git -c user.name=t -c user.email=t@example.invalid commit -qm "$1"
  git tag "$2"
}
commit src/UsbHelper.Core/a.cs v1
commit src/UsbHelper.Detection.Linux/a.cs v2
commit src/UsbHelper.Detection.Linux/b.cs v3

fail=0
# check "<want>" "<releases, newest first>"
check() {
  local got
  got=$(printf '%b' "$2" | "$script")
  if [[ $got != "$1" ]]; then
    echo "FAIL: $2: got '$got', want '$1'"
    fail=1
  fi
}
all='a.msi a-macos-universal.dmg a-linux-x64.AppImage a-linux-arm64.AppImage'
check "Linux" "v2 $all\n"
check "Windows, Mac, Linux" "v3 $all\n" # nothing differs: all
check "Windows, Mac, Linux" ""
# The Mac file of v2 is missing: the Mac is caught up from v1's, across the shared change.
commit src/UsbHelper.Core/b.cs v4
commit src/UsbHelper.Detection.Linux/c.cs v5
check "Mac, Linux" "v4 a.msi a-linux-x64.AppImage a-linux-arm64.AppImage\nv1 $all\n"

# Linux arm64 of v5 failed: Linux is compared with the last release that has both.
check "Linux" "v5 a.msi a-macos-universal.dmg a-linux-x64.AppImage\nv4 $all\n"

[[ $fail == 0 ]] && echo "beta-systems: ok"
exit $fail
