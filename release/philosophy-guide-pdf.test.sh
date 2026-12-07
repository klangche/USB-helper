#!/usr/bin/env bash
# Checks release/philosophy-guide-pdf.sh (#438). Run from the repository root; needs pandoc and Chrome or Chromium.
set -euo pipefail
out=$(mktemp -d)
trap 'rm -rf "$out"' EXIT
name=$(release/philosophy-guide-pdf.sh 1.2.3-beta.4 "$out")
if [[ $name != "usb-helper-1.2.3-beta.4-philosophy-guide.pdf" ]]; then
  echo "FAIL: named '$name'"
  exit 1
fi
if [[ $(head -c 5 "$out/$name") != "%PDF-" ]]; then
  echo "FAIL: $name is not a PDF"
  exit 1
fi
if (( $(stat -c %s "$out/$name") < 10000 )); then
  echo "FAIL: $name is only $(stat -c %s "$out/$name") bytes"
  exit 1
fi
if command -v pdftotext >/dev/null; then
  text=$(pdftotext "$out/$name" -)
  for words in "Your USB philosophy in USB-Helper" "v5/guides/.template.yaml"; do
    if [[ $text != *"$words"* ]]; then
      echo "FAIL: $name lacks '$words'"
      exit 1
    fi
  done
fi
echo "philosophy-guide-pdf: ok"
