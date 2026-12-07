#!/usr/bin/env bash
# Refreshes the public USB and PCI ID lists embedded in Core (#590) from their official GitHub mirrors, gzipped
# without a timestamp so an unchanged list gives an unchanged file. Prints each list's version for the commit message.
set -euo pipefail
cd "$(dirname "$0")/.."
out=src/UsbHelper.Core/Resources
tmp=$(mktemp)
trap 'rm -f "$tmp"' EXIT
for pair in "usb.ids https://raw.githubusercontent.com/usbids/usbids/master/usb.ids 1d6b__Linux_Foundation" \
            "pci.ids https://raw.githubusercontent.com/pciutils/pciids/master/pci.ids 8086__Intel_Corporation"; do
  set -- $pair
  curl -fsSL "$2" -o "$tmp"
  grep -q "^${3//_/ }$" "$tmp" || { echo "$1 does not look like an ID list." >&2; exit 1; }
  gzip -9 -n -c "$tmp" > "$out/$1.gz"
  echo "$1 $(grep -m1 -oE 'Version: +[0-9.]+' "$tmp" | grep -oE '[0-9.]+$')"
done
