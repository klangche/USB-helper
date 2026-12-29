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

# Partner Center takes at most 1500 characters, and a pasted line break counts as two. If the lines do not all fit,
# they are taken in turn from each section (security first) and the text says that there is more.
more="And more small fixes and improvements."
declare -A all=([new]=${new%$'\n'} [changed]=${changed%$'\n'} [security]=${security%$'\n'}) kept=([new]='' [changed]='' [security]='')

# The Store page drops blank lines and wraps long ones, so every item ends with a full stop to show where it ends.
for key in new changed security; do all[$key]=$(sed '/./{/[.!?]$/!s/$/./}' <<< "${all[$key]}"); done

render() {
  local out='' key title
  for key in new changed security; do
    case $key in new) title="NEW FEATURES" ;; changed) title="CHANGES" ;; *) title="SECURITY AND PRIVACY" ;; esac
    [ -z "${kept[$key]}" ] || out+="$title"$'\n'"${kept[$key]}"$'\n'
  done
  printf '%s' "${out%$'\n\n'}"
}

fits() {
  local LC_ALL=C.UTF-8 text=$1 breaks
  breaks=${text//[!$'\n']/}
  [ $(( ${#text} + ${#breaks} )) -le 1500 ]
}

dropped=''
for ((i = 1; ; i++)); do
  any=''
  for key in security new changed; do
    line=$(sed -n "${i}p" <<< "${all[$key]}")
    [ -n "$line" ] || continue
    any=1 before=${kept[$key]}
    kept[$key]+=$line$'\n'
    fits "$(render)"$'\n\n'"$more" || { kept[$key]=$before; dropped=1; }
  done
  [ -n "$any" ] || break
done

out=$(render)
[ -z "$dropped" ] || out+=$'\n\n'$more
printf '%s\n' "${out:-Small fixes and improvements.}"
