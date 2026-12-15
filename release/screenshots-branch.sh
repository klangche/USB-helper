#!/usr/bin/env bash
# Puts screenshots of a branch or pull request on the screenshots branch, in the folder <dest> (main, dev, pr/<n>).
# "--remove" deletes the folder (a closed pull request). Usage: release/screenshots-branch.sh <dest> <file.png>...
#                                                              release/screenshots-branch.sh --remove <dest>
# Run from a checkout with push rights. Retries when another run pushed first.
set -euo pipefail
remove=0
if [ "${1:-}" = "--remove" ]; then remove=1; shift; fi
[ "$#" -gt 0 ] || { echo "Usage: $0 [--remove] <dest> [file.png...]" >&2; exit 1; }
dest=$1; shift

work=$(mktemp -d)
trap 'git worktree remove --force "$work" 2>/dev/null || true' EXIT
for attempt in 1 2 3 4 5; do
  git worktree remove --force "$work" 2>/dev/null || true
  if git fetch -q --depth 1 origin screenshots; then
    git worktree add -q --detach "$work" FETCH_HEAD
  else
    [ "$remove" = 1 ] && exit 0
    git worktree add -q --orphan -b screenshots "$work"
  fi
  if [ "$remove" = 1 ]; then
    [ -d "$work/$dest" ] || exit 0
    git -C "$work" rm -rq --sparse -- "$dest"
  else
    mkdir -p "$work/$dest"
    cp "$@" "$work/$dest/"
    git -C "$work" add --sparse -- "$dest"
  fi
  if git -C "$work" diff --cached --quiet; then echo "No change."; exit 0; fi
  git -C "$work" -c user.name='github-actions[bot]' -c user.email='41898282+github-actions[bot]@users.noreply.github.com' \
    commit -q -m "Screenshots: $dest${SHA:+ (${SHA:0:7})}"
  if git push -q origin "$(git -C "$work" rev-parse HEAD):refs/heads/screenshots"; then
    git -C "$work" rev-parse HEAD > "${GITHUB_WORKSPACE:-.}/.screenshots-sha" 2>/dev/null || true
    echo "Pushed $dest."; exit 0
  fi
  sleep $((attempt * 3))
done
echo "::error::Could not push to the screenshots branch." >&2
exit 1
