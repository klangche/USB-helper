#!/usr/bin/env bash
# Installs, updates and removes a package in a throwaway home.
#   release/linux/install.test.sh USB-helper-linux-x64.AppImage
set -euo pipefail
package=$(realpath "$1")
here=$(cd "$(dirname "$0")" && pwd)
home=$(mktemp -d)
trap 'rm -rf "$home"' EXIT
run() { env -u XDG_DATA_HOME -u XDG_CONFIG_HOME HOME="$home" bash "$here/install.sh" "$@"; }
check() { "$@" || { echo "FAILED: $*"; exit 1; }; }

# Picking the download out of a long release list, under the script's own shell options.
sum=$(printf 'a%.0s' {1..64})
url=https://github.com/klangche/USB-helper/releases/download
for n in {3000..1}; do
  printf '{"digest": "sha256:%s", "browser_download_url": "%s/v1.0.0-beta.%s/USB-helper-linux-x64.AppImage"}\n' "$sum" "$url" "$n"
done > "$home/list.json"
printf '{"digest": "sha256:%s", "browser_download_url": "%s/v0.9.0/USB-helper-linux-x64.AppImage"}\n' "$sum" "$url" >> "$home/list.json"
pick() { bash -c "set -euo pipefail; $(sed -n '/^find_asset()/,/^}/p' "$here/install.sh"); find_asset '$home/list.json' x64 $1"; }
check test "$(pick beta)" = "$sum $url/v1.0.0-beta.3000/USB-helper-linux-x64.AppImage"
check test "$(pick stable)" = "$sum $url/v0.9.0/USB-helper-linux-x64.AppImage"

run --file "$package"
app=$home/.local/share/usb-helper
check test -x "$app/USB-helper.AppImage"
check test -f "$home/.local/share/icons/hicolor/scalable/apps/usb-helper.svg"
check test -L "$home/.local/bin/usb-helper"
check grep -q "Exec=\"$app/USB-helper.AppImage\"" "$home/.local/share/applications/usb-helper.desktop"
touch "$app/left-over"
run --file "$package"
check test ! -e "$app/left-over"
check test ! -e "$app.old"
mkdir -p "$home/.config/USB-helper"
run --uninstall
check test ! -e "$app"
check test ! -e "$home/.local/bin/usb-helper"
check test -d "$home/.config/USB-helper"
run --purge
check test ! -e "$home/.config/USB-helper"
mkdir -p "$app"
check test "$(run --uninstall >/dev/null 2>&1; echo $?)" = 1
check test -d "$app"
rmdir "$app"
# The entry a downloaded AppImage wrote for itself is replaced, not refused, and removed with the app.
printf '[Desktop Entry]\nExec="/somewhere/USB-helper.AppImage"\nX-USB-helper-Added=app\n' > "$home/.local/share/applications/usb-helper.desktop"
run --file "$package"
check grep -q "Exec=\"$app/USB-helper.AppImage\"" "$home/.local/share/applications/usb-helper.desktop"
run --uninstall
check test ! -e "$home/.local/share/applications/usb-helper.desktop"
# Files of the same names that the script did not make stay.
ln -s "$home/someone-elses" "$home/.local/bin/usb-helper"
echo mine > "$home/.local/share/applications/usb-helper.desktop"
run --uninstall
check test -L "$home/.local/bin/usb-helper"
check test -f "$home/.local/share/applications/usb-helper.desktop"
check test "$(run --file "$package" >/dev/null 2>&1; echo $?)" = 1
echo "install, update and removal passed"
