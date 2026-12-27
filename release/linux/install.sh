#!/usr/bin/env bash
# Installs, updates or removes USB-helper on Linux, for the current user only. No root.
#   install.sh                 newest stable release
#   install.sh --beta          newest release, betas included
#   install.sh --file FILE     a downloaded USB-helper-linux-*.AppImage
#   install.sh --uninstall     remove the app (--purge also removes your settings)
set -euo pipefail

releases_url="https://api.github.com/repos/klangche/USB-helper/releases?per_page=100"
releases_url_latest="https://api.github.com/repos/klangche/USB-helper/releases/latest"

say() { printf '%s\n' "$*"; }
fail() { printf 'USB-helper: %s\n' "$*" >&2; exit 1; }

get() { # get URL FILE
  if command -v curl >/dev/null; then curl -fsSL --proto '=https' -o "$2" "$1"
  elif command -v wget >/dev/null; then wget -q --https-only -O "$2" "$1"
  else fail "curl or wget is needed"; fi
}

install_hint() {
  if command -v apt-get >/dev/null; then say "  sudo apt install libx11-6 libice6 libsm6 libfontconfig1 libicu-dev pulseaudio-utils fuse3"
  elif command -v dnf >/dev/null; then say "  sudo dnf install libX11 libICE libSM fontconfig libicu pulseaudio-utils fuse3"
  elif command -v pacman >/dev/null; then say "  sudo pacman -S libx11 libice libsm fontconfig icu libpulse fuse3"
  elif command -v zypper >/dev/null; then say "  sudo zypper install libX11-6 libICE6 libSM6 fontconfig libicu pulseaudio-utils fuse3"
  else say "  install libX11, libICE, libSM, fontconfig, ICU, fuse3 and pactl with your package manager"; fi
}

check_libraries() {
  local ldconfig libs missing=""
  ldconfig=$(command -v ldconfig || echo /sbin/ldconfig)
  libs=$("$ldconfig" -p 2>/dev/null) || return 0
  for lib in libX11.so.6 libICE.so.6 libSM.so.6 libfontconfig.so.1 libicuuc.so; do
    case $libs in *"$lib"*) ;; *) missing="$missing $lib" ;; esac
  done
  command -v pactl >/dev/null || missing="$missing pactl(volume)"
  command -v fusermount3 >/dev/null || missing="$missing fusermount3"
  if [ -n "$missing" ]; then
    say "Missing on this computer:$missing"
    say "Install with:"
    install_hint
  fi
}

# The AppImage of the newest release for this processor, as "SHA256 URL"; releases are listed newest first. A beta's tag
# holds "-beta.". The SHA-256 is the one GitHub lists for the file, just before its address. awk reads to the end: had it
# stopped at the first match, grep would fail on the closed pipe and end the script.
find_asset() { # find_asset LIST ARCH CHANNEL
  grep -oE '"digest": *(null|"sha256:[0-9a-f]{64}")|"browser_download_url": *"[^"]*"' "$1" |
    awk -F'"' -v name="/USB-helper-linux-$2.AppImage" -v channel="$3" '
      $2 == "digest" { sum = $4; sub(/^sha256:/, "", sum) }
      $2 == "browser_download_url" {
        if (!done && sum != "" && index($4, "https://github.com/klangche/USB-helper/releases/download/") == 1 &&
            substr($4, length($4) - length(name) + 1) == name && (channel == "beta" || index($4, "-beta.") == 0)) { print sum, $4; done = 1 }
        sum = ""
      }'
}

# Only what this script made: the folder with its marker, and the link and menu entry that point into it.
ours() { [ ! -e "$1" ] || [ -f "$1/$marker" ]; }
our_link() { [ -L "$link" ] && case $(readlink "$link") in "$app/USB-helper.AppImage" | "$app/UsbHelper") true ;; *) false ;; esac; }
# The app writes an entry of its own when a downloaded AppImage is started (its line below); that one is ours too.
our_entry() { [ -f "$entry" ] && grep -qF -e "Exec=\"$app/USB-helper.AppImage\"" -e "Exec=\"$app/UsbHelper\"" -e "X-USB-helper-Added=app" "$entry"; }

# Makes a running desktop read the menu entry and icon again: a changed theme folder time for the icon, and the entry
# database where the computer has the tool. Neither is needed for the app to work, so a failure is ignored.
refresh_menu() {
  touch "$data/icons/hicolor" 2>/dev/null || true
  if command -v update-desktop-database >/dev/null; then update-desktop-database -q "$data/applications" 2>/dev/null || true; fi
}

uninstall() {
  local folder found=0
  for folder in "$app" "$app.new" "$app.old"; do
    ours "$folder" || fail "$folder was not made by this script; remove it by hand"
    [ ! -e "$folder" ] || found=1
  done
  if our_link; then rm -f "$link"; found=1; fi
  if our_entry; then rm -f "$entry" "$icon"; found=1; fi
  rm -rf "$app" "$app.new" "$app.old"
  [ "$found" = 0 ] || rm -rf "$data/USB-helper-installer"
  if [ "$purge" = 1 ]; then rm -rf "$config/USB-helper"; say "USB-helper and its settings are removed."
  elif [ "$found" = 0 ]; then say "USB-helper is not installed; nothing was removed."
  else say "USB-helper is removed. Your settings stay in $config/USB-helper (--purge removes them)."; fi
}

main() {
  local channel=stable file="" remove=0 purge=0
  while [ $# -gt 0 ]; do
    case $1 in
      --beta) channel=beta ;;
      --file) [ $# -gt 1 ] || fail "--file needs a path"; file=$2; shift ;;
      --uninstall) remove=1 ;;
      --purge) remove=1; purge=1 ;;
      *) fail "unknown option $1" ;;
    esac
    shift
  done

  [ "$(uname -s)" = Linux ] || fail "this script is for Linux"
  [ "$(id -u)" != 0 ] || fail "run it as yourself, not with sudo"
  data=${XDG_DATA_HOME:-$HOME/.local/share}
  config=${XDG_CONFIG_HOME:-$HOME/.config}
  app=$data/usb-helper
  marker=.installed-by-script
  link=$HOME/.local/bin/usb-helper
  entry=$data/applications/usb-helper.desktop
  icon=$data/icons/hicolor/scalable/apps/usb-helper.svg

  if [ "$remove" = 1 ]; then uninstall; return; fi

  local arch
  case $(uname -m) in
    x86_64) arch=x64 ;;
    aarch64 | arm64) arch=arm64 ;;
    *) fail "no build for $(uname -m); only 64-bit Intel/AMD and ARM" ;;
  esac
  local folder
  for folder in "$app" "$app.new" "$app.old"; do
    ours "$folder" || fail "$folder exists and was not made by this script"
  done
  if { [ -e "$link" ] || [ -L "$link" ]; } && ! our_link; then fail "$link exists and was not made by this script"; fi
  if [ -e "$entry" ] && ! our_entry; then fail "$entry exists and was not made by this script"; fi

  tmp=$(mktemp -d)
  trap 'rm -rf "$tmp"' EXIT
  if [ -z "$file" ]; then
    command -v sha256sum >/dev/null || fail "sha256sum is needed"
    get "$releases_url" "$tmp/releases.json" || fail "could not reach GitHub"
    # The newest stable release can be older than the newest 100 releases; a 404 means there is none.
    if [ "$channel" = stable ] && get "$releases_url_latest" "$tmp/latest.json" 2>/dev/null; then
      cat "$tmp/latest.json" >> "$tmp/releases.json"
    fi
    local found sum url name
    found=$(find_asset "$tmp/releases.json" "$arch" "$channel")
    if [ -z "$found" ]; then
      [ "$channel" = beta ] && fail "no Linux release yet"
      fail "no stable Linux release yet; add --beta for the newest beta"
    fi
    sum=${found%% *} url=${found#* }
    name=${url##*/}
    say "Downloading $name"
    get "$url" "$tmp/$name"
    echo "$sum  $tmp/$name" | sha256sum -c --quiet - || fail "the download does not match its SHA-256; nothing was installed"
    file=$tmp/$name
  fi

  # The icon comes out of the AppImage itself; this also shows that the file is one and runs on this processor.
  cp "$file" "$tmp/USB-helper.AppImage"
  chmod 755 "$tmp/USB-helper.AppImage"
  (cd "$tmp" && ./USB-helper.AppImage --appimage-extract usb-helper.svg >/dev/null 2>&1) || true
  [ -f "$tmp/squashfs-root/usb-helper.svg" ] || fail "$file is not a USB-helper AppImage for this computer"

  mkdir -p "$data" "$HOME/.local/bin" "${entry%/*}" "${icon%/*}"
  rm -rf "$app.new" "$app.old"
  mkdir "$app.new"
  touch "$app.new/$marker"
  cp "$tmp/USB-helper.AppImage" "$app.new/"
  [ ! -e "$app" ] || mv "$app" "$app.old"
  if ! mv "$app.new" "$app"; then
    [ ! -e "$app.old" ] || mv "$app.old" "$app"
    fail "the new version could not be put in place"
  fi
  rm -rf "$app.old"

  ln -sfn "$app/USB-helper.AppImage" "$link"
  cp "$tmp/squashfs-root/usb-helper.svg" "$icon"
  # Written beside and renamed over: a desktop that is running notices a replaced file more surely than a rewritten one.
  cat > "$entry.new" <<DESKTOP
[Desktop Entry]
Type=Application
Name=USB-helper
Comment=Live USB tree and BYOD/BYOM checks
Exec="$app/USB-helper.AppImage"
Icon=usb-helper
Terminal=false
Categories=Utility;System;
StartupWMClass=UsbHelper
DESKTOP
  mv -f "$entry.new" "$entry"
  refresh_menu

  say "USB-helper is installed. Start it from your app menu, or with: $link"
  check_libraries
}

main "$@"
