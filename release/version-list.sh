#!/usr/bin/env bash
# Writes releases.json to the versions branch: the published releases as the GitHub API lists them, cut to what the
# app's update check reads (#1404). The app fetches it from raw.githubusercontent.com, which does not count against the
# API's hourly limit. The branch is one commit, replaced each time. Several workflows can run this at once, so the push
# only replaces the commit seen before the releases were listed; otherwise it lists them again.
# Run from a checkout with push rights; needs GH_TOKEN and GH_REPO.
set -euo pipefail

work=$(mktemp -d)
trap 'git worktree remove --force "$work"; git branch -q -D versions-new 2>/dev/null || true' EXIT
git worktree add -q --orphan -b versions-new "$work"

for _ in 1 2 3 4 5; do
  seen=$(git ls-remote origin refs/heads/versions | cut -f1)

  gh api "repos/$GH_REPO/releases?per_page=100" --paginate \
    --jq '.[] | select(.draft | not) | {tag_name, draft, prerelease, assets: [.assets[] | {name, browser_download_url, digest}]}' \
    | jq -s -c . > "$work/releases.json"
  # An empty list is a failed answer, never a reason to empty the file.
  jq -e 'length > 0' "$work/releases.json" > /dev/null

  git -C "$work" add releases.json
  # A new root commit each time, also on a retry.
  commit=$(git -C "$work" -c user.name='github-actions[bot]' -c user.email='41898282+github-actions[bot]@users.noreply.github.com' \
    commit-tree "$(git -C "$work" write-tree)" -m "Update the version list")
  # From the main checkout: its credentials.
  if git push -q --force-with-lease="refs/heads/versions:$seen" origin "$commit:refs/heads/versions"; then
    exit 0
  fi
  echo "The versions branch changed meanwhile: listing the releases again."
done
echo "The version list could not be written." >&2
exit 1
