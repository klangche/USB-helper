#!/usr/bin/env bash
# Controlroom: stores screenshots on a store branch (default: screenshots).
#   screenshots-branch.sh fetch DIR          copy the store branch into DIR; prints its commit (empty if none)
#   screenshots-branch.sh put SRC SUBDIR     replace SUBDIR (main, dev, pr/12) with the files in SRC; prints the commit
#   screenshots-branch.sh remove SUBDIR      delete SUBDIR
# Settings (env): STORE_BRANCH (screenshots), KEEP_PRS (30: newest pr/<n> folders kept),
# SCREENSHOTS_REMOTE (default: this repository, authenticated with GH_TOKEN).
# Folders not committed yet count as newest. Retries up to 5 times when another run pushed first. The branch keeps at most
# 100 commits: past that it is squashed to one commit, so it never grows forever.
set -euo pipefail
branch="${STORE_BRANCH:-screenshots}"; keep="${KEEP_PRS:-30}"; depth=100
remote="${SCREENSHOTS_REMOTE:-${GITHUB_SERVER_URL:-https://github.com}/${GITHUB_REPOSITORY:-}.git}"
auth=()
if [ -n "${GH_TOKEN:-}" ] && [ -z "${SCREENSHOTS_REMOTE:-}" ]; then
  auth=(-c "http.extraheader=AUTHORIZATION: basic $(printf 'x-access-token:%s' "$GH_TOKEN" | base64 | tr -d '\n')")
fi
g() { git ${auth[@]+"${auth[@]}"} -c user.name="github-actions[bot]" -c user.email="41898282+github-actions[bot]@users.noreply.github.com" "$@"; }
cmd="${1:-}"; shift || true

open_store() {  # work dir with the store branch checked out (orphan when it does not exist yet)
  work=$(mktemp -d); cd "$work"; git init -q; git remote add origin "$remote"
  if g fetch -q --depth "$depth" origin "$branch" 2>/dev/null; then git checkout -q -B "$branch" FETCH_HEAD
  else git checkout -q --orphan "$branch"; git rm -rfq . 2>/dev/null || true; fi
}

prune_prs() {  # keep the newest $keep pr/<n> folders
  [ -d pr ] || return 0
  for d in pr/*/; do d=${d%/}; t=$(git log -1 --format=%ct -- "$d" 2>/dev/null || true); echo "${t:-9999999999} $d"; done |
    sort -rn | tail -n +"$((keep + 1))" | while read -r _ d; do git rm -rfq "$d"; done
}

case "$cmd" in
  fetch)
    dest="$1"; mkdir -p "$dest"
    if g clone -q --depth 1 --branch "$branch" "$remote" "$dest/.store" 2>/dev/null; then
      git -C "$dest/.store" rev-parse HEAD; shopt -s dotglob
      for f in "$dest/.store"/*; do [ "$(basename "$f")" = .git ] || mv "$f" "$dest/"; done
      rm -rf "$dest/.store"
    fi ;;
  put|remove)
    if [ "$cmd" = put ]; then src=$(cd "$1" && pwd); sub="$2"; shopt -s nullglob; files=("$src"/*); [ "${#files[@]}" -gt 0 ] || { echo "nothing to publish in $src" >&2; exit 1; }; else sub="$1"; fi
    for try in 1 2 3 4 5; do
      open_store
      rm -rf "$sub"
      if [ "$cmd" = put ]; then mkdir -p "$sub"; cp -R "$src"/. "$sub"/; fi
      case "$sub" in pr/*) prune_prs ;; esac
      git add -A
      if git diff --cached --quiet; then git rev-parse -q --verify HEAD || true; exit 0; fi
      g commit -q -m "$cmd $sub"
      force=()
      if [ "$(git rev-list --count HEAD)" -ge "$depth" ]; then  # cap the history
        git checkout -q --orphan squashed; g commit -q -m "screenshots: squashed history"; git branch -M "$branch"; force=(--force)
      fi
      if g push -q ${force[@]+"${force[@]}"} origin "$branch" 2>/dev/null; then git rev-parse HEAD; exit 0; fi
      echo "push raced (attempt $try), retrying" >&2; sleep $((try * 2))
    done
    echo "could not push $branch after 5 attempts" >&2; exit 1 ;;
  *) sed -n '2,10p' "$0"; exit 2 ;;
esac
