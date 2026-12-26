"""Joins render.js's frames (20 per second) into the README picture. Usage: animate.py <frames folder> <out.webp>."""
import glob
import sys

from PIL import Image

frames, times = [], []
for path in sorted(glob.glob(sys.argv[1] + "/*.png")):
    image = Image.open(path).convert("RGB")
    if frames and image.tobytes() == frames[-1].tobytes():
        times[-1] += 50
    else:
        frames.append(image)
        times.append(50)
frames[0].save(sys.argv[2], save_all=True, append_images=frames[1:], duration=times, loop=0, quality=92, method=4)
