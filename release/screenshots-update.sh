#!/usr/bin/env bash
# Puts the README screenshots (#709) on the screenshots branch: copies the given PNG files to its top level and pushes
# when they changed. Usage: release/screenshots-update.sh <file.png>... Run from a checkout with push rights.
set -euo pipefail
[ "$#" -gt 0 ] || { echo "Usage: $0 <file.png>..." >&2; exit 1; }

work=$(mktemp -d)
trap 'git worktree remove --force "$work"' EXIT
if git fetch -q --depth 1 origin screenshots; then
  git worktree add -q --detach "$work" FETCH_HEAD
else
  git worktree add -q --orphan -b screenshots "$work"
fi

cp "$@" "$work/"
git -C "$work" add -- "${@##*/}"
if git -C "$work" diff --cached --quiet; then
  echo "No change."
  exit 0
fi
git -C "$work" -c user.name='github-actions[bot]' -c user.email='41898282+github-actions[bot]@users.noreply.github.com' \
  commit -q -m "Update README screenshots${TAG:+ ($TAG)}"
git push -q origin "$(git -C "$work" rev-parse HEAD):refs/heads/screenshots"  # from the main checkout: its credentials
echo "Pushed $* to the screenshots branch."
