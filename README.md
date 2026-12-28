<div align="center">

<img src="src/UsbHelper.App/Assets/usb-helper-macos.svg" alt="USB-helper" width="112" height="112">

# USB-helper

**USB tree viewer and USB topology checker for Windows and macOS.**

See every USB hub, dock, device and display on a computer as a live USB tree,
with hub count, USB tiers and hubs in front of each device, even hubs hidden
inside products like video bars. USB-helper checks the setup against the limits
of the computer, the operating system and the chosen manufacturer guide, and
shows what is within limits and what is not.

Simulate other computers to see how the same setup would do on another laptop,
or exclude this computer and judge the setup by operating system and chip only.
Made for troubleshooting USB-C docks, hubs, active cables, cameras and displays
in meeting rooms and BYOD/BYOM setups (bring your own device / meeting).

[![Latest release](https://img.shields.io/github/v/release/klangche/USB-helper?sort=semver&display_name=tag&label=release&color=2ea44f)](https://github.com/klangche/USB-helper/releases/latest)
[![Latest beta](https://img.shields.io/github/v/release/klangche/USB-helper?include_prereleases&sort=semver&display_name=tag&label=beta&color=8957e5)](https://github.com/klangche/USB-helper/releases)
[![Release build](https://img.shields.io/github/actions/workflow/status/klangche/USB-helper/release.yml?label=release%20build&logo=githubactions&logoColor=white)](https://github.com/klangche/USB-helper/actions/workflows/release.yml)
[![Downloads](https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2Fklangche%2FUSB-helper%2Fdownloads%2Fbadge.json)](https://github.com/klangche/USB-helper/releases)
<br>
[![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20macOS-lightgrey)](#platforms)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Last commit](https://img.shields.io/github/last-commit/klangche/USB-helper/dev?label=last%20commit)](https://github.com/klangche/USB-helper/commits/dev)
[![License: MPL-2.0](https://img.shields.io/github/license/klangche/USB-helper?color=blue)](LICENSE)

<a href="https://apps.microsoft.com/detail/9NN2Q52KGX2H"><img src="https://get.microsoft.com/images/en-us%20dark.svg" alt="Get it from Microsoft" width="200"></a>

[Download](https://github.com/klangche/USB-helper/releases/latest) ·
[Documentation](docs/usage.md) ·
[Hardware database](docs/database.md) ·
[Report an issue](https://github.com/klangche/USB-helper/issues/new/choose)

</div>

---

## Overview

USB-helper recognises the computer model by itself (Windows: manufacturer and
model; macOS: the model identifier such as `MacBookPro18,2`) and judges the
setup by that model's profile from a reviewed, cited hardware database: how
many hubs, how deep the tiers, and how many displays.

<!-- The image paths below: "dev/" on the dev branch, "main/" on main. The "readme-pictures" check fails a pull request to main that still has "dev/". -->
<p align="center"><img src="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/macos-light-demomotion.webp" alt="USB-helper on macOS: systems unticked, this computer measured, the status panel opening and the tree folding"><br>
<sub>macOS: <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/macos-light-demomotion.webp">Light</a> · <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/macos-dark-demomotion.webp">Dark</a> (clips)</sub></p>

<table>
  <tr>
    <td align="center"><img src="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/windows-light-demomotion.webp" alt="USB-helper on Windows, going through the pages in the side menu"><br>
      <sub>Windows: <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/windows-light-demomotion.webp">Light</a> · <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/windows-dark-demomotion.webp">Dark</a> (clips)</sub></td>
    <td align="center"><img src="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/linux-light-demomotion.webp" alt="USB-helper on Linux (beta): the Tests page, preview and duration test"><br>
      <sub>Linux (beta): <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/linux-light-demomotion.webp">Light</a> · <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/linux-dark-demomotion.webp">Dark</a> (clips)</sub></td>
  </tr>
</table>

The app follows the system's dark or light mode; each clip above is there in both. CI records them
from the latest `main`, so they show the released app. The setup in them is an example, not the CI machine: the same desk on every system (a USB4 dock with a webcam, a capture card, a
USB audio interface and a Bluetooth headset transmitter), on a MacBook Pro 16 for macOS and an ASUS ExpertBook for Windows.

## Features

| | |
|---|---|
| **Live USB tree** | Controllers, hubs, occupied ports and devices, updated on every plug and unplug without rebuilding the tree. |
| **Follows what you plug in** | The busiest controller is opened and selected; a dock or hub plugged in later takes over until you pick something yourself. Refresh starts following again. |
| **Counts per USB bus** | Hubs per bus (USB 2, USB 3, USB 4), devices and deepest tier, e.g. *Hubs: 4 (3+1+0), devices: 7, deepest tier: 4*. The two halves of a USB 3 hub are kept apart. Every hub and device shows its own tier and the hubs in front of it. |
| **Checks against limits** | Hub count, tier depth and recommended tiers per model and platform, each line coloured by [status](#status-colours). A device that is not within limits colours its path up to the computer. |
| **Displays** | Each active monitor and its output type, monitors inside USB-C hubs, DisplayLink adapters, display-count and MST checks. |
| **Active cables** | Cables the OS cannot see can be marked (*+2 hubs*, *+1 tier*) and count in every check. |
| **Honest results** | Detected facts, verified database facts, predicted risks and unknowns are kept apart. Unknown is never replaced by a guess. Speeds are shown as facts and never change a rating. |
| **Aliveness strip** | A thin live line at the bottom of the window shows that the app is watching: its height and colour follow the result, plugs and log lines mark it, and it stops when USB changes cannot be followed. See [usage](docs/usage.md#aliveness-strip). |
| **Log and exports** | A timed event log, the tree as text, and a setup export without serial numbers: PDF report, log, setup JSON, tree, screenshot; one part alone or several as a zip. |

### Status colours

| Colour | Label | When |
|---|---|---|
| Green | Within limits | Within every limit of the philosophy, no observed fault |
| Orange | Above recommendation | Above a `recommended` value |
| Orange | Reconnected | Unplugged and back in this session, with its time |
| Purple | Exceeds limit | Above a `max` value (predicted) |
| Purple | Fault observed | The operating system reports an error on the port or device |
| Red | Missing | Seen earlier in this session, no longer present |
| Grey | Not enough evidence | No profile, a limit not defined, or a count that is incomplete |

### Unlocked features

A code from the project owner, for one email address, unlocks:

- **Company branding**: a name and logo (SVG, PNG or WebP, cropped to 3:1,
  transparency kept) in the top bar and the PDF report; the name also in the
  exports.
- **PDF report**: Export > PDF report saves a *USB setup report* for a room:
  summary, USB tree, results per profile, displays and findings.
- **Beta updates**. Without a code the app gets stable releases only.

## Platforms

| Platform | Package | Notes |
|---|---|---|
| **Windows x64** | [Microsoft Store](https://apps.microsoft.com/detail/9NN2Q52KGX2H), `.msi` (per user) or portable `.zip` | No administrator rights. Also runs on Windows 11 on ARM through emulation. |
| **macOS** | Universal `.dmg` with every release and beta | Apple silicon and Intel. Signed ad hoc (no paid Apple developer account yet), so the first start needs [one Terminal command](#first-install-on-macos). |
| **Linux (beta)** | `.AppImage` for Intel/AMD and ARM (64-bit) | A first version, see [Linux (beta)](#linux-beta). |

## Install

Download from the [releases page](https://github.com/klangche/USB-helper/releases).
The downloads badge counts GitHub installer downloads (.msi, .zip, .dmg) of stable releases and betas. It leaves out the
first download of every file, which automated scanners make right after publishing, and our own screenshot job. That
is an estimate: GitHub does not say who downloads. Microsoft Store installs are not included.


- **Windows, Microsoft Store**: [get it from the Store](https://apps.microsoft.com/detail/9NN2Q52KGX2H).
  The Store signs the app and updates it, so it also runs with Smart App
  Control on. Stable releases only; betas stay on GitHub.
  Pictures of the Windows app for the Store listing (2560x1440): [Tree](https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/windows-light-tree.png) ·
  [Status](https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/windows-light-status.png) ·
  [Welcome guide](https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/windows-light-welcome.png) ·
  [Tree, dark](https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/windows-dark-tree.png) ·
  [Status, dark](https://raw.githubusercontent.com/klangche/USB-helper/screenshots/main/windows-dark-status.png).
- **Windows**: `usb-helper-<version>-windows-x64.msi` (installs for the current
  user) or `usb-helper-<version>-windows-x64.zip` (portable; follow
  `READ_ME_FIRST.txt` in it).
- **macOS**: `usb-helper-<version>-macos-universal.dmg`; drag the app to
  Applications. The first start needs one Terminal command (in
  `READ_ME_FIRST.txt`), see [Install](docs/install.md).

- **Linux (beta)**: download `USB-helper-linux-x64.AppImage` (ARM:
  `arm64`), allow it to run and open it, or install it with
  `curl -fsSL https://raw.githubusercontent.com/klangche/USB-helper/main/release/linux/install.sh | bash`,
  see [Install](docs/install.md#linux-beta).

### Linux (beta)

The Linux version is new. It is tested in virtual machines and in CI, and
these have **not** been tried on real Linux hardware:

- the USB tree with real hubs, USB4/Thunderbolt docks and overcurrent warnings
- cameras, microphones, speakers and the volume slider
- drive speed tests, connected displays and the computer's model name
- opening the downloaded file by double-click, and updating with the app's button

There is no "device not recognized" warning on Linux. Please
[report](https://github.com/klangche/USB-helper/issues) what does not work.

### First install on macOS

<img src="docs/images/macos-install-3.webp" alt="The opened macOS disk image: drag USB-helper to Applications, run the Terminal command, copied from READ_ME_FIRST.txt" width="720">

This step is for macOS only. USB-helper is not yet in the paid Apple Developer
Program, so the app is signed ad hoc and not notarized by Apple. macOS
therefore quarantines the download and offers only *Move to Trash* on the
first start. On a first install or a manual update (a downloaded dmg), after
dragging the app to Applications, run:

```
xattr -dr com.apple.quarantine /Applications/USB-helper.app
```

It clears quarantine only from USB-helper.app and changes no Gatekeeper
settings. In-app updates do not need it. Windows needs no such step.

Releases marked pre-release are betas of the next version. The app checks for
updates at start and can update an installed `.msi` and the macOS app by itself.

## Usage

1. Start USB-helper. The tree fills in as devices are read, and the platform
   profile for your operating system and processor is checked.
2. Pick your computer model under **Computers** if it is not matched already.
3. Plug in the setup and read the colours and the findings next to the tree.
4. Use **File > Show log** for every event, and **Export** in the top bar to
   send a setup to someone.

## Documentation

| Guide | Contents |
|---|---|
| [Using USB-helper](docs/usage.md) | The window, the tree, the log, the exports and the settings. |
| [Install and update](docs/install.md) | Every download, what it contains, and how updates work. |
| [Hardware database](docs/database.md) | The YAML profiles, adding a computer, how hubs and tiers are counted, how each status is decided. |
| [Development](docs/development.md) | Build, tests, releases and source layout. Contributors and AI agents follow [AGENTS.md](AGENTS.md). |

## Support

Supporting the project is coming soon, through GitHub Sponsors. USB-helper is
free and stays free, and it is not a way to make money. Support will only cover
real costs: platform and Microsoft Store fees, and the extra maintenance each
platform and Store release brings. It will be optional and unlock nothing.

## License

USB-helper is licensed under the [Mozilla Public License 2.0](https://www.mozilla.org/MPL/2.0/) (MPL-2.0). See the [LICENSE](LICENSE) file for the full terms.

In short: you may use, copy, modify and distribute the code, also in commercial and closed products. If you distribute changed MPL-covered files, they must stay under the MPL and their source must be made available. The license gives no rights to the USB-helper name, logo or branding.

---

**Copyright © 2026 Linus Klang. Licensed under MPL-2.0.**

**The app icon is USB-Helper's own drawing. USB and USB-C are trademarks of USB Implementers Forum. No endorsement or certification is implied.**

**Company and brand names, such as Crestron, Extron, Lightware and Ochno, belong to their owners. The manufacturer guides are USB-Helper's own summaries of the documents they link to. No endorsement or affiliation is implied.**

**Device names come from the public ID lists [`usb.ids`](http://www.linux-usb.org/usb-ids.html) (the Linux USB ID repository, maintained by Stephen J. Gowdy) and [`pci.ids`](https://pci-ids.ucw.cz/) (the PCI ID Project), used under the 3-clause BSD license.**
