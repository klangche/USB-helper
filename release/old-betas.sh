#!/usr/bin/env bash
# Prints the beta tags vX.Y.Z-beta.N whose version X.Y.Z is at or below the given release vA.B.C, one per line:
# betas a stable release has replaced. Betas of a later version are not printed. No release: prints nothing.
# Stdin: the tag names, one per line. Other tags are ignored.
set -euo pipefail

last=${1#v}
{ grep -E '^v[0-9]+\.[0-9]+\.[0-9]+-beta\.[0-9]+$' || true; } | while read -r tag; do
  version=${tag#v}
  version=${version%-beta.*}
  if [ -n "$last" ] && [ "$(printf '%s\n%s\n' "$version" "$last" | sort -V | tail -n 1)" = "$last" ]; then
    echo "$tag"
  fi
done
