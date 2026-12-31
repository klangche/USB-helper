<!-- The Store description is docs/store-description.txt. Change one, update the other. -->
<div align="center">

<img src="src/UsbHelper.App/Assets/usb-helper-macos.svg" alt="USB-helper" width="112" height="112">

# USB-helper

**USB tree viewer and USB topology checker.**<br>
See what is really between a computer and its USB devices.<br>
For Windows, macOS and Linux (beta).<br>
Created and developed by Klangche.

[![Latest release](https://img.shields.io/github/v/release/klangche/USB-helper?sort=semver&display_name=tag&label=release&color=2ea44f)](https://github.com/klangche/USB-helper/releases/latest)
[![Latest beta](https://img.shields.io/github/v/release/klangche/USB-helper?include_prereleases&sort=semver&display_name=tag&label=beta&color=8957e5)](https://github.com/klangche/USB-helper/releases)
[![Release build](https://img.shields.io/github/actions/workflow/status/klangche/USB-helper/release.yml?label=release%20build&logo=githubactions&logoColor=white)](https://github.com/klangche/USB-helper/actions/workflows/release.yml)
[![Downloads](https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2Fklangche%2FUSB-helper%2Fdownloads%2Fbadge.json)](https://github.com/klangche/USB-helper/releases)
<br>
[![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20macOS%20%7C%20Linux%20%28beta%29-lightgrey)](#platforms)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Last commit](https://img.shields.io/github/last-commit/klangche/USB-helper/dev?label=last%20commit)](https://github.com/klangche/USB-helper/commits/dev)
[![License: MPL-2.0](https://img.shields.io/github/license/klangche/USB-helper?color=blue)](LICENSE)

<a href="https://apps.microsoft.com/detail/9NN2Q52KGX2H"><img src="https://get.microsoft.com/images/en-us%20dark.svg" alt="Get it from Microsoft" width="200"></a>

[Download](https://github.com/klangche/USB-helper/releases) ·
[Documentation](docs/usage.md) ·
[Hardware database](docs/database.md) ·
[Discussion paper](https://klangche.github.io/USB-helper/) ·
[Report an issue](https://github.com/klangche/USB-helper/issues/new/choose)

</div>

---

A meeting room camera that drops out, or a dock that works on one laptop and not on the next, is often a
matter of how many USB hubs sit in the way. Some are hidden inside docks, video bars and displays.

USB-helper draws the whole chain as a tree, counts the hubs in front of every device and compares that with
the limits for the operating system and processor, and with the guide you pick (USB-Helper, Ochno or
Lightware). It is made for troubleshooting USB-C docks, hubs,
extenders, active cables, cameras, audio and displays in meeting rooms and BYOD/BYOM setups (bring your own
device / bring your own meeting).

<!-- The image paths below: "dev/" on the dev branch, "main/" on main. The "readme-pictures" check fails a pull request to main that still has "dev/". -->
<p align="center"><img src="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/dev/macos-light-demomotion.webp" alt="USB-helper on macOS: the USB tree, the status panel and the tree folding"><br>
<sub>macOS: <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/dev/macos-light-demomotion.webp">Light</a> · <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/dev/macos-dark-demomotion.webp">Dark</a></sub></p>

<table>
  <tr>
    <td align="center"><img src="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/dev/windows-light-demomotion.webp" alt="USB-helper on Windows, going through the pages in the side menu"><br>
      <sub>Windows: <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/dev/windows-light-demomotion.webp">Light</a> · <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/dev/windows-dark-demomotion.webp">Dark</a></sub></td>
    <td align="center"><img src="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/dev/linux-light-demomotion.webp" alt="USB-helper on Linux (beta): the Tests page, preview and duration test"><br>
      <sub>Linux (beta): <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/dev/linux-light-demomotion.webp">Light</a> · <a href="https://raw.githubusercontent.com/klangche/USB-helper/screenshots/dev/linux-dark-demomotion.webp">Dark</a></sub></td>
  </tr>
</table>

The clips are recorded from the released app with an example desk: a USB4 dock with a webcam, a capture
card, a USB audio interface and a Bluetooth headset transmitter. Light and dark mode follow the system.

## What it does

- **Shows the USB tree**, with hubs, ports, devices and connected displays, and updates it as you plug and unplug.
- **Marks what is over a limit**, and the path from that device back to the computer.
- **Simulates other computers**, to see how the same setup would do on another laptop.
- **Can leave this computer out** and judge by operating system and chip only.
- **Tests cameras, microphones and speakers**, with a live preview and a longer duration test.
- **Explains the standards** on a USB standards page: old and new names, plugs, cable lengths, USB4 and power, with sources.
- **Exports** (Pro) the result as text, a setup file or a screenshot, and keeps a timed log. You can load a saved setup on another computer.

Active cables that the system cannot see can be marked by hand, so they count too. Green is within limits,
orange is above a recommendation or reconnected, purple is above a maximum or a reported fault, red is a
device that has gone missing, and grey means there is not enough information to judge.

The tree, the checks, the tests and Report machine are free. Export (PDF report, text, setup file and screenshots), your company
name and logo, your own custom guide and beta updates are Pro. Pro is free for now: sign in with a GitHub account in the app, or in the Store version press
**Get USB-Helper Pro**. It may cost money later. If USB-Helper gets its own store, we plan to move existing Pro there and will do our best, but can't guarantee it.

## Different guides, different philosophies

USB-IF, who own the USB standard, set the outer limit: seven tiers, computer and device included.
Manufacturers build different products, so they give different advice within it. None of them is wrong.

USB-helper lets you compare your setup with public guides from [Ochno](https://ochno.atlassian.net/wiki/spaces/~ocs/pages/1114996744/Guide+USB+hub+chains+in+video+conference+room)
and [Lightware](https://www.lightware.com/en/news/usb-tiers-explained-lightware-usbxpert).
The credit for them is theirs, and each guide links to its source. USB-helper's own guide mostly warns
earlier, to leave some margin. More guides will be added when their sources are public or their owners
have said yes.

## Download

| System | File | Good to know |
|---|---|---|
| **Windows** (x64) | [Microsoft Store](https://apps.microsoft.com/detail/9NN2Q52KGX2H), `.msi` or portable `.zip` | No administrator rights. Runs on Windows 11 on ARM through emulation. |
| **macOS** (Apple silicon and Intel) | Universal `.dmg` | Needs [one Terminal command](#first-install-on-macos) the first time. |
| **Linux** (beta, x64 and ARM64) | `.AppImage` | Read [what is not yet tested](#linux-beta). |

The files are on the [releases page](https://github.com/klangche/USB-helper/releases). The macOS and Linux
files are added a little after the Windows ones; if the newest release does not have yours yet, take the
latest release that does. Releases marked *pre-release* are betas.

The Store version is signed and updated by the Store, so it also runs with Smart App Control on. It gets
stable releases only. The `.msi`, the macOS app and the Linux AppImage can update themselves.
[Install and update](docs/install.md) has the details.

### First install on macOS

<img src="docs/images/macos-install-3.webp" alt="The opened macOS disk image: drag USB-helper to Applications, run the Terminal command, copied from READ_ME_FIRST.txt" width="720">

USB-helper is signed ad hoc and not notarized, because it is not yet in the paid Apple Developer Program.
macOS therefore offers only *Move to Trash* the first time. After a first install or a manual update, drag the
app to Applications and run:

```
xattr -dr com.apple.quarantine /Applications/USB-helper.app
```

It removes the quarantine flag from USB-helper.app only and changes no Gatekeeper settings.
Updates made from inside the app do not need it.

### Linux (beta)

Download `USB-helper-linux-x64.AppImage` (ARM: `arm64`), allow it to run and open it. Or install it with:

```
curl -fsSL https://raw.githubusercontent.com/klangche/USB-helper/main/release/linux/install.sh | bash
```

It needs FUSE 3, and `pactl` for the volume slider. Linux is tested in virtual machines and in automated
builds. Much of it has not been tried on real hardware, among other things hubs and USB4 docks, cameras,
microphones and speakers, and connected displays. It does not warn about a device that is not recognized.
Please [report what does not work](https://github.com/klangche/USB-helper/issues/new/choose).

## Privacy

No account, no advertising and no telemetry. The app goes online to check for updates and to fetch database
files, and sends no personal data. Camera and microphone are used only for the tests.
[Privacy policy](PRIVACY.md).

## Documentation

- [Using USB-helper](docs/usage.md)
- [Install and update](docs/install.md)
- [Hardware database](docs/database.md): the limits, their sources and how hubs and tiers are counted
- [Development](docs/development.md): build, test and release
- [USB in pro AV rooms](https://klangche.github.io/USB-helper/): a discussion paper on hub tiers, cables, video over USB-C and power

## Support

USB-helper is free to use today. Sponsoring through GitHub Sponsors is coming soon. It will be optional and
does not unlock Pro. It will go to real costs such as platform and Store fees and upkeep.

## License

USB-helper is licensed under the [Mozilla Public License 2.0](https://www.mozilla.org/MPL/2.0/) (MPL-2.0). See the [LICENSE](LICENSE) file for the full terms.

In short: you may use, copy, modify and distribute the code, also in commercial and closed products. If you distribute changed MPL-covered files, they must stay under the MPL and their source must be made available. The license gives no rights to the USB-helper name, logo or branding.

---

**Copyright © 2026 Linus Klang. Licensed under MPL-2.0.**

**The app icon is USB-Helper's own drawing. USB and USB-C are trademarks of USB Implementers Forum. No endorsement or certification is implied.**

**Company and brand names, such as Crestron, Extron, Lightware and Ochno, belong to their owners. The manufacturer guides are USB-Helper's own summaries of the documents they link to. No endorsement or affiliation is implied.**

**Device names come from the public ID lists [`usb.ids`](http://www.linux-usb.org/usb-ids.html) (the Linux USB ID repository, maintained by Stephen J. Gowdy) and [`pci.ids`](https://pci-ids.ucw.cz/) (the PCI ID Project), used under the 3-clause BSD license.**
