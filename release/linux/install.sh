#!/usr/bin/env bash
# Installs, updates or removes USB-helper on Linux, for the current user only. No root.
#   install.sh                 newest stable release
#   install.sh --beta          newest release, betas included
#   install.sh --file FILE     a downloaded usb-helper-*-linux-*.tar.gz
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
  if command -v apt-get >/dev/null; then say "  sudo apt install libx11-6 libice6 libsm6 libfontconfig1 libicu-dev pulseaudio-utils"
  elif command -v dnf >/dev/null; then say "  sudo dnf install libX11 libICE libSM fontconfig libicu pulseaudio-utils"
  elif command -v pacman >/dev/null; then say "  sudo pacman -S libx11 libice libsm fontconfig icu libpulse"
  elif command -v zypper >/dev/null; then say "  sudo zypper install libX11-6 libICE6 libSM6 fontconfig libicu pulseaudio-utils"
  else say "  install libX11, libICE, libSM, fontconfig, ICU and pactl with your package manager"; fi
}

check_libraries() {
  local ldconfig libs missing=""
  ldconfig=$(command -v ldconfig || echo /sbin/ldconfig)
  libs=$("$ldconfig" -p 2>/dev/null) || return 0
  for lib in libX11.so.6 libICE.so.6 libSM.so.6 libfontconfig.so.1 libicuuc.so; do
    case $libs in *"$lib"*) ;; *) missing="$missing $lib" ;; esac
  done
  command -v pactl >/dev/null || missing="$missing pactl(volume)"
  if [ -n "$missing" ]; then
    say "Missing on this computer:$missing"
    say "Install with:"
    install_hint
  fi
}

# The .tar.gz of the newest release for this processor; releases are listed newest first. A beta's tag holds "-beta.".
find_url() { # find_url LIST ARCH CHANNEL
  local urls
  urls=$(grep -o "https://github\.com/klangche/USB-helper/releases/download/[^\"]*-linux-$2\.tar\.gz\"" "$1" | tr -d '"' || true)
  [ "$3" = beta ] || urls=$(printf '%s\n' "$urls" | grep -v -- '-beta\.' || true)
  printf '%s\n' "$urls" | head -n 1
}

# Only what this script made: the folder with its marker, and the link and menu entry that point into it.
ours() { [ ! -e "$1" ] || [ -f "$1/$marker" ]; }
our_link() { [ -L "$link" ] && [ "$(readlink "$link")" = "$app/UsbHelper" ]; }
our_entry() { [ -f "$entry" ] && grep -qF "Exec=\"$app/UsbHelper\"" "$entry"; }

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
    local url name
    url=$(find_url "$tmp/releases.json" "$arch" "$channel")
    if [ -z "$url" ]; then
      [ "$channel" = beta ] && fail "no Linux release yet"
      fail "no stable Linux release yet; add --beta for the newest beta"
    fi
    name=${url##*/}
    say "Downloading $name"
    get "$url" "$tmp/$name"
    get "$url.sha256" "$tmp/$name.sha256"
    (cd "$tmp" && sha256sum -c --quiet "$name.sha256") || fail "the download does not match its SHA-256; nothing was installed"
    file=$tmp/$name
  fi

  mkdir "$tmp/unpacked"
  tar -xzf "$file" -C "$tmp/unpacked" || fail "$file cannot be unpacked"
  [ -x "$tmp/unpacked/usb-helper/UsbHelper" ] || fail "$file holds no USB-helper"

  mkdir -p "$data" "$HOME/.local/bin" "${entry%/*}" "${icon%/*}"
  rm -rf "$app.new" "$app.old"
  mkdir "$app.new"
  touch "$app.new/$marker"
  cp -a "$tmp/unpacked/usb-helper/." "$app.new/"
  [ ! -e "$app" ] || mv "$app" "$app.old"
  if ! mv "$app.new" "$app"; then
    [ ! -e "$app.old" ] || mv "$app.old" "$app"
    fail "the new version could not be put in place"
  fi
  rm -rf "$app.old"

  ln -sfn "$app/UsbHelper" "$link"
  cp "$app/usb-helper.svg" "$icon"
  cat > "$entry" <<DESKTOP
[Desktop Entry]
Type=Application
Name=USB-helper
Comment=Live USB tree and BYOD/BYOM checks
Exec="$app/UsbHelper"
Icon=usb-helper
Terminal=false
Categories=Utility;System;
DESKTOP

  say "USB-helper is installed. Start it from your app menu, or with: $link"
  check_libraries
}

main "$@"
