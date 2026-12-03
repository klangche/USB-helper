#!/usr/bin/env bash
# Updates the download count on the downloads branch (#526, release/downloads.sh): saves the counts of the given
# release tags, which are about to be deleted, and refreshes badge.json. Usage: release/downloads-update.sh [tag...]
# Run from a checkout with push rights; needs GH_TOKEN and GH_REPO.
set -euo pipefail

work=$(mktemp -d)
trap 'git worktree remove --force "$work"' EXIT
if git fetch -q --depth 1 origin downloads; then
  git worktree add -q --detach "$work" FETCH_HEAD
else
  git worktree add -q --orphan -b downloads "$work"
fi

gh api "repos/$GH_REPO/releases?per_page=100" --paginate \
  --jq '.[] | {tag_name, assets: [.assets[] | {name, download_count}]}' | jq -s . | release/downloads.sh "$work" "$@"
jq -r '"Downloads: \(.message)"' "$work/badge.json"

git -C "$work" add downloads.json badge.json
if git -C "$work" diff --cached --quiet; then
  echo "No change."
  exit 0
fi
git -C "$work" -c user.name='github-actions[bot]' -c user.email='41898282+github-actions[bot]@users.noreply.github.com' \
  commit -q -m "Update download count"
git push -q origin "$(git -C "$work" rev-parse HEAD):refs/heads/downloads"  # from the main checkout: its credentials
