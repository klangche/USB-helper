"""The rules of the pull request screenshot comment. Run: python3 release/screenshots-compare.test.py"""
import json
import os
import subprocess
import sys
import tempfile
from pathlib import Path

from PIL import Image, ImageDraw

SCRIPT = Path(__file__).with_name("screenshots-compare.py")


def picture(path, mark=False):
    path.parent.mkdir(parents=True, exist_ok=True)
    image = Image.new("RGB", (2560, 1440), "white")
    if mark:
        ImageDraw.Draw(image).rectangle((100, 100, 300, 300), fill="black")
    image.save(path, lossless=True)


def comment(work, system, theme, changed=(), files=(("src/UsbHelper.App/A.cs", "+x"),), clip=False, old="", sha="abc1234"):
    work = Path(tempfile.mkdtemp(dir=work))
    for view in ("tree", "welcome"):
        picture(work / "base" / f"{system}-{theme}-{view}.png")
        picture(work / "shots" / f"{system}-{theme}-{view}.png", view in changed)
    if clip:
        (work / "shots" / f"{system}-{theme}-thememotion.webp").write_bytes(b"clip")
    (work / "files.jsonl").write_text("".join(json.dumps({"filename": f, "patch": p}) + "\n" for f, p in files))
    (work / "old.md").write_text(old)
    subprocess.run([sys.executable, SCRIPT, "section", "shots", "base", "files.jsonl", "https://x"],
                   cwd=work, check=True, env={**os.environ, "SHA": sha})
    merged = subprocess.run([sys.executable, SCRIPT, "merge", "old.md", f"section-{system}.md"],
                            cwd=work, check=True, capture_output=True, text=True).stdout
    # The publish workflow checks that its own line survived another writer.
    assert (work / f"section-{system}.md").read_text().splitlines()[1] in merged
    return merged


with tempfile.TemporaryDirectory() as work:
    # Only the changed view, before and after; unchanged ones are not named.
    out = comment(work, "windows", "dark", changed=["welcome"])
    assert "welcome before" in out and "welcome after" in out, out
    assert "tree" not in out and "Unchanged" not in out and "<details>" not in out, out

    # Nothing differs: one line, no pictures.
    out = comment(work, "windows", "dark")
    assert "**No visible change**" in out and "<img" not in out, out

    # A clip shows only when the animation code changed.
    out = comment(work, "windows", "dark", clip=True, files=[("src/UsbHelper.App/App.axaml.cs", "+var limit = 1;")])
    assert "<img" not in out, out
    for files in ([("src/UsbHelper.App/V2Motion.axaml", None)], [("src/UsbHelper.App/MainWindow.axaml.cs", "+FadeThrough(x);")]):
        out = comment(work, "windows", "dark", clip=True, files=files)
        assert "light and dark after" in out, out

    # Windows open; macOS and Linux folded under it, Windows first however they arrive.
    out = comment(work, "linux", "light", changed=["welcome"])
    assert "<details>" not in out, out
    out = comment(work, "windows", "dark", changed=["welcome"], old=out)
    assert out.index("#### Windows") < out.index("<summary>Linux (abc1234): welcome</summary>"), out
    out = comment(work, "macos", "light", changed=["welcome"], old=out)
    assert "<summary>macOS (abc1234): welcome</summary>" in out and out.count("<details>") == 2, out
    assert out.count("welcome after") == 3 and "Warning" not in out, out

    # A second run replaces its own part only.
    again = comment(work, "macos", "light", changed=["welcome"], old=out)
    assert again.count("<!-- shots:macos -->") == 1 and again.count("welcome after") == 3, again

    # Systems that changed different views get a warning, unless one is from an older commit.
    out = comment(work, "windows", "dark", changed=["welcome"])
    assert "**Warning:**" in comment(work, "macos", "light", changed=["tree"], old=out)
    assert "**Warning:**" in comment(work, "macos", "light", old=out)
    assert "**Warning:**" not in comment(work, "macos", "light", changed=["tree"], old=out, sha="def5678")

print("screenshots-compare: ok")
