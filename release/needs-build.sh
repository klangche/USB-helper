#!/usr/bin/env bash
# Says what a change needs built, so no runner or beta is spent on files that cannot affect the app.
# Stdin: the changed file names, one per line. Prints:
#   windows=true|false  run the Windows checks of a pull request
#   mac=true|false      run the Mac checks of a pull request: only for the Mac's own files. Shared app code is tested on
#                       the Mac once, after the merge, where macos.yml builds the beta's dmg
#   linux=true|false    run the Linux checks of a pull request, and the Linux screenshots
#   app=true|false      the downloads change, so a push to dev makes a beta (it always holds every system)
#   shots=true|false    the change can show in a pull request's pictures (they use the example setup, not this computer's devices)
#   macshots=true|false it can show on a Mac only (the Mac also takes pictures for shots=true, when its checks run anyway)
#   affects=...         the systems whose app code changed (Windows, Mac, Linux), for the beta's notes; empty when none
#   motions=...         which motions a pull request records (the screenshot action's names, or none)
# A file that no line below knows builds everything.
set -euo pipefail

windows=false mac=false linux=false app=false shots=false macshots=false
status='' popup='' scroll='' theme='' demo=''
forwin='' formac='' forlinux='' mactests=''
while IFS= read -r file || [[ -n $file ]]; do
  # The motions this file can change.
  case $file in
    .github/actions/screenshot/* | .github/workflows/screenshots-publish.yml) status=1 popup=1 scroll=1 theme=1 demo=1 ;;
    src/UsbHelper.App/*)
      case ${file#src/UsbHelper.App/} in *Motion* | *V2Theme*) status=1 popup=1 scroll=1 theme=1 ;; esac
      case ${file#src/UsbHelper.App/} in *Morph* | *DesignShell* | *Glide*) status=1 ;; esac
      case ${file#src/UsbHelper.App/} in *InAppDialog* | *Backdrop*) popup=1 ;; esac
      case ${file#src/UsbHelper.App/} in *ScrollBar*) scroll=1 ;; esac
      case ${file#src/UsbHelper.App/} in DemoClips*) demo=1 ;; esac
      case ${file#src/UsbHelper.App/} in *MainWindow* | App.axaml*) theme=1 ;; esac
      ;;
  esac
  case $file in
    "") ;;
    # Packages and build settings can break one system alone: every system checks them before the merge.
    src/*.csproj | src/*/packages.lock.json) windows=true mac=true linux=true app=true shots=true forwin=1 formac=1 forlinux=1 ;;
    # One system's own projects: built like all app code; the "Affects" line names one system.
    src/UsbHelper.Detection.Windows/* | src/UsbHelper.Starter/*) windows=true linux=true app=true forwin=1 ;;
    src/UsbHelper.Detection.MacOS/*) windows=true mac=true linux=true app=true formac=1 ;;
    src/UsbHelper.Detection.Linux/*) windows=true linux=true app=true forlinux=1 ;;
    # Shipped, but in no picture: the command line and the licence texts.
    src/UsbHelper.Cli/* | LICENSE | THIRD-PARTY-NOTICES.txt) windows=true linux=true app=true forwin=1 formac=1 forlinux=1 ;;
    # The Mac's own parts of the window.
    src/UsbHelper.App/MacNativeMenu.cs | src/UsbHelper.App/Update/MacOs* | src/UsbHelper.App/Assets/example-mac.json) windows=true mac=true linux=true app=true shots=true macshots=true forwin=1 formac=1 forlinux=1 ;;
    # Shipped or built into the app, whatever the file type.
    src/*) windows=true linux=true app=true shots=true forwin=1 formac=1 forlinux=1 ;;
    tests/UsbHelper.Detection.MacOS.Tests/*) windows=true mac=true linux=true ;;
    # Checked by tests, but not part of a download.
    tests/* | design/THEME.md | design/theme-coverage.json | .github/ISSUE_TEMPLATE/*) windows=true linux=true mactests=1 ;;
    # The Mac package test reads it.
    docs/install.md) mac=true ;;
    # Docs and Controlroom.
    *.md | docs/* | changes/* | .claude/* | .controlroom/* | .controlroom.lock | .repo-starter.lock.migrated | .gitignore | design/palette.py | scripts/*) ;;
    # CI: a changed build job is tried; only release.yml changes what a beta holds.
    .github/workflows/release.yml) windows=true mac=true linux=true app=true forwin=1 formac=1 forlinux=1 ;;
    .github/workflows/ci.yml) windows=true linux=true shots=true ;;
    .github/workflows/macos.yml) mac=true macshots=true ;;
    .github/workflows/linux.yml | .github/workflows/linux-screenshots.yml) linux=true ;;
    .github/workflows/screenshots-publish.yml | .github/actions/*) windows=true mac=true linux=true shots=true macshots=true ;;
    release/needs-build*) windows=true mac=true linux=true ;;
    .github/*) ;;
    release/screenshots-* | release/downloads* | release/version-list* | release/old-betas* | release/store-changelog* | release/check-shadow.py) ;;
    # One system only.
    release/linux/*) linux=true app=true forlinux=1 ;;
    release/macos/* | release/build-macos-package.sh | release/macos-package.test.sh | release/dmg-screenshot.sh) mac=true app=true formac=1 ;;
    installer/* | release/*.ps1 | release/READ_ME_FIRST.txt | release/msi-version*) windows=true app=true forwin=1 ;;
    *) windows=true mac=true linux=true app=true shots=true macshots=true forwin=1 formac=1 forlinux=1 ;;
  esac
done

# Without a beta nothing tests these on the Mac after the merge, so the pull request does.
if [[ $mactests && $app == false ]]; then mac=true; fi

motions=${status:+StatusMotion,}${popup:+PopupMotion,}${scroll:+ScrollMotion,}${theme:+ThemeMotion,}${demo:+DemoMotion,}
motions=${motions%,}
affects=${forwin:+Windows, }${formac:+Mac, }${forlinux:+Linux, }
affects=${affects%, }
printf 'windows=%s\nmac=%s\nlinux=%s\napp=%s\nshots=%s\nmacshots=%s\nmotions=%s\naffects=%s\n' "$windows" "$mac" "$linux" "$app" "$shots" "$macshots" "${motions:-none}" "$affects"
