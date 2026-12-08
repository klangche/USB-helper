#!/usr/bin/env bash
# Checks release/downloads.sh. Run from the repository root.
set -euo pipefail

failed=0
check() {
  local expected=$1 actual=$2 what=$3
  if [[ $actual != "$expected" ]]; then
    echo "FAIL: $what: expected '$expected', got '$actual'"
    failed=1
  fi
}

dir=$(mktemp -d)
trap 'rm -rf "$dir"' EXIT
release() { printf '{"tag_name": "%s", "assets": [{"name": "a.dmg", "download_count": %s}, {"name": "a.msi", "download_count": %s}, {"name": "a.zip.sha256", "download_count": 50}, {"name": "guide.pdf", "download_count": 50}]}' "$@"; }
run() { release/downloads.sh "$dir" "${@:2}" <<< "$1"; jq -r .message "$dir/badge.json"; }

check 0 "$(run '[]')" "no releases"
check 7 "$(run "[$(release v1.0.0 3 4)]")" "installers only, no .sha256 or .pdf"
check 17 "$(run "[$(release v1.0.0 3 4), $(release v1.1.0-beta.1 4 6)]" v1.1.0-beta.1)" "a saved release still counts"
check 10 "$(jq '.saved["v1.1.0-beta.1"]' "$dir/downloads.json")" "its count is saved"
check 17 "$(run "[$(release v1.0.0 3 4)]")" "the saved count stays when the release is gone"
check 17 "$(run "[$(release v1.0.0 3 4), $(release v1.1.0-beta.1 9 9)]" v1.1.0-beta.1)" "saved once: no double count when a delete failed"
check 21 "$(run "[$(release v1.0.0 5 6)]")" "live counts rise"

if ((failed)); then
  exit 1
fi
echo "downloads.sh: all checks passed"
