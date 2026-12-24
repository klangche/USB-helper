#!/usr/bin/env bash
# Installs, updates and removes a package in a throwaway home.
#   release/linux/install.test.sh PACKAGE.tar.gz
set -euo pipefail
package=$(realpath "$1")
here=$(cd "$(dirname "$0")" && pwd)
home=$(mktemp -d)
trap 'rm -rf "$home"' EXIT
run() { env -u XDG_DATA_HOME -u XDG_CONFIG_HOME HOME="$home" bash "$here/install.sh" "$@"; }
check() { "$@" || { echo "FAILED: $*"; exit 1; }; }

run --file "$package"
app=$home/.local/share/usb-helper
check test -x "$app/UsbHelper"
check test -L "$home/.local/bin/usb-helper"
check grep -q "Exec=\"$app/UsbHelper\"" "$home/.local/share/applications/usb-helper.desktop"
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
# Files of the same names that the script did not make stay.
ln -s "$home/someone-elses" "$home/.local/bin/usb-helper"
echo mine > "$home/.local/share/applications/usb-helper.desktop"
run --uninstall
check test -L "$home/.local/bin/usb-helper"
check test -f "$home/.local/share/applications/usb-helper.desktop"
check test "$(run --file "$package" >/dev/null 2>&1; echo $?)" = 1
echo "install, update and removal passed"
