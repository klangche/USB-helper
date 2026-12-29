# Development

The build, the release process and the source layout.

C# on .NET 10, Avalonia for the GUI, YamlDotNet for the database, xUnit for
tests. Builds and releases run on GitHub Actions: every pull request is built
and tested on Windows; a separate macOS workflow also builds and tests it on macOS. Pull requests go to the `dev` branch. When `dev` is
ready, one pull request from `dev` to `main` is merged with a merge commit
(not squash or rebase, so every pull request since the last release stays
visible; `dev` is kept), and that merge is released automatically by
`.github/workflows/release.yml`: `main` only holds released versions.
`release/next-version.sh` picks the version from the titles of all pull
requests merged since the last release (`Fixed:` and `Security:` bump the patch
version, as do `Changed:` and `Removed:`; only `Added:` (new features) bumps the
minor version, a `!` such as `Changed!:` the major version; titles with none of
these prefixes make no release). Versions start at 0.1.0. While the version is
0.x, a `!` bumps only the minor version; a pull request titled
`Release 1.0.0: ...` makes 1.0.0. The workflow then builds the portable zip
and the `.msi` (the starter and the published app's loose files, see [Install](install.md)),
creates the stable tag `vX.Y.Z`, and publishes a GitHub release with notes from
the pull request titles since the last release. Every merge into `dev`
publishes a pre-release (beta) the same way: `vX.Y.Z-beta.N`, where `X.Y.Z` is
the version the next release would get and `N` counts up from 1 for each beta
of it (`release/beta-version.sh`).
Each release and each beta also gets the macOS dmg as an extra asset. A separate job in
`.github/workflows/macos.yml` waits for the release (on `main`) or beta (on `dev`) of the same commit,
builds the dmg with that version and attaches it, so a slow macOS runner never
delays or fails the Windows release; if that job fails, re-run it. A merge that
makes no release or beta gets no dmg: the job ends once the Release workflow has
finished without publishing one. To add the dmg
to an existing release, run that workflow by hand with its tag (for example `v0.7.0`).
Beta tags never count as a release (`release/last-release.sh`).

A pull request's screenshot comment shows only the views that differ from the base branch, before and after, or
"No visible change". Windows is shown open, macOS and Linux folded under it, and a motion clip only when the
animation code changed. Windows and Linux take pictures for every change that can show; the Mac does when its checks
run anyway. A pull request that changes a window or dropdown the pictures do not capture adds it to the capture list
(`.github/actions/screenshot`, `ScreenshotRequest.cs`). `release/screenshots-compare.test.py` checks these rules.

No runner is spent on a change that cannot affect the app: `release/needs-build.sh` reads the changed file names. A pull
request to `dev` runs only the Windows, Mac and Linux checks its files can affect, and a merge into `dev` makes a beta
only when something in the downloads changed since the last one. Docs and Controlroom files start neither. A file the
script does not know builds everything, and so does a release pull request to `main`.
Shared app code gets no Mac check on its pull request: it is tested on the Mac once, after the merge, by the job that
builds the beta's dmg (`macos.yml`), and a failure there leaves that beta without a dmg. A pull request uses a Mac for the
Mac's own files, packages, CI files that build on it, and tests that no beta would run.
Every beta holds all three systems; its notes start with "Affects (app code):" and the systems whose code changed since
the one before, so you know where to test. A newer push to a pull request stops
the older one's runs. When GitHub has no free Mac or other runner it gives up after about 15 minutes, and
`retry-no-runner.yml` queues the job again after one minute (it works from `main` only).

Report files (for maintainers). The Actions secret `USBH_REPORT_KEY` (a base64
32-byte key, made by "Report key: New" in the private keygen repository) is
built into beta and release builds, which then encrypt report and export files
(`ReportSeal.cs`). Builds without it write readable files and cannot open
encrypted ones. To read a report somebody sent:
`python3 tools/open-report.py <file> <report-key.txt>`. Never commit the key here.

Unlock codes (for maintainers). The keys that check unlock codes are Actions
secrets named `USBH_LICENCE_KEY_<id>` (a base64 32-byte key each; ids 0 to 15
are read, the workflows pass 0 and 1). The `GenerateLicenceKeys` target in
`src/UsbHelper.App/UsbHelper.App.csproj` writes them to `LicenceKeys.g.cs` in
`obj/`, which is never committed; without them no code unlocks. The Actions
variable `USBH_FREE_UNLOCK` set to `true` unlocks the extra features for
everyone in betas only ("Unlocked (free beta)"); like key 0 it never reaches
a stable release, so stable releases always need a code. Only the publish
steps get the keys: "Publish app" in `release.yml`, and only on a push (a
beta from `dev`, a release from `main`), and "Publish ARM64 app" and "Publish x64 app" in
`macos.yml`, in the job that builds the release or beta dmg. Pull request
builds never get them. Key 0 is the beta key: it goes only to the beta
publish steps (a push to `dev`, a dmg with a `-beta.N` tag), never to a stable
release, so stable releases need codes with key id 1 or later. Key 1 goes to
betas and releases. A new key id also needs its line in those steps. Codes
are made in the private keygen repository, never here. Never commit a key or
a code, and never put one in an issue, pull request or test.

- `src/UsbHelper.Core`: database, detection interface (`IUsbDetector`), and
  later topology and diagnostics. No GUI or operating-system code.
- `src/UsbHelper.Detection.Windows`: Windows USB detection (SetupAPI and the USB
  hub IOCTLs).
- `src/UsbHelper.App`: the GUI. Run it from source on Windows with
  `dotnet run --project src/UsbHelper.App -f net10.0-windows10.0.19041.0`
  (macOS: `-f net10.0`). It has two builds (#724): the Windows one adds the
  Windows SDK for the Microsoft Store add-on (`Licensing/StorePro`). It reads the database built into
  it from `database/`, which `release/database.sh` fetches from the `database` branch (rebuild after fetching), picks the computer
  profile only when the manufacturer and model reported by Windows match a
  profile exactly, and otherwise lets the user choose. All texts it shows are in
  `src/UsbHelper.App/Resources/Strings.resx`. The update check (`Update/UpdateCheck`,
  `Update/ReleaseVersion`), the verified `.msi` download (`Update/VerifiedDownload`)
  and the popup's model (`ViewModels/UpdateViewModel`) are tested in `tests/UsbHelper.App.Tests`
  against a fake release feed. `release.yml` publishes `<zip>.sha256` with every
  release and beta for the update check.
- `installer/Package.wxs`: the per-user `.msi`, built in `release.yml` with
  WiX Toolset (the `wix` .NET tool, pinned in `.config/dotnet-tools.json`, and
  its UI and Util extensions, pinned in `release/build-msi.ps1`; Windows only).
  It uses the standard minimal setup UI with the "Launch USB-helper" box, and
  starts the app after an install with `LAUNCHAPPONEXIT=1`, which the app's own
  update passes (`Update/MsiInstall.cs`). It packs the
  same files as the zip. Its `UpgradeCode` must never change: it is how a newer
  `.msi` finds the installed one. `release.yml` installs, upgrades and
  uninstalls every `.msi` it builds as a check. `release/msi-version.sh` maps
  release versions to MSI versions, tested by `release/msi-version.test.sh`.
- `src/UsbHelper.App/Assets`: the app icon. `usb-helper.svg` is the source
  every icon is made from, with `usb-helper-small.svg` for 48 pixels and
  smaller; both have named layers for drawing programs. `usb-helper-macos.svg`
  is generated, so do not edit it. After changing a source, run `src/UsbHelper.App/Assets/make-icons.sh` (needs
  `rsvg-convert` from librsvg, ImageMagick's `convert` and `python3`; on Windows
  in WSL) and commit what it writes: the Mac SVG, `usb-helper.ico` (16 to 256
  pixels; the exe icon, which Avalonia also uses for every window),
  `usb-helper.icns` (macOS app and `.dmg`), and the `.msi` pictures and Store
  logos in `installer/`. Linux installs `usb-helper.svg` itself.
- `src/UsbHelper.Starter`: `USB-helper.exe` at the top of the zip and the
  install folder (#130), compiled with NativeAOT (its compiler packages are
  pinned in the project; update both pins together). It starts
  `app\UsbHelper.exe` and shows a message from `Strings.resx` when that is
  missing; tested in `tests/UsbHelper.Starter.Tests`. The app finds the top
  folder as the parent of its `app` folder (`UpdateKinds.TopFolder`).
  `release.yml` starts both the unzipped zip and the installed `.msi` through
  `USB-helper.exe` and waits for the window (`release/start-test.ps1`).
- `src/UsbHelper.Cli`: prints the detected USB tree, to compare with USBView or
  Device Manager ("Devices by connection"). Windows only:
  `dotnet run --project src/UsbHelper.Cli`. Add `-- --watch` to keep running
  and print each change while devices are plugged in or out.

Live updates on Windows: the app listens for USB device events (no polling, no
administrator rights), waits half a second for related events to settle, then
reads again only the hub the device is connected to, including everything
below it. When an event cannot be placed in the known tree (for example a dock
that brings its own USB controller), the whole tree is read again once and
only the differences are reported. A hub or device that Windows removes and
adds again within that wait leaves the tree unchanged; it is reported as
reconnected. Connection errors are reported only when Windows reports them on
the next read; a port error or device problem code that Windows sets without
any device event (for example more than half a second after the device
started) is seen at the next event on that hub. If a read fails, the whole tree
is read again two seconds later, with the events of the failed read.

## Publishing to the Microsoft Store

The Store description is [store-description.txt](store-description.txt), pasted by hand under Store listings >
**Description**. It and the [README](../README.md) say the same: a change to one updates the other in the same
pull request.

The Store submission is manual (Partner Center's API setup was judged too complicated). Every stable
release (a push to `main`) opens an issue "Submit vX to the Microsoft Store" for the owner, from the
`store-reminder` job of `.github/workflows/release.yml`; it links the run whose `msix` artifact is the
package to upload under Partner Center > USB-Helper > Update > Packages. Betas never open one.

The issue also holds the text to paste under Store listings > **What's new in this version**, with a link to
Partner Center. `release/store-changelog.sh` builds it from the fragments in `changes/` added since the
version the Store has (the newest reminder issue closed as completed). A change the user can see adds one
short, plain line to its fragment: `Store: Camera and microphone tests`, or `Store-security: ...` for a
privacy point under Security and privacy. Internal work (CI, Controlroom, repository, screenshots) has none
and stays out of the text.
The text is plain lines with no bullet characters, under the three section headings. Each line ends with a full stop,
because the Store page drops blank lines and wraps long ones.
It is kept within Partner Center's 1500 characters: lines that do not fit are left out, and it then ends with
"And more small fixes and improvements."
