#!/usr/bin/env bash
# Makes every app icon file from usb-helper.svg (and usb-helper-small.svg, for 48 pixels and smaller): the Mac SVG, .ico (Windows exe, windows, taskbar), .icns (macOS app and
# .dmg), and through installer/make-images.sh the .msi setup pictures and the Store logos. Linux ships the SVG itself.
# Needs rsvg-convert (librsvg), ImageMagick 6 or 7 (convert) and python3. Run it after changing the SVG, from any folder:
# src/UsbHelper.App/Assets/make-icons.sh
set -euo pipefail

assets="$(cd "$(dirname "$0")" && pwd)"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# macOS draws icons on a grid with a clear margin (an 824 tile in 1024), so its tile is smaller; the art is the same.
mac() {
  sed -e 's/scale(1)/scale(0.8583)/' -e "s/<!-- THE SOURCE .*-->/<!-- The macOS app icon, made from $1 by make-icons.sh; do not edit. -->/" "$assets/$1" > "$2"
  grep -q 'scale(0.8583)' "$2" || { echo "$1: the <g id=\"tile\"> transform must keep scale(1)" >&2; exit 1; }
}
mac usb-helper.svg "$assets/usb-helper-macos.svg"
mac usb-helper-small.svg "$work/macos-small.svg"

# Each size is drawn from the SVG, so small sizes stay sharp.
render() { rsvg-convert --width "$2" --height "$2" "$1" --output "$3"; }

pngs=()
for size in 16 20 24 32 40 48 64 256; do
  source=usb-helper.svg
  if ((size <= 48)); then source=usb-helper-small.svg; fi
  render "$assets/$source" "$size" "$work/$size.png"
  pngs+=("$work/$size.png")
done
# 32-bit colour with alpha in every size; -strip leaves out dates, so the same SVG always gives the same file.
convert "${pngs[@]}" -type TrueColorAlpha -define png:color-type=6 -strip "$assets/usb-helper.ico"

for size in 16 32 64 128 256 512 1024; do
  source="$assets/usb-helper-macos.svg"
  if ((size <= 48)); then source="$work/macos-small.svg"; fi
  render "$source" "$size" "$work/mac-$size.png"
  convert "$work/mac-$size.png" -depth 8 "RGBA:$work/mac-$size.rgba"
done
# The .icns: the same entries as Apple's iconutil writes. Written here so it can be made on any system.
python3 - "$work" "$assets/usb-helper.icns" <<'PY'
import struct, sys
work, target = sys.argv[1:]
def read(name):
    with open(f"{work}/{name}", "rb") as file:
        return file.read()
def argb(size):  # ic04 and ic05: four channels, packed as literal runs of at most 128 bytes
    pixels = read(f"mac-{size}.rgba")
    channels = (pixels[offset::4] for offset in (3, 0, 1, 2))
    return b"ARGB" + b"".join(bytes([len(c[i:i + 128]) - 1]) + c[i:i + 128] for c in channels for i in range(0, len(c), 128))
entries = [(b"ic04", argb(16)), (b"ic05", argb(32))]
for kind, size in (("ic07", 128), ("ic08", 256), ("ic09", 512), ("ic10", 1024), ("ic11", 32), ("ic12", 64), ("ic13", 256), ("ic14", 512)):
    entries.append((kind.encode(), read(f"mac-{size}.png")))
body = b"".join(kind + struct.pack(">I", len(data) + 8) + data for kind, data in entries)
with open(target, "wb") as file:
    file.write(b"icns" + struct.pack(">I", len(body) + 8) + body)
PY

"$assets/../../../installer/make-images.sh"

# The second icon the user can pick in Settings (the words USB and helper): an .ico for windows and taskbars, and a
# picture with the Mac margin for the Dock.
pngs=()
for size in 16 20 24 32 40 48 64 256; do
  source=usb-helper-text.svg
  if ((size <= 48)); then source=usb-helper-text-small.svg; fi
  render "$assets/$source" "$size" "$work/text-$size.png"
  pngs+=("$work/text-$size.png")
done
convert "${pngs[@]}" -type TrueColorAlpha -define png:color-type=6 -strip "$assets/usb-helper-text.ico"
mac usb-helper-text.svg "$work/macos-text.svg"
render "$work/macos-text.svg" 512 "$work/text-mac.png"
convert "$work/text-mac.png" -strip "$assets/usb-helper-text-mac.png"
