#!/usr/bin/env python3
"""Fails when a published screenshot has no shadow under the page card (it was lost once: the pictures looked flat).
Usage: check-shadow.py picture.png ... (2560x1440 pictures of the V2 design, light or dark)."""
import sys
from PIL import Image

bad = 0
for name in sys.argv[1:]:
    picture = Image.open(name).convert("RGB")
    if picture.size != (2560, 1440):
        print(f"{name}: {picture.size}, not 2560x1440")
        bad += 1
        continue
    x = picture.width // 2
    total = lambda y: sum(picture.getpixel((x, y)))
    page = total(1336)
    # The card's bottom edge is at y 1316; its shadow (4 down, 14 blur) falls on the page below it.
    darkest = min(total(y) for y in range(1320, 1332))
    if darkest + 12 >= page:
        print(f"{name}: no shadow under the page card (page {page}, darkest {darkest})")
        bad += 1
sys.exit(1 if bad else 0)
