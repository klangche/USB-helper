#!/usr/bin/env bash
# The manufacturer guide as a PDF for the release (#438): docs/philosophy-guide.md through pandoc to HTML, printed
# by a headless Chrome or Chromium. Usage: release/philosophy-guide-pdf.sh <version> [output folder]. Prints the file name.
# Needs pandoc; the browser is $CHROME, or google-chrome, chromium or chromium-browser on the PATH.
set -euo pipefail
version=${1:?usage: philosophy-guide-pdf.sh <version> [output folder]}
out=${2:-.}
cd "$(dirname "$0")/.."
browser=${CHROME:-$(command -v google-chrome || command -v chromium || command -v chromium-browser || true)}
if [ -z "$browser" ]; then
  echo "No Chrome or Chromium found: set CHROME." >&2
  exit 1
fi
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
pandoc docs/philosophy-guide.md --standalone --metadata pagetitle="USB-Helper $version: your USB philosophy" \
  --variable maxwidth=44em -o "$work/guide.html"
mkdir -p "$out"
name="usb-helper-$version-philosophy-guide.pdf"
"$browser" --headless --no-sandbox --disable-gpu --no-pdf-header-footer --print-to-pdf="$(cd "$out" && pwd)/$name" \
  "file://$work/guide.html" >/dev/null 2>&1
test -s "$out/$name"
echo "$name"
