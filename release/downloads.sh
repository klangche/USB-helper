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
[ -f "$state" ] || echo '{"saved": {}, "adjusted": true}' > "$state"

# Honest count (#526 follow-up): the first download of every installer file of every release is automated (a scanner
# or mirror fetches each file right after publishing, in 288 of 288 deleted betas), so it is not counted. Stable
# releases lose one more dmg download: the screenshot workflow downloads it (screenshots.yml). Saved counts are saved
# already adjusted. The counts saved before this rule were sums per release: they are adjusted once, assuming the
# three installers (dmg, msi, zip) of a release, minus 3 each; "adjusted" marks that this was done.
result=$(jq --slurpfile state "$state" '
  def counted($t): [.assets[] | select(.name | test("\\.(dmg|msi|zip)$"))
    | ((.download_count - 1 | if . < 0 then 0 else . end)
       - (if (.name | endswith(".dmg")) and (($t | contains("-")) | not) then 1 else 0 end)
       | if . < 0 then 0 else . end)] | add // 0;
  ($state[0] | if .adjusted then .saved else .saved | map_values(. - 3 | if . < 0 then 0 else . end) end) as $old
  | (reduce (.[] | select(.tag_name as $t | $ARGS.positional | index($t))) as $r
    ($old; if has($r.tag_name) then . else .[$r.tag_name] = ($r | counted($r.tag_name)) end)) as $saved
  | {saved: $saved, total: (($saved | add // 0) + ([.[] | select(.tag_name as $t | $saved | has($t) | not) | counted(.tag_name)] | add // 0))}
' --args "$@")

jq '{saved, adjusted: true}' <<< "$result" > "$state"
jq '{schemaVersion: 1, label: "downloads", message: (.total | tostring), color: "0969da"}' <<< "$result" > "$dir/badge.json"
