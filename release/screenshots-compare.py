#!/usr/bin/env python3
"""The pull request screenshots show the change: each view that differs from the base branch, cropped to what differs.

  animate <shots>                         makes <name>.webp from the frames <name>-<milliseconds>.png and removes them
  section <shots> <base> <files> <url>    writes section-<system>.md (and the cropped pictures) for Windows and macOS;
                                          <files> lists the pull request's files, <url> is the folder the pictures get
  merge <old-comment> <section>...        prints the comment with these systems' sections replaced
"""
import os
import re
import sys
from pathlib import Path

# The pictures the comment shows: one theme per system.
SHOWN = {"windows": ("Windows", "dark"), "macos": ("macOS", "light")}
MARKER = "<!-- branch-screenshots -->"
# The status line's "last event hh:mm:ss" differs on every run; at 2560x1440.
CLOCK = (2150, 1360, 2560, 1440)
# Views whose text is different on every run: compared only when the pull request touches them.
NOISY = {"log": r"log", "export": r"export|report|pdf"}
# Each recorded motion, and the files whose change can show in it.
MOTIONS = {
    "statusmotion": ("status panel", r"Morph|Motion|DesignShell|Glide|V2Theme"),
    "popupmotion": ("popup", r"Motion|InAppDialog|Backdrop|V2Theme"),
    "scrollmotion": ("scroll bar", r"Motion|ScrollBar|V2Theme"),
    "thememotion": ("light and dark", r"Motion|V2Theme|MainWindow|App\.axaml"),
}


def animate(shots):
    from PIL import Image

    groups = {}
    for frame in sorted(shots.glob("*.png")):
        match = re.fullmatch(r"(.+motion)-(\d+)", frame.stem)
        if match:
            groups.setdefault(match[1], []).append((int(match[2]), frame))
    for name, frames in groups.items():
        times = [at for at, _ in frames]
        # Each frame stays until the next was taken; the last one rests before the loop starts again.
        durations = [max(20, later - at) for at, later in zip(times, times[1:])] + [800]
        pictures = [Image.open(path).convert("RGB") for _, path in frames]
        pictures[0].save(shots / f"{name}.webp", save_all=True, append_images=pictures[1:], duration=durations, loop=0, quality=80)
        for _, path in frames:
            path.unlink()


def changed_box(before, after):
    """The area that differs, with some room around it, or None."""
    from PIL import Image, ImageChops, ImageDraw

    a, b = Image.open(before).convert("RGB"), Image.open(after).convert("RGB")
    if a.size != b.size:
        return (0, 0, *b.size)
    mask = ImageChops.difference(a, b).convert("L").point(lambda v: 255 if v > 24 else 0)
    ImageDraw.Draw(mask).rectangle(CLOCK, fill=0)
    box = mask.getbbox()
    if box is None:
        return None
    # At least 640x360, so a small change is still seen in its place.
    width, height = max(box[2] - box[0] + 80, 640), max(box[3] - box[1] + 80, 360)
    left = min(max(0, (box[0] + box[2] - width) // 2), max(0, b.width - width))
    top = min(max(0, (box[1] + box[3] - height) // 2), max(0, b.height - height))
    return (left, top, min(b.width, left + width), min(b.height, top + height))


def section(shots, base, files, url):
    from PIL import Image

    touched = files.read_text().splitlines()

    def touches(pattern):
        return any(re.search(pattern, f, re.IGNORECASE) for f in touched)

    def image(name, alt, stamp=True):
        version = f"?v={os.environ.get('STAMP', '0')}" if stamp else ""
        return f'<img src="{url}/{name}{version}" alt="{alt}">'

    for system, (label, theme) in SHOWN.items():
        prefix = f"{system}-{theme}-"
        pictures = sorted(shots.glob(f"{prefix}*.png"))
        if not pictures:
            continue
        rows, same = [], []
        for after in pictures:
            view = after.stem[len(prefix):]
            before = base / after.name
            # "overview" opens the same page as "tree" in V2.
            if view == "overview" or view in NOISY and not touches(NOISY[view]):
                continue
            if not before.exists():
                rows.append(f"| {view} | new view | {image(after.name, view)} |")
                continue
            box = changed_box(before, after)
            if box is None:
                same.append(view)
                continue
            for side, source in (("before", before), ("after", after)):
                Image.open(source).crop(box).save(shots / f"diff-{system}-{view}-{side}.png")
            rows.append(f"| {view} | {image(f'diff-{system}-{view}-before.png', view + ' before')} "
                        f"| {image(f'diff-{system}-{view}-after.png', view + ' after')} |")
        # Frame timing differs on every run, so motion is not compared: it is shown when motion code is touched.
        changed = bool(rows)
        for kind, (title, pattern) in MOTIONS.items():
            motion = shots / f"{prefix}{kind}.webp"
            if not motion.exists() or not touches(rf"src/UsbHelper\.App/.*({pattern})"):
                continue
            old = base / motion.name
            if old.exists():
                (shots / f"diff-{system}-{kind}-before.webp").write_bytes(old.read_bytes())
                before_cell = image(f"diff-{system}-{kind}-before.webp", f"{title} before")
            else:
                before_cell = "new"
            rows.append(f"| {title} in motion (not compared) | {before_cell} | {image(motion.name, f'{title} after')} |")
        sha = os.environ.get("SHA", "")[:7]
        out = [f"<!-- shots:{system} -->", f"#### {label} ({sha})", ""]
        if not changed and touches(r"^src/UsbHelper\.App/"):
            out += ["**No captured view changed.** If this change should be visible, the pull request body says how to see it.", ""]
        elif not changed:
            out += ["No captured view changed.", ""]
        if rows:
            out += ["| View | Before | After |", "|---|---|---|", *rows]
        if same:
            out += ["", f"Unchanged: {', '.join(same)}."]
        out.append(f"<!-- /shots:{system} -->")
        Path(f"section-{system}.md").write_text("\n".join(out) + "\n")


def merge(old, sections):
    kept = {m[2]: m[1] for m in re.finditer(r"(<!-- shots:(\w+) -->.*?<!-- /shots:\2 -->)", old, re.DOTALL)}
    for text in sections:
        kept[re.match(r"<!-- shots:(\w+) -->", text)[1]] = text.strip()
    head = [MARKER, "### Screenshots of the change", "",
            "Only what differs from the base branch, cropped to it (V2, example setup). Popups and the status panel are opened for their picture."]
    return "\n".join(head) + "\n\n" + "\n\n".join(kept[s] for s in SHOWN if s in kept) + "\n"


if __name__ == "__main__":
    command, *args = sys.argv[1:]
    if command == "animate":
        animate(Path(args[0]))
    elif command == "section":
        section(Path(args[0]), Path(args[1]), Path(args[2]), args[3])
    else:
        old = Path(args[0]).read_text() if Path(args[0]).exists() else ""
        print(merge(old.replace("\r\n", "\n"), [Path(p).read_text() for p in args[1:]]), end="")
