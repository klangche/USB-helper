#!/usr/bin/env bash
# Bundles both self-contained macOS runtimes into a universal app and disk image.
set -euo pipefail

if (($# != 4)); then
  echo "Usage: $0 <osx-arm64-publish> <osx-x64-publish> <version> <output-dir>" >&2
  exit 2
fi

arm64=$(cd "$1" && pwd)
x64=$(cd "$2" && pwd)
version=$3
core_version=${version%%-*}
output=$(mkdir -p "$4" && cd "$4" && pwd)
script_dir=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
if [[ ! $version =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z.-]+)?$ ]]; then
  echo "Invalid release version: $version" >&2
  exit 2
fi

temporary=$(mktemp -d)
mounted=0
device=""
mountpoint="$temporary/mounted"
# A freshly written volume can stay busy for a few seconds (Spotlight, fseventsd), and detach then fails (#278).
# hdiutil can also unmount the volume and still report "couldn't eject ... Resource busy", after which a detach by the
# mount point only fails with "No such file or directory". So the image is detached by its device (/dev/diskN, from
# attach) until the device is gone: retried, then forced; never quiet, so a failure says why.
attached() {
  diskutil info "$1" >/dev/null 2>&1
}
detach() {
  local attempt
  for attempt in 1 2 3 4 5; do
    if ! attached "$1" || hdiutil detach "$1"; then
      return 0
    fi
    echo "Detaching $1 failed (attempt $attempt of 5); retrying." >&2
    sleep 3
  done
  attached "$1" || return 0
  hdiutil detach -force "$1"
}
# Attaches an image, retried, and keeps its whole-disk device in $device: the first /dev/diskN that attach prints. A
# compressed image prints its checksum lines first, so the first line is not always the device.
attach() {
  local output line
  output=$(retry hdiutil attach "$@")
  device=""
  while IFS= read -r line; do
    if [[ $line =~ ^(/dev/disk[0-9]+)[[:space:]] ]]; then
      device=${BASH_REMATCH[1]}
      break
    fi
  done <<< "$output"
  if [[ -z $device ]]; then
    echo "hdiutil attach printed no /dev/disk device:" >&2
    echo "$output" >&2
    return 1
  fi
}
# hdiutil on the build runners also answers "Resource busy" for a moment to create, attach or convert, for example right
# after another disk image was detached (#282). Retry such a step, 3 seconds apart; the last failure stops the script.
retry() {
  local attempt
  for attempt in 1 2 3 4; do
    if "$@"; then
      return 0
    fi
    echo "$1 $2 failed (attempt $attempt of 5); retrying." >&2
    sleep 3
  done
  "$@"
}
cleanup() {
  if ((mounted)) && [[ -n "$device" ]]; then
    detach "$device" || true
  fi
  rm -rf "$temporary"
}
trap cleanup EXIT
app="$temporary/USB-helper.app"
resources="$app/Contents/Resources"
mkdir -p "$app/Contents/MacOS" "$resources"
for runtime in osx-arm64 osx-x64; do
  source="$arm64"
  architecture=arm64
  if [[ $runtime == osx-x64 ]]; then
    source="$x64"
    architecture=x86_64
  fi
  apphost="$source/UsbHelper"
  if [[ ! -x $apphost ]]; then
    echo "The $runtime publish output has no executable UsbHelper apphost." >&2
    exit 1
  fi
  lipo "$apphost" -verify_arch "$architecture"
  cp -R "$source" "$resources/$runtime"
done

sed "s/__CORE_VERSION__/$core_version/g" "$script_dir/macos/Info.plist" > "$app/Contents/Info.plist"
plutil -lint "$app/Contents/Info.plist"
cp "$script_dir/../src/UsbHelper.App/Assets/usb-helper.icns" "$resources/usb-helper.icns"
cp "$script_dir/macos/USB-helper" "$app/Contents/MacOS/USB-helper"
chmod +x "$app/Contents/MacOS/USB-helper"
# Ad hoc signature (#449): no Apple account, but a signed bundle makes Gatekeeper offer "Open Anyway" in System Settings
# instead of calling the downloaded app "damaged", which only a Terminal command got past. Every Mach-O file is signed
# first (Apple silicon runs no unsigned code), then the bundle, which seals all its files; no --deep, which Apple
# deprecates for signing. Nothing may change inside the bundle after this. Microsoft's own signature is removed first:
# replacing it compares its secure timestamp with the build machine's clock, and the 10.0.16 runtime's libclrgc.dylib
# failed that check on CI (#705).
while IFS= read -r -d '' file; do
  if file -b "$file" | grep -q '^Mach-O'; then
    codesign --remove-signature "$file" 2>/dev/null || true
    codesign --force --sign - --timestamp=none "$file"
  fi
done < <(find "$resources" -type f -print0)
codesign --force --sign - --timestamp=none "$app"
codesign --verify --deep --strict --verbose=2 "$app"
stage="$temporary/package"
mkdir -p "$stage"
cp -R "$app" "$stage/"
ln -s /Applications "$stage/Applications"
cp "$script_dir/../LICENSE" "$stage/LICENSE.txt"
sed "s/{version}/$version/g" "$script_dir/macos/READ_ME_FIRST.txt" > "$stage/READ_ME_FIRST.txt"

name="usb-helper-$version-macos-universal.dmg"
archive="$output/$name"
# The app icon on the mounted disk (#204): .VolumeIcon.icns in the root, and the custom-icon flag (kHasCustomIcon, 0x0400
# in the Finder flags) on the root folder. The flag can only be set on a mounted, writable disk, so the image is made
# writable first, then compressed.
cp "$script_dir/../src/UsbHelper.App/Assets/usb-helper.icns" "$stage/.VolumeIcon.icns"
# The window (#492): a Retina background (1x and 2x in one TIFF) and a .DS_Store with icon positions, written on the
# mounted disk because the background is referred to by an alias, which needs the file on its volume.
tiffutil -cathidpicheck "$script_dir/macos/background.png" "$script_dir/macos/background@2x.png" -out "$stage/.background.tiff"
python3 -m venv "$temporary/venv"
"$temporary/venv/bin/pip" install --quiet --disable-pip-version-check --require-hashes --no-deps -r "$script_dir/macos/requirements.txt"
writable="$temporary/writable.dmg"
# HFS+, not hdiutil's default APFS (#494): Finder resolves the background's alias only on HFS+.
retry hdiutil create -volname USB-helper -fs HFS+ -srcfolder "$stage" -ov -format UDRW "$writable"
mkdir "$mountpoint"
attach -nobrowse -readwrite -mountpoint "$mountpoint" "$writable"
mounted=1
xattr -wx com.apple.FinderInfo 0000000000000000040000000000000000000000000000000000000000000000 "$mountpoint"
"$temporary/venv/bin/python" "$script_dir/macos/dmg-layout.py" "$mountpoint"
detach "$device"
mounted=0
rm -f "$archive"
retry hdiutil convert "$writable" -format UDZO -ov -o "$archive"
hdiutil verify "$archive"
mkdir -p "$mountpoint" # A detach may remove it.
attach -nobrowse -readonly -mountpoint "$mountpoint" "$archive"
mounted=1
for entry in \
  USB-helper.app/Contents/Info.plist \
  USB-helper.app/Contents/MacOS/USB-helper \
  USB-helper.app/Contents/Resources/usb-helper.icns \
  .VolumeIcon.icns \
  .background.tiff \
  .DS_Store \
  USB-helper.app/Contents/Resources/osx-arm64/UsbHelper \
  USB-helper.app/Contents/Resources/osx-x64/UsbHelper \
  LICENSE.txt \
  READ_ME_FIRST.txt; do
  if [[ ! -e $mountpoint/$entry ]]; then
    echo "The macOS disk image has no $entry." >&2
    exit 1
  fi
done
codesign --verify --deep --strict "$mountpoint/USB-helper.app"
if [[ ! -L $mountpoint/Applications || $(readlink "$mountpoint/Applications") != /Applications ]]; then
  echo "The macOS disk image has no Applications-folder link." >&2
  exit 1
fi
(cd "$output" && shasum -a 256 "$name" > "$name.sha256")
(cd "$output" && shasum -a 256 -c "$name.sha256")
