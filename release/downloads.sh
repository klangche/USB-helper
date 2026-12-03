#!/usr/bin/env bash
# The download count of the README badge (#526): installer downloads (.dmg, .msi, .zip) of every release, also of the
# releases remove-old-betas deleted. GitHub deletes a file's count with its release, so the count of each release about
# to be deleted is saved first. Usage: release/downloads.sh <dir> [tag...]
# Stdin: the releases as the GitHub API lists them (one JSON array). <dir>/downloads.json holds the saved counts; the
# given tags' counts are added to it, each tag once. Writes it back and <dir>/badge.json, a shields.io endpoint badge:
# the saved counts plus the live counts of releases not saved yet.
set -euo pipefail

dir=$1
shift
state=$dir/downloads.json
[ -f "$state" ] || echo '{"saved": {}}' > "$state"

result=$(jq --slurpfile state "$state" '
  def installers: [.assets[] | select(.name | test("\\.(dmg|msi|zip)$")) | .download_count] | add // 0;
  (reduce (.[] | select(.tag_name as $t | $ARGS.positional | index($t))) as $r
    ($state[0].saved; if has($r.tag_name) then . else .[$r.tag_name] = ($r | installers) end)) as $saved
  | {saved: $saved, total: (($saved | add // 0) + ([.[] | select(.tag_name as $t | $saved | has($t) | not) | installers] | add // 0))}
' --args "$@")

jq '{saved}' <<< "$result" > "$state"
jq '{schemaVersion: 1, label: "downloads", message: (.total | tostring), color: "0969da"}' <<< "$result" > "$dir/badge.json"
