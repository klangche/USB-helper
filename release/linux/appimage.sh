#!/usr/bin/env bash
# Builds USB-helper-linux-ARCH.AppImage, the one file a Linux user downloads, from a published app folder (#1096).
#   release/linux/appimage.sh PUBLISH_FOLDER x64|arm64 OUTPUT_FOLDER
# appimagetool and the runtime are pinned by their SHA-256. The runtime is static: the computer needs fusermount3, no libfuse2.
set -euo pipefail
publish=$1 arch=$2 out=$3
root=$(cd "$(dirname "$0")/../.." && pwd)
case $arch in
  x64) machine=x86_64
    tool_sum=46fdd785094c7f6e545b61afcfb0f3d98d8eab243f644b4b17698c01d06083d1
    runtime_sum=2fca8b443c92510f1483a883f60061ad09b46b978b2631c807cd873a47ec260d ;;
  arm64) machine=aarch64
    tool_sum=04f45ea45b5aa07bb2b071aed9dbf7a5185d3953b11b47358c1311f11ea94a96
    runtime_sum=00cbdfcf917cc6c0ff6d3347d59e0ca1f7f45a6df1a428a0d6d8a78664d87444 ;;
  *) echo "x64 or arm64, not $arch" >&2; exit 1 ;;
esac
stage=$(mktemp -d)
trap 'rm -rf "$stage"' EXIT
fetch() { # fetch URL FILE SHA256
  curl -fsSL --retry 3 --proto '=https' -o "$2" "$1"
  echo "$3  $2" | sha256sum -c --quiet -
}
fetch "https://github.com/AppImage/appimagetool/releases/download/1.9.0/appimagetool-$machine.AppImage" "$stage/appimagetool" "$tool_sum"
fetch "https://github.com/AppImage/type2-runtime/releases/download/20251108/runtime-$machine" "$stage/runtime" "$runtime_sum"
chmod +x "$stage/appimagetool"

dir=$stage/AppDir
mkdir -p "$dir/app" "$out"
cp -a "$publish/." "$dir/app/"
find "$dir" -name '*.pdb' -delete
chmod 755 "$dir/app/UsbHelper"
ln -s app/UsbHelper "$dir/AppRun"
cp "$root/src/UsbHelper.App/Assets/usb-helper.svg" "$dir/"
cp "$root/LICENSE" "$dir/LICENSE.txt"
cat > "$dir/usb-helper.desktop" <<'DESKTOP'
[Desktop Entry]
Type=Application
Name=USB-helper
Comment=Live USB tree and BYOD/BYOM checks
Exec=UsbHelper
Icon=usb-helper
Terminal=false
Categories=Utility;System;
StartupWMClass=UsbHelper
DESKTOP
# The file's own picture in a file manager: a PNG, which thumbnailers read (made by make-icons.sh).
cp "$root/release/linux/usb-helper.png" "$dir/.DirIcon"
image=$out/USB-helper-linux-$arch.AppImage
ARCH=$machine "$stage/appimagetool" --appimage-extract-and-run --no-appstream --runtime-file "$stage/runtime" "$dir" "$image" >&2
chmod 755 "$image"
echo "$image"
