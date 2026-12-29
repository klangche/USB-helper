#!/usr/bin/env bash
# Tests release/needs-build.sh.
set -euo pipefail
cd "$(dirname "$0")"

fail=0
# check "<windows> <mac> <linux> <app>" file...
check() {
  local want=$1 got
  shift
  got=$(printf '%s\n' "$@" | ./needs-build.sh | sed -n '1,4p' | cut -d= -f2 | paste -sd' ')
  if [[ $got != "$want" ]]; then
    echo "FAIL: $*: got '$got', want '$want'"
    fail=1
  fi
}

check "false false false false" README.md docs/usage.md changes/1-x.md AGENTS.md .controlroom/config.json scripts/controlroom.py
check "false false false false" .github/workflows/version.yml release/downloads.sh release/store-changelog.sh
check "true false true true" README.md src/UsbHelper.App/Program.cs
check "true true true true" global.json
check "true true true true" something/new
check "true false true true" src/UsbHelper.App/Resources/notes.md
check "true true true true" .github/workflows/release.yml
check "true true true false" tests/UsbHelper.App.Tests/SubmissionsTests.cs
check "true true true false" design/THEME.md
check "false true false false" docs/install.md
check "true false true false" .github/workflows/ci.yml
check "false true false false" .github/workflows/macos.yml
check "false false true false" .github/workflows/linux.yml
check "false true false true" release/macos/Info.plist
check "true false false true" installer/Package.wxs
check "false false true true" release/linux/install.sh
check "true true false true" installer/Package.wxs release/build-macos-package.sh

# pictures "<shots> <macshots>" file...
pictures() {
  local want=$1 got
  shift
  got=$(printf '%s\n' "$@" | ./needs-build.sh | sed -n '5,6p' | cut -d= -f2 | paste -sd' ')
  if [[ $got != "$want" ]]; then
    echo "FAIL: pictures of $*: got '$got', want '$want'"
    fail=1
  fi
}

pictures "false false" README.md docs/install.md tests/UsbHelper.App.Tests/SubmissionsTests.cs design/THEME.md
pictures "false false" src/UsbHelper.Detection.MacOS/IoKit.cs src/UsbHelper.Cli/Program.cs THIRD-PARTY-NOTICES.txt
pictures "true false" src/UsbHelper.App/MainWindow.axaml src/UsbHelper.Core/Diagnostics/Judge.cs
pictures "true false" .github/workflows/ci.yml
pictures "false true" .github/workflows/macos.yml
pictures "true true" src/UsbHelper.App/MacNativeMenu.cs
pictures "true true" .github/actions/screenshot/action.yml
pictures "true true" global.json

# motions "<names>" file...
motions() {
  local want=$1 got
  shift
  got=$(printf '%s\n' "$@" | ./needs-build.sh | sed -n 's/^motions=//p')
  if [[ $got != "$want" ]]; then
    echo "FAIL: motions of $*: got '$got', want '$want'"
    fail=1
  fi
}

motions none README.md src/UsbHelper.App/ViewModels/MainViewModel.cs src/UsbHelper.Core/Diagnostics/Judge.cs
motions StatusMotion src/UsbHelper.App/StatusMorph.cs
motions PopupMotion src/UsbHelper.App/InAppDialog.cs
motions ScrollMotion src/UsbHelper.App/ScrollBarFade.cs
motions ThemeMotion src/UsbHelper.App/App.axaml.cs
motions PopupMotion,ScrollMotion src/UsbHelper.App/Backdrop.cs src/UsbHelper.App/ScrollBarFade.cs
motions StatusMotion,PopupMotion,ScrollMotion,ThemeMotion src/UsbHelper.App/V2Motion.axaml
motions DemoMotion src/UsbHelper.App/DemoClips.cs

# affects "<systems>" file...
affects() {
  local want=$1 got
  shift
  got=$(printf '%s\n' "$@" | ./needs-build.sh | sed -n 's/^affects=//p')
  if [[ $got != "$want" ]]; then
    echo "FAIL: affects of $*: got '$got', want '$want'"
    fail=1
  fi
}

check "true true true true" src/UsbHelper.Detection.MacOS/IoKit.cs
check "true false true true" src/UsbHelper.Detection.Windows/HubName.cs
check "true false true true" src/UsbHelper.Core/Diagnostics/Judge.cs tests/UsbHelper.App.Tests/SubmissionsTests.cs
check "true true true true" src/UsbHelper.App/MacNativeMenu.cs
check "true true true true" src/UsbHelper.App/UsbHelper.App.csproj
check "true true true true" src/UsbHelper.Core/packages.lock.json
check "true true true false" tests/UsbHelper.Detection.MacOS.Tests/AnyTest.cs
affects "" README.md tests/UsbHelper.App.Tests/SubmissionsTests.cs .github/workflows/ci.yml
affects "Windows" src/UsbHelper.Detection.Windows/HubName.cs README.md
affects "Mac" src/UsbHelper.Detection.MacOS/IoKit.cs
affects "Windows, Linux" installer/Package.wxs release/linux/install.sh
affects "Windows, Mac, Linux" src/UsbHelper.Core/Diagnostics/Judge.cs
affects "Windows, Mac, Linux" something/new

[[ $fail == 0 ]] && echo "needs-build: ok"
exit $fail
