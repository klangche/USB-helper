#!/usr/bin/env bash
# Refreshes the public USB and PCI ID lists embedded in Core (#590) from their official GitHub mirrors, gzipped
# without a timestamp so an unchanged list gives an unchanged file. Prints each list's version for the commit message.
set -euo pipefail
cd "$(dirname "$0")/.."
out=src/UsbHelper.Core/Resources
for pair in "usb.ids https://raw.githubusercontent.com/usbids/usbids/master/usb.ids" \
            "pci.ids https://raw.githubusercontent.com/pciutils/pciids/master/pci.ids"; do
  set -- $pair
  tmp=$(mktemp)
  curl -fsSL "$2" -o "$tmp"
  grep -q '^8086  Intel Corporation$\|^1d6b  Linux Foundation$' "$tmp" || { echo "$1 does not look like an ID list." >&2; exit 1; }
  gzip -9 -n -c "$tmp" > "$out/$1.gz"
  echo "$1 $(grep -m1 -oE 'Version: +[0-9.]+' "$tmp" | grep -oE '[0-9.]+$')"
  rm -f "$tmp"
done
