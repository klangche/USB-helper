#!/usr/bin/env python3
"""Controlroom reference installer: install, update, uninstall, validate, parity, package."""
import argparse, contextlib, hashlib, io, json, re, shutil, subprocess, sys, tempfile, zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
PHILOSOPHIES = ["engineering", "work", "personal", "writing", "research"]
# Rule files of other tools: pre-existing content is moved under "## Project", never lost.
RULE_FILES = ["AGENTS.md", "CLAUDE.md", "GEMINI.md", ".github/copilot-instructions.md"]
PROJECT_RE = re.compile(r"^## Project[ \t]*$", re.M)


def manifest(root=ROOT):
    if not (root / "MANIFEST.txt").is_file(): return "installed copy", []  # installed into a target: only release-check, validate, uninstall work
    lines = (root / "MANIFEST.txt").read_text(encoding="utf-8").splitlines()
    version = lines[0].removeprefix("# version").strip() if lines and lines[0].startswith("# version") else "2.0.0"
    return version, [l.strip() for l in lines if l.strip() and not l.startswith("#")]


VERSION, MANIFEST = manifest()


def above_project(text):
    m = PROJECT_RE.search(text)
    return text[:m.start()] if m else text


def project_section(text):
    m = PROJECT_RE.search(text)
    return text[m.start():] if m else None


def setting(project, key, default):
    """Read '- Key: value' (or 'Key: value') from the Project section; the default when unset."""
    m = re.search(rf"^[ \t]*(?:- )?{re.escape(key)}:[ \t]*(\S+)", project or "", re.M)
    return m.group(1) if m else default


BRANCH_LINES = "- Integration branch: dev\n- Release branch: main\n- Release after features: 5\n"


def adopt_branches(project, adopt):
    """Existing Project without 'Integration branch:': propose dev/main, write it only when the owner approved."""
    if re.search(r"^[ \t]*(?:- )?Integration branch:", project, re.M): return project
    if not adopt:
        print("Proposal (needs owner approval): '## Project' has no 'Integration branch:'. Behaviour stays on `main`.\n"
              "Add to '## Project':\n" + BRANCH_LINES + "or run update again with --adopt-branches.")
        return project
    print("Added branch settings to '## Project' (owner approved): integration dev, release main.")
    return project.replace("## Project\n", "## Project\n\n" + BRANCH_LINES, 1)


def release_check(target):
    """0 = feature may start, 3 = release stop. Counts 'Type: Added' fragments in integration's tree missing from release's tree (right after any release style, merge, squash or rebase; fragments are never deleted)."""
    target = Path(target); agents = target / "AGENTS.md"
    proj = project_section(agents.read_text(encoding="utf-8")) if agents.exists() else None
    integ, rel = setting(proj, "Integration branch", "main"), setting(proj, "Release branch", "main")
    limit = int(setting(proj, "Release after features", "5"))
    if integ == rel or limit == 0: print("Release stop off."); return 0
    git = lambda *a: subprocess.run(["git", "-C", str(target), *a], capture_output=True, text=True)
    if git("rev-parse", "--git-dir").returncode: print("Not a git repository: count the unreleased `Type: Added` fragments by hand."); return 0
    names = git("diff", "--name-only", "--diff-filter=A", rel, integ, "--", "changes/")
    if names.returncode: raise SystemExit(f"git could not compare {rel} and {integ}: {names.stderr.strip()}")
    count = sum(bool(re.search(r"^Type:\s*Added\s*$", git("show", f"{integ}:{n}").stdout, re.M))
                for n in names.stdout.split() if n != "changes/README.md")
    print(f"{count} Added change(s) on {integ} not yet on {rel}; limit {limit}.")
    if count >= limit:
        print(f"RELEASE STOP: do not start a feature. Tell the owner and propose a release PR {integ} -> {rel} with its merge order.")
        return 3
    return 0


def sha(path):
    # AGENTS.md: hash only the text above "## Project", because Setup fills that section.
    data = path.read_bytes()
    if path.name == "AGENTS.md":
        data = above_project(data.decode("utf-8")).encode("utf-8")
    return hashlib.sha256(data).hexdigest()


def load_config(path):
    data = json.loads(Path(path).read_text(encoding="utf-8"))
    unknown = sorted(set(data.get("philosophies", [])) - set(PHILOSOPHIES))
    if unknown: raise SystemExit(f"Unknown philosophies: {', '.join(unknown)}")
    if data.get("language") != "en": raise SystemExit("Controlroom currently requires language=en")
    return data


def choose():
    print("Controlroom must ask before installing anything.")
    print("Which Controlroom philosophies should this repository follow?")
    print("Repo-Starter and Controlroom Core are always included.")
    print("0) Core only\nA) All philosophies")
    for i, name in enumerate(PHILOSOPHIES, 1): print(f"{i}) {name.title()}")
    raw = ask("Choose All, Core only, or comma-separated numbers: ").strip().lower()
    if raw in ("a", "all"): chosen = PHILOSOPHIES[:]; profile = "all"
    elif raw in ("0", "core"): chosen = []; profile = "core-only"
    elif not raw: raise SystemExit("No selection made. Nothing was installed.")
    else:
        try: chosen = [PHILOSOPHIES[int(x.strip()) - 1] for x in raw.split(",")]
        except (ValueError, IndexError): raise SystemExit("Invalid selection")
        chosen = list(dict.fromkeys(chosen)); profile = "custom"
    cfg = {"schema_version": 1, "profile": profile, "philosophies": chosen, "language": "en",
           "workflow": {"development_branch": "dev", "release_branch": "main", "require_independent_review": True}}
    credit = ask_credit()
    if credit is not None: cfg["credit_line"] = credit
    return cfg


CREDIT = "<!-- controlroom-credit -->\nBuilt with [Controlroom](https://github.com/klangche/Controlroom).\n"


def ask_credit():
    """Ask once whether a one-line credit may go in README.md. True/False, or None when unanswered (no terminal)."""
    print("May a small line near the bottom of README.md say this project uses Controlroom? Recommended: yes. No is fine and is remembered.")
    raw = ask("Add the credit line? [Y/n] ").strip().lower()
    return None if not raw else raw in ("y", "yes")


def apply_credit(target, config):
    """Add the credit line to README.md only when the owner said yes. Never creates a README."""
    readme = Path(target) / "README.md"
    if config.get("credit_line") is True and readme.is_file():
        text = readme.read_text(encoding="utf-8")
        if "<!-- controlroom-credit -->" not in text: readme.write_text(text.rstrip("\n") + "\n\n" + CREDIT, encoding="utf-8")


def remove_credit(target):
    readme = Path(target) / "README.md"
    if readme.is_file():
        text = readme.read_text(encoding="utf-8")
        if CREDIT in text: readme.write_text(text.replace("\n" + CREDIT, "").replace(CREDIT, ""), encoding="utf-8")


def generate_agents(config, project=None):
    parts = [(ROOT / "templates/AGENTS.header.md").read_text(encoding="utf-8"),
             "# Mandatory Repo-Starter base philosophy",
             (ROOT / "philosophies/repo-starter/instructions.md").read_text(encoding="utf-8"),
             "# Mandatory core"]
    parts += [p.read_text(encoding="utf-8") for p in sorted((ROOT / "core").glob("[0-9]*.md"))]
    parts.append((ROOT / "templates/AGENTS.workflow.md").read_text(encoding="utf-8"))
    if config["philosophies"]:
        parts.append("# Selected philosophies")
        parts += [(ROOT / f"philosophies/{n}/instructions.md").read_text(encoding="utf-8") for n in config["philosophies"]]
    body = "\n\n".join(x.strip() for x in parts) + "\n\n"
    return body + (project if project else (ROOT / "templates/PROJECT.md").read_text(encoding="utf-8"))


def ask(prompt):
    """input() that treats a missing terminal (agents, CI) as an empty answer."""
    try: return input(prompt)
    except EOFError: return ""


def read_lock(target):
    """Return (files, legacy). Reads .controlroom.lock (JSON) or repo-starter's plain-text lock."""
    lp = target / ".controlroom.lock"
    if lp.exists(): return json.loads(lp.read_text(encoding="utf-8")).get("files", {}), False
    lp = target / ".repo-starter.lock"
    if not lp.exists(): return {}, False
    files = {}
    for line in lp.read_text(encoding="utf-8").splitlines():
        parts = line.split()
        if not parts or parts[0] == "version": continue
        # Agents wrote either "<path> <sha256>" or sha256sum order "<sha256>  <path>".
        hashes = [x for x in parts if re.fullmatch(r"[0-9a-f]{64}", x)]
        if len(parts) != 2 or len(hashes) != 1:
            raise SystemExit(f"Legacy .repo-starter.lock line not understood: {line!r}. Stop and inspect it manually.")
        files[parts[0] if parts[1] == hashes[0] else parts[1]] = hashes[0]
    return files, True


def is_v1(target, old):
    """repo-starter v1: no lock, CLAUDE.md is a full copy of AGENTS.md."""
    a, c = target / "AGENTS.md", target / "CLAUDE.md"
    return not old and a.exists() and c.exists() and \
        above_project(c.read_text(encoding="utf-8")).strip() == above_project(a.read_text(encoding="utf-8")).strip()


SEEDS = {".controlroom/ci.json": '{"retry_workflows": ["CI"]}\n',
         ".controlroom/release-steps.json": '{"steps": []}\n'}


def install(target, config, adopt=False):
    if not MANIFEST: raise SystemExit("This is an installed copy of the script. Run install and update from a Controlroom checkout.")
    target = Path(target).resolve(); target.mkdir(parents=True, exist_ok=True)
    old, legacy = read_lock(target)
    v1 = is_v1(target, old)
    agents = target / "AGENTS.md"
    project = project_section(agents.read_text(encoding="utf-8")) if agents.exists() else None
    # Plan every write first (path -> bytes), so nothing is written when the migration must stop.
    plan = {rel: (ROOT / rel).read_bytes() for rel in MANIFEST if rel != "AGENTS.md"}
    plan[".controlroom/config.json"] = (json.dumps(config, indent=2) + "\n").encode("utf-8")
    for folder in ("core", "philosophies"):
        for src in (ROOT / folder).rglob("*.md"):
            if folder == "philosophies" and src.parent.name != "repo-starter" and src.parent.name not in config["philosophies"]: continue
            plan[(Path(".controlroom") / src.relative_to(ROOT)).as_posix()] = src.read_bytes()
    # Pre-existing rule files Controlroom does not own: quote them under "## Project" before overwriting.
    moved = []
    for rel in RULE_FILES:
        dst = target / rel
        if not dst.exists() or rel in old or (v1 and rel in ("AGENTS.md", "CLAUDE.md")): continue
        text = dst.read_text(encoding="utf-8")
        if rel == "AGENTS.md": text = above_project(text)
        elif text.encode("utf-8") == plan[rel]: continue
        if text.strip(): moved.append(f"\n### Previous rules from `{rel}` (moved at install, review and trim)\n\n" + "\n".join("> " + l for l in text.strip().splitlines()) + "\n")
    if project: project = adopt_branches(project, adopt)
    if moved:
        project = (project or (ROOT / "templates/PROJECT.md").read_text(encoding="utf-8")).rstrip("\n") + "\n" + "".join(moved)
    plan["AGENTS.md"] = generate_agents(config, project).encode("utf-8")
    conflicts = []
    for rel in sorted(plan):
        dst = target / rel
        if not dst.exists(): continue
        if rel in old:
            if sha(dst) != old[rel]: conflicts.append(rel)
        elif rel in RULE_FILES: continue
        elif rel.startswith(".controlroom/") and dst.read_bytes() == plan[rel]: continue
        else: conflicts.append(rel)
    if "AGENTS.md" in conflicts:
        raise SystemExit("AGENTS.md was edited above '## Project' since it was installed. Nothing was changed. "
                         "Move those edits under '## Project' (or restore the installed text), then run again.")
    for rel in conflicts: del plan[rel]
    for rel, data in plan.items():
        dst = target / rel; dst.parent.mkdir(parents=True, exist_ok=True); dst.write_bytes(data)
    # Owner-edited starter files: written only when missing, never owned by the lock.
    for rel, data in SEEDS.items():
        if not (target / rel).exists(): (target / rel).parent.mkdir(parents=True, exist_ok=True); (target / rel).write_text(data, encoding="utf-8")
    # Files the old lock owned that are no longer installed (e.g. a deselected philosophy): delete if unchanged.
    stale = [rel for rel, h in old.items() if rel not in plan and rel not in conflicts and (target / rel).exists() and sha(target / rel) == h]
    for rel in stale: (target / rel).unlink()
    prune(target, stale)
    for d in ("changes", "status"): (target / d).mkdir(exist_ok=True)
    lock = {"schema_version": 1, "product": "Controlroom", "version": VERSION, "config": config,
            "files": {p: sha(target / p) for p in sorted(plan)}}
    lp = target / ".controlroom.lock"; old_version = json.loads(lp.read_text(encoding="utf-8")).get("version") if lp.exists() else None
    added = [r for r in lock["files"] if r not in old]; updated = [r for r, h in lock["files"].items() if r in old and old[r] != h]
    (target / ".controlroom.lock").write_text(json.dumps(lock, indent=2) + "\n", encoding="utf-8")
    apply_credit(target, config)
    if legacy: (target / ".repo-starter.lock").rename(target / ".repo-starter.lock.migrated")
    print(f"Controlroom {VERSION}: installed {len(plan)} files. Philosophies: {', '.join(config['philosophies']) or 'core only'}")
    if old_version and old_version != VERSION:
        print(f"What changed: {old_version} -> {VERSION}" + (" (MAJOR: read the notes in the pull request before relying on it)" if old_version.split(".")[0] != VERSION.split(".")[0] else ""))
        for label, names in (("Added", added), ("Updated", updated), ("Removed", stale)):
            if names: print(f"- {label} ({len(names)}): " + ", ".join(names))
        print("Release notes: the `changes/` fragments in the Controlroom checkout you updated from.")
    elif old_version: print(f"Already on {VERSION}: nothing changed in the installed files." if not (added or updated) else f"Same version {VERSION}; refreshed: " + ", ".join(added + updated))
    if legacy: print("Migrated from repo-starter: .repo-starter.lock renamed to .repo-starter.lock.migrated")
    if v1: print("Migrated from repo-starter v1: CLAUDE.md copy of the canon replaced.")
    if moved: print("Moved pre-existing rules under '## Project' in AGENTS.md; quote them in the pull request.")
    if stale: print("Removed files no longer installed:\n- " + "\n- ".join(stale))
    if conflicts: print("Preserved local files requiring manual review:\n- " + "\n- ".join(conflicts))
    mig = default_branch_issue(target, project_section((target / "AGENTS.md").read_text(encoding="utf-8")) or "") if old_version else None
    if mig: print(f"Owner action needed. Open an issue (label documentation) and link it in the update pull request.\nTitle: {mig[0]}\n{mig[1]}")
    return conflicts


def default_branch_issue(target, project):
    """Owner steps for 'main is the default branch'. Needed when Release differs from Integration and the repo's
    default branch is the integration branch. Prints the issue (title + body with direct links) for the agent to open."""
    integration = setting(project, "Integration branch", ""); release = setting(project, "Release branch", "main")
    if not integration or integration == release: return None
    try:
        url = subprocess.run(["git", "-C", str(target), "remote", "get-url", "origin"], capture_output=True, text=True).stdout.strip()
        m = re.search(r"github\.com[:/]([^/\s]+/[^/\s]+?)(?:\.git)?$", url)
        if not m: return None
        repo = m.group(1)
        default = subprocess.run(["gh", "api", f"repos/{repo}", "--jq", ".default_branch"], capture_output=True, text=True).stdout.strip()
    except OSError: return None
    if default != integration: return None
    base = f"https://github.com/{repo}/settings"
    return ("Make main the default branch", f"""`{release}` is what visitors and clones reach; `{integration}` is where work happens. Only the owner can do these steps (labels: documentation).

- [ ] Make `{release}` the default branch: {base}/branches (Default branch, switch icon, choose `{release}`).
- [ ] Protect `{release}` and `{integration}` and require the CI checks: {base}/rules
- [ ] Check that Actions can create issues and comments: {base}/actions (Workflow permissions: read and write).
- [ ] Re-point open pull requests that target `{release}`: each pull request page, Edit, base `{integration}`.
""")


def prune(target, removed):
    """Delete folders that held removed files, only when now empty."""
    folders = []
    for rel in sorted(removed, key=lambda r: -r.count("/")):
        d = (target / rel).parent
        while d != target and d.exists() and not any(d.iterdir()):
            d.rmdir(); folders.append(str(d.relative_to(target))); d = d.parent
    return folders


def uninstall(target, keep_agents=None):
    """keep_agents: None = ask (no terminal = keep), True = keep AGENTS.md, False = delete it."""
    target = Path(target).resolve(); lp = target / ".controlroom.lock"
    if not lp.exists(): raise SystemExit("No .controlroom.lock found. Refusing to guess what Controlroom owns.")
    files = json.loads(lp.read_text(encoding="utf-8")).get("files", {}); kept, removed = [], []
    if keep_agents is None and (target / "AGENTS.md").exists():
        keep_agents = ask("AGENTS.md holds the Project section. Delete it? [y/N] ").strip().lower() != "y"
    for rel, expected in files.items():
        p = target / rel
        if not p.exists(): continue
        if sha(p) != expected or (rel == "AGENTS.md" and keep_agents): kept.append(rel); continue
        p.unlink(); removed.append(rel)
    folders = prune(target, removed)
    remove_credit(target)
    lp.unlink()
    print(f"Removed {len(removed)} unchanged files. Kept {len(kept)} files. Removed {len(folders)} empty folders.")
    if kept: print("Kept (changed or declined):\n- " + "\n- ".join(kept))


def validate(target):
    target = Path(target); errors = []
    for f in ["AGENTS.md", "CLAUDE.md"]:
        if not (target / f).is_file(): errors.append(f"Missing {f}")
    lp = target / ".controlroom.lock"
    if lp.exists():
        try:
            for rel, h in json.loads(lp.read_text(encoding="utf-8")).get("files", {}).items():
                p = target / rel
                if not p.exists(): errors.append(f"Locked file missing: {rel}")
                elif sha(p) != h: errors.append(f"Locked file changed: {rel}")
        except Exception as e: errors.append(f"Invalid lock: {e}")
    if errors: print("Validation failed:\n- " + "\n- ".join(errors)); return 1
    print("Validation passed."); return 0


def sections(text):
    """Map '## N. Title' headings to their bodies."""
    out = {}
    for m in re.finditer(r"^(## \d+\..*?)$(.*?)(?=^## |\Z)", text, re.M | re.S): out[m.group(1)] = m.group(2).strip()
    return out


def parity(rs):
    """Gate for the repo-starter -> Controlroom transfer. rs = path to a repo-starter checkout."""
    rs = Path(rs).resolve(); errors = []
    _, rs_files = manifest(rs)
    for rel in rs_files:
        if rel not in MANIFEST: errors.append(f"repo-starter file not in Controlroom MANIFEST: {rel}")
        elif rel.startswith((".claude/", ".github/workflows/")) and (ROOT / rel).read_bytes() != (rs / rel).read_bytes():
            if rel != ".github/workflows/labels.yml" or (ROOT / rel).read_text().splitlines()[1:] != (rs / rel).read_text().splitlines()[1:]:
                errors.append(f"Differs from repo-starter: {rel}")
    base = sections((ROOT / "philosophies/repo-starter/instructions.md").read_text(encoding="utf-8"))
    for head, body in sections((rs / "AGENTS.md").read_text(encoding="utf-8")).items():
        if base.get(head) != body: errors.append(f"AGENTS.md section missing or changed in base philosophy: {head}")
    version = (rs / "MANIFEST.txt").read_text().splitlines()[0].removeprefix("# version").strip()
    cfg = {"schema_version": 1, "profile": "parity", "philosophies": ["engineering"], "language": "en"}

    def fake_install(t, lock_order="path-first"):
        """A repo-starter install as its paste prompt produces it, with a filled Project section."""
        for rel in rs_files:
            (t / rel).parent.mkdir(parents=True, exist_ok=True); shutil.copy2(rs / rel, t / rel)
        agents = (t / "AGENTS.md").read_text(encoding="utf-8")
        project = project_section(agents).replace("- Stack: Markdown.", "- Stack: Parity test stack.")
        (t / "AGENTS.md").write_text(above_project(agents) + project, encoding="utf-8")
        rows = [(r, sha(t / r)) for r in rs_files]
        body = "".join(f"{r} {h}\n" if lock_order == "path-first" else f"{h}  {r}\n" for r, h in rows)
        if lock_order != "none": (t / ".repo-starter.lock").write_text(f"version {version}\n" + body, encoding="utf-8")
        return project

    def case(name, fn):
        with tempfile.TemporaryDirectory() as d:
            try: fn(Path(d))
            except AssertionError as e: errors.append(f"{name}: {e}")
            except SystemExit as e: errors.append(f"{name}: stopped: {e}")

    def migrate(t):
        project = fake_install(t)
        (t / ".claude/skills/tdd/SKILL.md").write_text("owner edit\n", encoding="utf-8")
        conflicts = install(t, cfg)
        assert project_section((t / "AGENTS.md").read_text(encoding="utf-8")) == project, "'## Project' not kept byte for byte"
        assert conflicts == [".claude/skills/tdd/SKILL.md"], f"conflicts wrong: {conflicts}"
        assert (t / ".claude/skills/tdd/SKILL.md").read_text() == "owner edit\n", "owner-edited file overwritten"
        assert not (t / ".repo-starter.lock").exists(), "legacy lock not retired"
        assert all((t / rel).exists() for rel in rs_files), "file lost in migration"
        assert validate(t) == 0

    def sha256sum_order(t):
        fake_install(t, "hash-first"); install(t, cfg)
        assert (t / ".controlroom.lock").exists()

    def edited_canon_stops(t):
        fake_install(t)
        (t / "AGENTS.md").write_text("Owner canon edit.\n" + (t / "AGENTS.md").read_text(encoding="utf-8"), encoding="utf-8")
        (t / "GEMINI.md").write_text("Owner Gemini rules.\n", encoding="utf-8")
        before = {p: p.read_bytes() for p in t.rglob("*") if p.is_file()}
        try: install(t, cfg); raise AssertionError("migration went ahead over an edited AGENTS.md")
        except SystemExit: pass
        assert before == {p: p.read_bytes() for p in t.rglob("*") if p.is_file()}, "files changed although migration stopped"

    def v1_upgrade(t):
        # v1 shipped only AGENTS.md and a full copy as CLAUDE.md; anything else is the owner's.
        fake_install(t, "none")
        shutil.rmtree(t / ".claude"); shutil.rmtree(t / ".github")
        shutil.copy2(t / "AGENTS.md", t / "CLAUDE.md")
        (t / ".github").mkdir()
        (t / ".github/copilot-instructions.md").write_text("Owner Copilot rule.\n", encoding="utf-8")
        (t / ".github/pull_request_template.md").write_text("Owner template.\n", encoding="utf-8")
        conflicts = install(t, cfg)
        agents = (t / "AGENTS.md").read_text(encoding="utf-8")
        assert (t / "CLAUDE.md").read_bytes() == (ROOT / "CLAUDE.md").read_bytes(), "v1 CLAUDE.md not replaced"
        assert "Previous rules from `CLAUDE.md`" not in agents and "Previous rules from `AGENTS.md`" not in agents, "v1 canon copy quoted"
        assert "> Owner Copilot rule." in project_section(agents), "owner Copilot rules lost"
        assert (t / ".github/pull_request_template.md").read_text() == "Owner template.\n", "owner PR template overwritten"
        assert ".github/pull_request_template.md" in conflicts, "owner PR template not reported"

    for name, fn in [("migration", migrate), ("sha256sum-order lock", sha256sum_order),
                     ("edited AGENTS.md", edited_canon_stops), ("v1 upgrade", v1_upgrade)]:
        case(name, fn)
    if errors: print("Parity failed:\n- " + "\n- ".join(errors)); return 1
    print(f"Parity passed: Controlroom {VERSION} covers repo-starter {version}."); return 0


def check_update(target, upstream):
    """Zero-token update check (no AI). Returns (flagged, markdown report).
    Flags a newer minor/major version, or changed rule files (core, selected philosophies,
    the workflow text in AGENTS.md, design/PHILOSOPHY.md). Patch-only changes are ignored."""
    target, upstream = Path(target), Path(upstream)
    lp = target / ".controlroom.lock"
    if not lp.exists() or not (upstream / "MANIFEST.txt").is_file(): return False, ""
    lock = json.loads(lp.read_text(encoding="utf-8")); files = lock.get("files", {})
    have = str(lock.get("version", "0.0.0")); new, _ = manifest(upstream)
    key = lambda v: [int(x) for x in re.findall(r"\d+", v)[:3]] + [0, 0, 0]
    a, b = key(have)[:3], key(new)[:3]
    kind = "major" if b[0] > a[0] else "minor" if b[:2] > a[:2] else "patch" if b > a else ""
    if not kind: return False, ""
    changed = []
    cfg = lock.get("config", {}).get("philosophies", [])
    for folder in ("core", "philosophies"):
        for src in sorted((upstream / folder).rglob("*.md")):
            if folder == "philosophies" and src.parent.name not in ["repo-starter"] + cfg: continue
            rel = (Path(".controlroom") / src.relative_to(upstream)).as_posix()
            if files.get(rel) != sha(src): changed.append(rel)
    ph = "design/PHILOSOPHY.md"
    if (upstream / ph).is_file() and ph in files and files[ph] != sha(upstream / ph): changed.append(ph)
    agents, wf = target / "AGENTS.md", upstream / "templates/AGENTS.workflow.md"
    if agents.is_file() and wf.is_file() and wf.read_text(encoding="utf-8").strip() not in agents.read_text(encoding="utf-8"):
        changed.append("AGENTS.md (workflow rules)")
    if kind == "patch" and not changed: return False, ""
    lines = [f"Controlroom {new} is available (installed: {have}, {kind} update).", ""]
    if changed: lines += ["Rules or philosophy text changed:"] + [f"- `{c}`" for c in changed] + [""]
    lines += ["To update, tell your AI: `update controlroom`. Until then nothing changes and no tokens are used.",
              "", "_Posted by the `update-check` workflow (no AI). It keeps this one issue current._"]
    return True, "\n".join(lines) + "\n"


def package(output):
    out = Path(output); out.parent.mkdir(parents=True, exist_ok=True)
    with zipfile.ZipFile(out, "w", zipfile.ZIP_DEFLATED) as z:
        for p in ROOT.rglob("*"):
            if p.is_file() and ".git" not in p.parts and p.resolve() != out.resolve(): z.write(p, p.relative_to(ROOT.parent))
    print(out)


def release_stop_test():
    with tempfile.TemporaryDirectory() as d:
        t = Path(d)
        g = lambda *a: subprocess.run(["git", "-C", d, "-c", "user.name=t", "-c", "user.email=t@t", *a], check=True, capture_output=True)
        g("init", "-q", "-b", "main"); (t / "AGENTS.md").write_text("## Project\n\n- Integration branch: dev\n- Release branch: main\n- Release after features: 2\n")
        (t / "changes").mkdir(); (t / "changes/README.md").write_text("x"); g("add", "."); g("commit", "-qm", "base"); g("checkout", "-qb", "dev")
        assert release_check(t) == 0
        for i, kind in enumerate(["Added", "Fixed", "Added"]):
            (t / f"changes/{i}-x.md").write_text(f"Type: {kind}\nSummary: s\nBreaking: no\n"); g("add", "."); g("commit", "-qm", str(i))
            assert release_check(t) == (3 if i == 2 else 0), f"release stop wrong after {kind}"
        g("checkout", "-q", "main"); g("checkout", "dev", "--", "changes"); g("commit", "-qm", "squash release"); g("checkout", "-q", "dev")
        assert release_check(t) == 0, "released fragments must not count after a squash or rebase release"
        (t / "changes/9-y.md").write_text("Type: Added\nSummary: s\nBreaking: no\n"); g("add", "."); g("commit", "-qm", "9")
        assert release_check(t) == 0, "one new Added is below the limit"
        (t / "AGENTS.md").write_text("## Project\n\n- Release after features: 0\n"); assert release_check(t) == 0, "unset branch must not stop"


def english_only_check():
    """Fail if any tracked text file contains Swedish letters or common Swedish words."""
    letters = re.compile("[\u00e5\u00e4\u00f6\u00c5\u00c4\u00d6]")
    words = re.compile(r"\b(och|inte|eller|rekommenderas|testa|avsluta|prioritera|svenska)\b", re.I)
    bad = []
    for f in sorted(ROOT.rglob("*")):
        rel = f.relative_to(ROOT)
        if not f.is_file() or ".git" in rel.parts or rel == Path("scripts/controlroom.py"): continue
        try: text = f.read_text(encoding="utf-8")
        except (UnicodeDecodeError, OSError): continue
        for n, line in enumerate(text.splitlines(), 1):
            if letters.search(line) or words.search(line): bad.append(f"{rel}:{n}")
    assert not bad, "Non-English text found (Controlroom is English-only): " + ", ".join(bad)


def update_check_test(t):
    """check-update: silent when current, silent for patch-only, flags minor and rule changes."""
    with tempfile.TemporaryDirectory() as d:
        up = Path(d)
        for rel in ("MANIFEST.txt", "templates/AGENTS.workflow.md", "design/PHILOSOPHY.md"):
            (up / rel).parent.mkdir(parents=True, exist_ok=True); shutil.copy2(ROOT / rel, up / rel)
        for folder in ("core", "philosophies"): shutil.copytree(ROOT / folder, up / folder)
        assert check_update(t, up) == (False, ""), "same version must not be flagged"
        man = (up / "MANIFEST.txt").read_text(encoding="utf-8"); x, y, z = VERSION.split(".")
        def bump(v): (up / "MANIFEST.txt").write_text(man.replace(f"# version {VERSION}", f"# version {v}", 1), encoding="utf-8")
        bump(f"{x}.{y}.{int(z) + 1}")
        assert check_update(t, up)[0] is False, "patch-only must not be flagged"
        (up / "core/00-language.md").write_text("new rule\n", encoding="utf-8")
        flagged, report = check_update(t, up)
        assert flagged and ".controlroom/core/00-language.md" in report, "changed rule file must be flagged"
        shutil.copy2(ROOT / "core/00-language.md", up / "core/00-language.md")
        bump(f"{x}.{int(y) + 1}.0")
        flagged, report = check_update(t, up)
        assert flagged and "minor update" in report and "update controlroom" in report

WATCHED = ("AGENTS.md", "MANIFEST.txt", "core/", "philosophies/", "contexts/", "templates/", ".claude/", ".github/workflows/", "scripts/controlroom.py")


def readme_check(base):
    """0 = README is current enough: no watched file changed, README.md changed too, or a new fragment says 'README: unchanged'."""
    git = lambda *a: subprocess.run(["git", "-C", str(ROOT), *a], capture_output=True, text=True)
    d = git("diff", "--name-only", "--diff-filter=ACDMR", f"{base}...HEAD")
    if d.returncode: raise SystemExit(f"git could not diff against {base}: {d.stderr.strip()}")
    files = d.stdout.split()
    hit = [f for f in files if f.startswith(WATCHED) or f in WATCHED]
    if not hit or "README.md" in files: print("README check passed."); return 0
    frags = [f for f in files if f.startswith("changes/") and f != "changes/README.md" and (ROOT / f).is_file()]
    if any(re.search(r"^README:\s*unchanged\s*$", (ROOT / f).read_text(encoding="utf-8"), re.M) for f in frags):
        print("README check passed: fragment says README: unchanged."); return 0
    print("README CHECK FAILED: rules or features changed but README.md did not.\nChanged: " + ", ".join(hit[:8]) +
          "\nUpdate README.md, or add the line 'README: unchanged' to this pull request's changes/ fragment.")
    return 1


def readme_selftest():
    text = (ROOT / "README.md").read_text(encoding="utf-8").lower() if (ROOT / "README.md").is_file() else ""
    assert text, "README.md is missing"
    assert "README.md" not in MANIFEST, "README.md must not be installed into target repositories"
    missing = [n for n in PHILOSOPHIES + ["repo-starter"] if n not in text]
    assert not missing, f"README.md does not mention: {missing}"


def self_test():
    english_only_check()
    readme_selftest()
    missing = [rel for rel in MANIFEST if not (ROOT / rel).is_file()]
    assert not missing, f"MANIFEST paths missing from Controlroom: {missing}"
    cfg = {"schema_version": 1, "profile": "test", "philosophies": ["engineering", "work"], "language": "en"}
    with tempfile.TemporaryDirectory() as d:
        t = Path(d)
        (t / "CLAUDE.md").write_text("Use tabs.\n", encoding="utf-8")
        install(t, cfg)
        agents = (t / "AGENTS.md").read_text(encoding="utf-8")
        assert "> Use tabs." in project_section(agents), "pre-existing CLAUDE.md rules were not moved under Project"
        assert validate(t) == 0
        update_check_test(t)
        assert (t / "scripts/controlroom.py").is_file(), "update must install scripts/controlroom.py"
        assert (t / ".controlroom/ci.json").is_file(), "ci.json seed missing"
        (t / ".controlroom/ci.json").write_text('{"retry_workflows": ["Build"]}\n', encoding="utf-8")
        for cmd in ("version", "validate", "release-check"):
            r = subprocess.run([sys.executable, str(t / "scripts/controlroom.py"), cmd, str(t)] if cmd != "version" else [sys.executable, str(t / "scripts/controlroom.py"), cmd], capture_output=True, text=True)
            assert r.returncode == 0, f"installed script cannot run {cmd}: {r.stderr}"
        (t / "AGENTS.md").write_text(above_project(agents) + "## Project\n\n- Goal: kept\n", encoding="utf-8")
        assert validate(t) == 0, "filling Project must not count as a change"
        install(t, cfg)
        assert project_section((t / "AGENTS.md").read_text(encoding="utf-8")) == "## Project\n\n- Goal: kept\n"
        assert "Build" in (t / ".controlroom/ci.json").read_text(encoding="utf-8"), "owner-edited ci.json overwritten"
        # Branch settings: an update keeps the owner's value, proposes one when unset, adopts only on approval.
        old = (t / "AGENTS.md").read_text(encoding="utf-8")
        (t / "AGENTS.md").write_text(old.replace("- Goal: kept\n", "- Goal: kept\n- Integration branch: develop\n"), encoding="utf-8")
        install(t, cfg)
        assert "Integration branch: develop" in (t / "AGENTS.md").read_text(encoding="utf-8"), "owner branch overwritten"
        (t / "AGENTS.md").write_text(old, encoding="utf-8")
        install(t, cfg)
        assert "Integration branch" not in project_section((t / "AGENTS.md").read_text(encoding="utf-8")), "branch set without approval"
        install(t, cfg, adopt=True)
        assert setting(project_section((t / "AGENTS.md").read_text(encoding="utf-8")), "Integration branch", "") == "dev"
        (t / "AGENTS.md").write_text(old, encoding="utf-8")
        release_stop_test()
        assert default_branch_issue(t, "## Project\n- Integration branch: dev\n- Release branch: main\n") is None, "no remote must mean no issue"
        (t / ".controlroom/core/00-language.md").write_text("owner edit\n", encoding="utf-8")
        install(t, dict(cfg, philosophies=["engineering"]))
        assert (t / ".controlroom/core/00-language.md").read_text() == "owner edit\n", "edited .controlroom file overwritten"
        assert not (t / ".controlroom/philosophies/work").exists(), "deselected philosophy left behind"
        (t / ".controlroom/core/00-language.md").write_bytes((ROOT / "core/00-language.md").read_bytes())
        sys.stdin = open("/dev/null") if Path("/dev/null").exists() else sys.stdin
        (t / "README.md").write_text("# Demo\n", encoding="utf-8")
        install(t, dict(cfg, credit_line=False)); assert "Controlroom" not in (t / "README.md").read_text(encoding="utf-8"), "credit added after no"
        install(t, dict(cfg, credit_line=True)); install(t, dict(cfg, credit_line=True))
        assert (t / "README.md").read_text(encoding="utf-8").count("controlroom-credit") == 1, "credit line missing or duplicated"
        uninstall(t, keep_agents=True)
        assert (t / "README.md").read_text(encoding="utf-8") == "# Demo\n", "credit line not removed on uninstall"
        (t / ".controlroom.lock").write_text("{}", encoding="utf-8")
        install(t, cfg)
        uninstall(t)
        assert (t / "AGENTS.md").exists(), "no terminal must mean keep AGENTS.md"
        (t / ".controlroom.lock").write_text("{}", encoding="utf-8")
        install(t, cfg)
        uninstall(t, keep_agents=False)
        assert not (t / "AGENTS.md").exists() and not (t / ".claude").exists() and not (t / ".controlroom.lock").exists()
    print("Self-test passed.")


def main():
    ap = argparse.ArgumentParser(); sub = ap.add_subparsers(dest="cmd", required=True)
    sub.add_parser("configure")
    for name in ("install", "update"):
        p = sub.add_parser(name); p.add_argument("target"); p.add_argument("--config"); p.add_argument("--non-interactive", action="store_true"); p.add_argument("--adopt-branches", action="store_true", help="owner approved: add dev/main branch settings to ## Project")
    p = sub.add_parser("uninstall"); p.add_argument("target")
    g = p.add_mutually_exclusive_group()
    g.add_argument("--yes", dest="keep_agents", action="store_false", default=None, help="owner said: delete AGENTS.md")
    g.add_argument("--keep-agents", dest="keep_agents", action="store_true", help="owner said: keep AGENTS.md")
    p = sub.add_parser("release-check", help="release stop: exit 3 when too many Added changes wait for release"); p.add_argument("target", nargs="?", default=".")
    p = sub.add_parser("validate"); p.add_argument("target")
    p = sub.add_parser("parity", help="check Controlroom covers a repo-starter checkout"); p.add_argument("repo_starter")
    p = sub.add_parser("check-update", help="zero-token check against a Controlroom checkout; exit 10 when an update is worth flagging"); p.add_argument("target"); p.add_argument("upstream")
    p = sub.add_parser("package"); p.add_argument("--output", required=True)
    p = sub.add_parser("readme-check", help="fail when rules/features changed without a README.md update"); p.add_argument("base", nargs="?", default="origin/main")
    sub.add_parser("self-test")
    sub.add_parser("version")
    a = ap.parse_args()
    if a.cmd == "configure":
        out = Path("controlroom.config.json"); out.write_text(json.dumps(choose(), indent=2) + "\n"); print(f"Wrote {out}. Review it before installation.")
    elif a.cmd in ("install", "update"):
        if a.config and not a.non_interactive: raise SystemExit("To bypass the question, --config must be combined with --non-interactive")
        if a.non_interactive:
            if not a.config: raise SystemExit("--non-interactive requires --config")
            cfg = load_config(a.config)
        elif a.cmd == "update" and (Path(a.target) / ".controlroom/config.json").exists():
            cfg = load_config(Path(a.target) / ".controlroom/config.json"); print("Keeping the existing Controlroom philosophy selection.")
            if "credit_line" not in cfg and (credit := ask_credit()) is not None: cfg["credit_line"] = credit
        else: cfg = choose()
        install(a.target, cfg, a.adopt_branches)
    elif a.cmd == "uninstall": uninstall(a.target, a.keep_agents)
    elif a.cmd == "release-check": raise SystemExit(release_check(a.target))
    elif a.cmd == "validate": raise SystemExit(validate(a.target))
    elif a.cmd == "readme-check": raise SystemExit(readme_check(a.base))
    elif a.cmd == "parity": raise SystemExit(parity(a.repo_starter))
    elif a.cmd == "check-update":
        flagged, report = check_update(a.target, a.upstream); print(report, end=""); raise SystemExit(10 if flagged else 0)
    elif a.cmd == "package": package(a.output)
    elif a.cmd == "self-test": self_test()
    elif a.cmd == "version": print(VERSION)


if __name__ == "__main__": main()
