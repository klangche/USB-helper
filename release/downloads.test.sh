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
check 4 "$(run "[$(release v1.0.0 3 4)]")" "installers only; the first download of each file and the screenshot dmg are not counted"
check 0 "$(run "[$(release v0.9.0 1 1)]")" "one download per file is automated: zero, never negative"
check 12 "$(run "[$(release v1.0.0 3 4), $(release v1.1.0-beta.1 4 6)]" v1.1.0-beta.1)" "a saved release still counts; a beta loses only the first download of each file"
check 8 "$(jq '.saved["v1.1.0-beta.1"]' "$dir/downloads.json")" "its count is saved"
check 12 "$(run "[$(release v1.0.0 3 4)]")" "the saved count stays when the release is gone"
check 12 "$(run "[$(release v1.0.0 3 4), $(release v1.1.0-beta.1 9 9)]" v1.1.0-beta.1)" "saved once: no double count when a delete failed"
check 16 "$(run "[$(release v1.0.0 5 6)]")" "live counts rise"

# Counts saved before the rule (sums per release, no "adjusted" mark) are adjusted once: 3 per release, never below 0.
echo '{"saved": {"v0.1.0-beta.1": 3, "v0.1.0-beta.2": 10}}' > "$dir/downloads.json"
check 7 "$(run '[]')" "old saved counts: 3 per release taken off, once"
check 7 "$(run '[]')" "and not again on the next run"
check true "$(jq .adjusted "$dir/downloads.json")" "the state says it is adjusted"

if ((failed)); then
  exit 1
fi
echo "downloads.sh: all checks passed"
