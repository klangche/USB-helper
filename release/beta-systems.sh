#!/usr/bin/env bash
# Prints the systems a beta must be built for, such as "Windows, Linux": those whose app code changed since the newest
# release that holds their file. A beta whose Mac file failed is so caught up by the next one, and no system is left on
# old code. The app offers a beta only when it has the file for that system, so the others stay on their last one.
# Stdin: the releases, newest first, one per line: the tag, then the names of its files.
# Run in a checkout of the commit to build, with all tags. A system with no earlier file is built.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd)
releases=$(cat)
systems=()
for pair in 'Windows .msi' 'Mac -macos-universal.dmg' 'Linux -linux-x64.AppImage -linux-arm64.AppImage'; do
  read -r system endings <<<"$pair"
  # Each file a system needs: the oldest of their newest releases, so one missing processor is caught up too.
  since=''
  for ending in $endings; do
    # awk reads to the end: had it stopped early, printf could die of SIGPIPE and pipefail fail the step.
    found=$(printf '%s\n' "$releases" | awk -v end="$ending" \
      '{ for (i = 2; i <= NF; i++) if (!found && substr($i, length($i) - length(end) + 1) == end) { print NR, $1; found = 1 } }')
    if [[ -z $found ]]; then
      since=''
      break
    fi
    if [[ -z $since || ${found%% *} -gt ${since%% *} ]]; then since=$found; fi
  done
  since=${since#* }
  if [[ -n $since ]]; then
    changed=$(git diff --no-renames --name-only "$since" HEAD)
    affects=$(printf '%s\n' "$changed" | "$here/needs-build.sh" | sed -n 's/^affects=//p')
    [[ $affects == *"$system"* ]] || continue
  fi
  systems+=("$system")
done
# Nothing differs from any system's last file (a change was taken back): build all rather than an empty beta.
((${#systems[@]})) || systems=(Windows Mac Linux)
list=$(printf '%s, ' "${systems[@]}")
echo "${list%, }"
