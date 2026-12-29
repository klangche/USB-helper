#!/usr/bin/env bash
# Tests store-changelog.sh in a throwaway repository.
set -euo pipefail
script=$(cd "$(dirname "$0")" && pwd)/store-changelog.sh
dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
cd "$dir"
git init -q
commit() { git add -A && git -c user.name=t -c user.email=t@t commit -qm "$1" --allow-empty; }
check() { [ "$1" = "$2" ] || { printf 'FAIL: %s\nexpected:\n%s\ngot:\n%s\n' "$3" "$2" "$1"; exit 1; }; }

mkdir changes
printf 'Type: Added\nStore: Already in the Store\n' > changes/1-old.md
commit old && git tag v1.0.0
printf 'Type: Fixed\n' > changes/2-internal.md
mkdir -p tests/T src/App.Linux
for f in tests/T/t.csproj src/App.Linux/l.csproj; do printf '<PackageReference Include="T" Version="1" />\n' > $f; done
commit internal
check "$("$script" v1.0.0)" "Small fixes and improvements." "internal work only"

printf 'Type: Added\nStore: Camera test\n' > changes/3-camera.md
printf 'Type: Fixed\nStore: Steadier tree\nStore-security: Reports hide serial numbers\n' > changes/4-tree.md
printf 'Type: Security\nStore: Fixed a vulnerability\n' > changes/10-yaml.md
printf '<PackageReference Include="A" Version="2" />\n' > src/app.csproj
printf 'Type: Fixed\nStore: none\nStore-security: none\n' > changes/11-none.md
commit new
check "$("$script" v1.0.0)" "NEW FEATURES
Camera test.

CHANGES
Steadier tree.

SECURITY AND PRIVACY
Reports hide serial numbers.
Fixed a vulnerability.
Updated third-party components." "all sections"
for i in $(seq 20 59); do printf 'Type: Fixed\nStore: A fairly long line about one more small fix, number %s\n' "$i" > changes/$i-long.md; done
commit long
long=$("$script" v1.0.0)
[ $(( $(LC_ALL=C.UTF-8 wc -m <<< "$long") + $(wc -l <<< "$long") - 2 )) -le 1500 ] || { echo "FAIL: longer than 1500"; exit 1; }
check "$(tail -n 1 <<< "$long")" "And more small fixes and improvements." "says there is more"
for title in "NEW FEATURES" CHANGES "SECURITY AND PRIVACY"; do
  grep -qx "$title" <<< "$long" || { echo "FAIL: section $title dropped"; exit 1; }
done
echo "store-changelog: ok"
