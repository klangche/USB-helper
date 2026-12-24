#!/usr/bin/env bash
# Says what a change needs built, so no runner or beta is spent on files that cannot affect the app.
# Stdin: the changed file names, one per line. Prints:
#   windows=true|false  run the Windows checks of a pull request
#   mac=true|false      run the Mac checks of a pull request
#   linux=true|false    run the Linux checks of a pull request, and the Linux screenshots
#   app=true|false      the downloads change, so a push to dev makes a beta (it always holds every system)
# A file that no line below knows builds everything.
set -euo pipefail

windows=false mac=false linux=false app=false
while IFS= read -r file || [[ -n $file ]]; do
  case $file in
    "") ;;
    # Shipped or built into the app, whatever the file type.
    src/* | LICENSE | THIRD-PARTY-NOTICES.txt) windows=true mac=true linux=true app=true ;;
    # Checked by tests, but not part of a download.
    tests/* | design/THEME.md | design/theme-coverage.json | .github/ISSUE_TEMPLATE/*) windows=true mac=true linux=true ;;
    # The Mac package test reads it.
    docs/install.md) mac=true ;;
    # Docs and Controlroom.
    *.md | docs/* | changes/* | .claude/* | .controlroom/* | .controlroom.lock | .repo-starter.lock.migrated | .gitignore | design/palette.py | scripts/*) ;;
    # CI: a changed build job is tried; only release.yml changes what a beta holds.
    .github/workflows/release.yml) windows=true mac=true linux=true app=true ;;
    .github/workflows/ci.yml) windows=true ;;
    .github/workflows/macos.yml) mac=true ;;
    .github/workflows/linux.yml | .github/workflows/linux-screenshots.yml) linux=true ;;
    .github/workflows/screenshots-publish.yml | .github/actions/* | release/needs-build*) windows=true mac=true linux=true ;;
    .github/*) ;;
    release/screenshots-* | release/downloads* | release/old-betas* | release/store-changelog* | release/check-shadow.py) ;;
    # One system only.
    release/linux/*) linux=true app=true ;;
    release/macos/* | release/build-macos-package.sh | release/macos-package.test.sh | release/dmg-screenshot.sh) mac=true app=true ;;
    installer/* | release/*.ps1 | release/READ_ME_FIRST.txt | release/msi-version*) windows=true app=true ;;
    *) windows=true mac=true linux=true app=true ;;
  esac
done

printf 'windows=%s\nmac=%s\nlinux=%s\napp=%s\n' "$windows" "$mac" "$linux" "$app"
