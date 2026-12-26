#!/usr/bin/env python3
"""Controlroom screenshot framework helper, used by .github/workflows/pr-screenshots.yml.

plan     read .controlroom/screenshots.json and the event, write the plan to $GITHUB_OUTPUT
comment  build the pull request comment from the shots and the baseline copy
"""
import fnmatch, json, os, re, subprocess, sys
from pathlib import Path

TYPES = ("app", "web", "url", "cli", "none", "custom")
MARK = "<!-- controlroom-screenshots -->"
IMAGES = (".png", ".webp", ".gif")  # shown as pictures; anything else is shown as text
# Changes that cannot alter a picture. A change that touches any other file takes pictures (unknown files run everything).
IGNORE = ["**/*.md", "docs/**", "changes/**", ".controlroom/**", "LICENSE*", ".github/*.md", ".github/ISSUE_TEMPLATE/**"]
RUNNERS = {"windows": "windows-latest", "macos": "macos-latest", "linux": "ubuntu-latest", "ubuntu": "ubuntu-latest"}


def project_branches(agents="AGENTS.md"):
    """Integration and release branch from '## Project' (never hard-coded); main when unset."""
    text = Path(agents).read_text(encoding="utf-8") if Path(agents).is_file() else ""
    out = []
    for key in ("Integration branch", "Release branch"):
        m = re.search(rf"^[ \t]*(?:- )?{key}:[ \t]*`?([^\s`]+)", text, re.M)
        out.append(m.group(1) if m else "main")
    return out


def slug(text):
    return re.sub(r"[^a-z0-9]+", "-", text.lower()).strip("-") or "home"


def glob_match(path, pattern):
    rx = re.escape(pattern).replace(r"\*\*/", "(?:.*/)?").replace(r"\*\*", ".*").replace(r"\*", "[^/]*").replace(r"\?", "[^/]")
    return re.fullmatch(rx, path) is not None


def changed_files(event, base, head):
    """Files changed by this event, or None when unknown (then nothing is skipped)."""
    if not base or set(base) == {"0"}: return None
    rng = f"{base}...{head}" if event == "pull_request" else f"{base}..{head}"
    r = subprocess.run(["git", "diff", "--name-only", rng], capture_output=True, text=True)
    return r.stdout.split() if r.returncode == 0 else None


def plan(env):
    out = {"mode": "skip", "type": "", "matrix": "[]", "store": "screenshots", "base": "", "url": "", "paths": "[]", "motion": "false", "fps": "25", "reason": ""}

    def skip(reason):
        out["mode"] = "skip"; out["reason"] = reason; return out

    cfg_path = Path(".controlroom/screenshots.json")
    if not cfg_path.is_file(): return skip("no .controlroom/screenshots.json: this project has not set up screenshots")
    cfg = json.loads(cfg_path.read_text(encoding="utf-8"))
    typ = cfg.get("type") or ("web" if cfg.get("url") else "")
    if typ not in TYPES: raise SystemExit(f"screenshots.json: type must be one of {', '.join(TYPES)} (got {typ!r})")
    out["type"] = typ
    if typ in ("none", "custom"): return skip(f"type {typ}: nothing runs here")
    event = env["EVENT_NAME"]
    integ, rel = project_branches()
    base_opt = cfg.get("baselines", "auto")
    baselines = [] if base_opt in ("off", False) else (base_opt if isinstance(base_opt, list) else list(dict.fromkeys([integ, rel])))
    out["store"] = cfg.get("store_branch", "screenshots")
    pr = env.get("PR_NUMBER", "")
    if event == "pull_request":
        if env.get("PR_ACTION") == "closed":
            out["mode"] = "cleanup"; out["reason"] = "pull request closed: remove its stored shots"
            return out if env.get("IS_FORK") != "true" else skip("fork pull request: nothing to remove")
        if env.get("IS_FORK") == "true": return skip("fork pull request: it cannot write the store branch")
        out["mode"] = "pr"; out["base"] = env["BASE_REF"] if env["BASE_REF"] in baselines else (baselines[0] if baselines else "")
        files = changed_files(event, env.get("BASE_SHA"), env.get("HEAD_SHA"))
    else:
        if env["REF_NAME"] not in baselines: return skip(f"{env['REF_NAME']} is not a baseline branch ({', '.join(baselines) or 'baselines off'})")
        out["mode"] = "baseline"; out["base"] = env["REF_NAME"]
        files = changed_files(event, env.get("BEFORE_SHA"), env.get("HEAD_SHA"))
    only = cfg.get("only_if_changed")
    if only and files is not None and not any(glob_match(f, p) for f in files for p in only):
        return skip("no path in only_if_changed changed")
    ignore = IGNORE + list(cfg.get("ignore") or [])
    if out["mode"] == "pr" and files and all(any(glob_match(f, p) for p in ignore) for f in files):
        return skip("only docs, changelog, Controlroom or ignored files changed: no pictures")
    if typ in ("app", "cli"):
        targets = cfg.get("targets") or []
        if not targets: raise SystemExit(f"screenshots.json: type {typ} needs targets")
        out["matrix"] = json.dumps([{"name": slug(t["name"]), "os": RUNNERS.get(t["os"].split("-")[0], t["os"]), "run": t["run"]} for t in targets])
    else:
        out["matrix"] = json.dumps([{"name": "web", "os": "ubuntu-latest", "run": ""}])
        out["paths"] = json.dumps(cfg.get("paths") or ["/"])
        if typ == "web": out["url"] = cfg.get("url", "")
        else:
            url = cfg.get("baseline_url") if out["mode"] == "baseline" else (cfg.get("url_template") or "").replace("{pr}", pr).replace("{sha}", env.get("HEAD_SHA", ""))
            if not url: return skip("type url: baselines need baseline_url; no baseline shot taken")
            out["url"] = url
        if not out["url"]: raise SystemExit(f"screenshots.json: type {typ} needs a url")
    mo = cfg.get("motion")
    if mo and typ == "app" and out["mode"] == "pr":  # costs nothing unless a target has motion configured
        trig = mo.get("when") if isinstance(mo, dict) else None
        if not trig or files is None or any(glob_match(f, p) for f in files for p in trig):
            out["motion"] = "true"; out["fps"] = str(int(mo.get("fps", 25)) if isinstance(mo, dict) else 25)
    out["reason"] = f"{out['mode']} shots, type {typ}" + (", with motion" if out["motion"] == "true" else "")
    return out


def comment(shots, base_dir, urls, sha, base_name, run_url):
    """Markdown comment: this pull request next to the baseline; byte-identical shots say unchanged."""
    shots, base_dir = Path(shots), Path(base_dir)
    rows, texts = [], []
    for f in sorted(shots.iterdir()):
        old = base_dir / f.name
        same = old.is_file() and old.read_bytes() == f.read_bytes()
        if f.suffix.lower() in IMAGES:
            left = f'<img src="{urls["pr"]}/{f.name}" width="420">'
            right = "unchanged" if same else (f'<img src="{urls["base"]}/{f.name}" width="420">' if old.is_file() else "no baseline yet")
            rows.append(f"| **{f.stem}**<br>{left} | {right} |")
        else:
            body = f.read_text(encoding="utf-8", errors="replace").rstrip()
            other = "unchanged" if same else ("no baseline yet" if not old.is_file() else "\n```text\n" + old.read_text(encoding="utf-8", errors="replace").rstrip() + "\n```")
            mine = "\n```text\n" + body + "\n```"
            texts.append(f"**{f.stem}** this pull request:{mine}\n`{base_name}` (latest): {other}")
    out = [MARK, f"### Screenshots of {sha[:7]}"]
    if rows: out += [f"| This pull request | `{base_name}` (latest) |", "|---|---|", *rows]
    out += texts
    out.append(f"\nFull size: [artifacts]({run_url}).")
    return "\n".join(out) + "\n"


def main():
    cmd = sys.argv[1] if len(sys.argv) > 1 else ""
    if cmd == "plan":
        e = os.environ
        env = {k: e.get(k, "") for k in ("EVENT_NAME", "PR_ACTION", "PR_NUMBER", "IS_FORK", "BASE_REF", "BASE_SHA", "HEAD_SHA", "BEFORE_SHA", "REF_NAME")}
        out = plan(env)
        lines = "".join(f"{k}={v}\n" for k, v in out.items())
        if e.get("GITHUB_OUTPUT"): Path(e["GITHUB_OUTPUT"]).open("a", encoding="utf-8").write(lines)
        print(lines, end="")
    elif cmd == "comment":
        shots, base_dir, sha, base_name, run_url, pr_url, base_url = sys.argv[2:9]
        print(comment(shots, base_dir, {"pr": pr_url, "base": base_url}, sha, base_name, run_url), end="")
    else:
        raise SystemExit(__doc__)


if __name__ == "__main__": main()
