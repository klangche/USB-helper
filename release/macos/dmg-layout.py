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
# 640x480 content (the background's size) plus the title bar.
bounds = "{{200, 120}, {640, 508}}"
icons = {
    "USB-helper.app": (160, 180),
    "Applications": (480, 180),
    "READ_ME_FIRST.txt": (260, 390),
    "LICENSE.txt": (380, 390),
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
