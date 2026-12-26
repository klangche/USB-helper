"""Writes the Finder window of the mounted, writable disk image (#492): background, icon positions, no toolbar.

Usage: dmg-layout.py <mount point>. The mount point must already hold .background.tiff.
"""
import os
import sys

from ds_store import DSStore
from mac_alias import Alias

# The real path (#500): on macOS the temp folder is under /var, a link to /private/var, while the alias library takes
# the volume's mount point from statfs (/private/var/...). Mixed, the alias got a path climbing out of the volume
# (/../../var/.../.background.tiff), and Finder showed no background.
root = os.path.realpath(sys.argv[1])
# 720x560 content (the background's size) plus the 32 point title bar. The lowest icon and its name end far above the
# bottom edge: Finder adds room under the last icon, and with less it scrolls.
bounds = "{{200, 100}, {720, 592}}"
icons = {
    "USB-helper.app": (190, 196),
    "Applications": (530, 196),
    "READ_ME_FIRST.txt": (295, 438),
    "LICENSE.txt": (425, 438),
}
alias = Alias.for_file(os.path.join(root, ".background.tiff"))
if alias.target.posix_path != b"/.background.tiff" or alias.volume.name != b"USB-helper":
    sys.exit(f"Background alias points at {alias.volume.name!r} {alias.target.posix_path!r}, not USB-helper/.background.tiff")
background = alias.to_bytes()

with DSStore.open(os.path.join(root, ".DS_Store"), "w+") as store:
    store["."]["vSrn"] = ("long", 1)
    store["."]["bwsp"] = {
        "ShowStatusBar": False,
        "WindowBounds": bounds,
        "ContainerShowSidebar": False,
        "PreviewPaneVisibility": False,
        "SidebarWidth": 180,
        "ShowTabView": False,
        "ShowToolbar": False,
        "ShowPathbar": False,
        "ShowSidebar": False,
    }
    store["."]["icvp"] = {
        "viewOptionsVersion": 1,
        "backgroundType": 2,
        "backgroundImageAlias": background,
        "backgroundColorRed": 1.0,
        "backgroundColorGreen": 1.0,
        "backgroundColorBlue": 1.0,
        "gridOffsetX": 0.0,
        "gridOffsetY": 0.0,
        "gridSpacing": 100.0,
        "arrangeBy": "none",
        "showIconPreview": False,
        "showItemInfo": False,
        "labelOnBottom": True,
        "textSize": 12.0,
        "iconSize": 96.0,
        "scrollPositionX": 0.0,
        "scrollPositionY": 0.0,
    }
    store["."]["icvl"] = ("type", b"icnv")
    for name, position in icons.items():
        store[name]["Iloc"] = position
