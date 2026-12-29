#!/usr/bin/env bash
# Prints the paste-ready "What's new in this version" text for the Microsoft Store: what changed from the tag
# given as $1 (the version the Store has now) to HEAD. Only fragments added in changes/ with a `Store:` line
# (or `Store-security:`) are in it, so internal work stays out. `Type: Added` goes under New features,
# `Type: Security` and `Store-security:` under Security and privacy, everything else under Changes. `Store: none` is
# skipped. One plain line per change, no bullet characters: the owner saw them as rows of dots in the Store listing.
set -euo pipefail

prev=$1 new='' changed='' security=''
while IFS= read -r file; do
  type=$(sed -n 's/^Type: *//p' "$file" | head -n 1)
  lines=$(sed -n '/^Store: *none *$/d; s/^Store: *//p' "$file")
  secure=$(sed -n '/^Store-security: *none *$/d; s/^Store-security: *//p' "$file")
  case $type in
    Added) new+=${lines:+$lines$'\n'} ;;
    Security) security+=${lines:+$lines$'\n'} ;;
    *) changed+=${lines:+$lines$'\n'} ;;
  esac
  security+=${secure:+$secure$'\n'}
done < <(git diff --no-renames --diff-filter=A --name-only "$prev" HEAD -- changes | sort -V)

# Dependency updates (Dependabot) have no fragment. Only what ships counts: not tests, not the unshipped Linux project.
packages=$(git diff "$prev" HEAD -- 'src/*.csproj' 'Directory.*.props' ':(exclude)src/*Linux*')
if grep -qE '^\+.*<Package(Reference|Version) ' <<< "$packages"; then
  security+="Updated third-party components"$'\n'
fi

out=''
if [ -n "$new" ]; then out+="NEW FEATURES"$'\n'"$new"$'\n'; fi
if [ -n "$changed" ]; then out+="CHANGES"$'\n'"$changed"$'\n'; fi
if [ -n "$security" ]; then out+="SECURITY AND PRIVACY"$'\n'"$security"; fi
[ -n "$out" ] || out="Small fixes and improvements."
printf '%s\n' "${out%$'\n'}"
