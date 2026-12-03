#!/usr/bin/env bash
# Checks release/old-betas.sh. Run from the repository root.
set -euo pipefail

failed=0
check() {
  local expected=$1 actual=$2 what=$3
  if [[ $actual != "$expected" ]]; then
    echo "FAIL: $what: expected '$expected', got '$actual'"
    failed=1
  fi
}

old() { printf '%s' "$2" | release/old-betas.sh "$1"; }

check "" "$(old '' $'v0.1.0-beta.1\n')" "no release yet: no beta is old"
check "" "$(old v0.1.0 '')" "no tags"
check $'v0.2.0-beta.1\nv0.2.0-beta.2' "$(old v0.2.0 $'v0.1.0\nv0.2.0-beta.1\nv0.2.0-beta.2\nv0.2.0\n')" "betas of the released version"
check "" "$(old v0.10.0 $'v0.10.0\nv0.11.0-beta.1\nv0.11.0-beta.55\n')" "betas of the next version stay"
check "v0.9.0-beta.3" "$(old v0.10.0 $'v0.9.0-beta.3\nv0.11.0-beta.1\n')" "older lines, by version not by text"
check "v0.7.1-beta.1" "$(old v0.7.1 $'v0.7.1-beta.1\nv0.7.2-beta.1\n')" "patch betas above the release stay"
check "" "$(old v0.2.0 $'v0.1.0\nmacos-trial\nv0.2.0-beta.1x\n')" "other tags are ignored"

if ((failed)); then
  exit 1
fi
echo "old-betas.sh: all checks passed"
