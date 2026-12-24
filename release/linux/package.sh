#!/usr/bin/env bash
# Builds usb-helper-VERSION-linux-ARCH.tar.gz and its .sha256 from a published app folder.
#   release/linux/package.sh PUBLISH_FOLDER VERSION x64|arm64 OUTPUT_FOLDER
set -euo pipefail
publish=$1 version=$2 arch=$3 out=$4
root=$(cd "$(dirname "$0")/../.." && pwd)
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
mkdir -p "$stage/usb-helper" "$out"
cp -a "$publish/." "$stage/usb-helper/"
find "$stage" -name '*.pdb' -delete
cp "$root/src/UsbHelper.App/Assets/usb-helper.svg" "$root/release/linux/install.sh" "$stage/usb-helper/"
cp "$root/LICENSE" "$stage/usb-helper/LICENSE.txt"
chmod 755 "$stage/usb-helper/UsbHelper" "$stage/usb-helper/install.sh"
name=usb-helper-$version-linux-$arch.tar.gz
tar -czf "$out/$name" -C "$stage" --owner=0 --group=0 usb-helper
(cd "$out" && sha256sum "$name" > "$name.sha256")
echo "$out/$name"
