#!/usr/bin/env bash
# Generates the .msi setup pictures (#204) and the Store logos (#718) from the app icon, usb-helper.svg and, up to 48 pixels, usb-helper-small.svg. Needs rsvg-convert
# and ImageMagick 6 or 7 (convert). src/UsbHelper.App/Assets/make-icons.sh runs it after the icon changes.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
source="$here/../src/UsbHelper.App/Assets/usb-helper.svg"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
icon="$work/icon.png"
rsvg-convert --width 512 --height 512 "$source" --output "$icon"
pale='#F2F6FC'

# WixUIDialogBmp, 493 x 312: the welcome and finish pages. WiX writes their text from x = 180, so the panel is the
# left 164 pixels, with the icon in its middle.
convert -size 493x312 xc:white \
  \( -size 164x312 "xc:$pale" \) -geometry +0+0 -composite \
  \( "$icon" -resize 120x120 \) -geometry +22+96 -composite \
  -strip -type TrueColor BMP3:"$here/dialog.bmp"

# WixUIBannerBmp, 493 x 58: the top of the other pages. WiX writes the title on the left, so the icon is on the right.
convert -size 493x58 xc:white \
  \( "$icon" -resize 48x48 \) -geometry +439+5 -composite \
  -strip -type TrueColor BMP3:"$here/banner.bmp"

# The Store logos, drawn from the SVG at each size installer/AppxManifest.xml names: Start menu and taskbar, tile, and
# Store logo. The targetsize "unplated" files are what the Windows taskbar uses, without a plate behind the icon;
# release/build-msix.ps1 indexes them.
rm -rf "$here/msix"
mkdir -p "$here/msix"
render() {
  local from=$source
  if (($1 <= 48)); then from=${source%.svg}-small.svg; fi
  rsvg-convert --width "$1" --height "$1" "$from" --output "$here/msix/$2.png"
}
render 44 Square44x44Logo
render 150 Square150x150Logo
render 50 StoreLogo
for size in 16 24 32 48 256; do
  render "$size" "Square44x44Logo.targetsize-$size"
  render "$size" "Square44x44Logo.targetsize-${size}_altform-unplated"
  render "$size" "Square44x44Logo.targetsize-${size}_altform-lightunplated"
done
