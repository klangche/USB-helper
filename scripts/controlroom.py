#!/usr/bin/env python3
"""Controlroom reference installer: install, update, uninstall, validate, parity, package."""
import argparse, os, time, contextlib, hashlib, io, json, re, shutil, subprocess, sys, tempfile, zipfile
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


CREDIT = "<!-- controlroom-credit -->\nBuilt with [Control Room](https://github.com/klangche/Control-Room).\n"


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


OLD_CREDIT = "<!-- controlroom-credit -->\nBuilt with [Controlroom](https://github.com/klangche/Controlroom).\n"


def remove_credit(target):
    readme = Path(target) / "README.md"
    if readme.is_file():
        text = readme.read_text(encoding="utf-8")
        for c in (CREDIT, OLD_CREDIT):
            if c in text: text = text.replace("\n" + c, "").replace(c, "")
        readme.write_text(text, encoding="utf-8")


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


def skill_description(text):
    """First sentence of a SKILL.md `description:` frontmatter value (folded lines allowed)."""
    m = re.search(r"^description:\s*(.*?)(?=^\S|^---)", text, re.M | re.S)
    d = " ".join(m.group(1).split()) if m else ""
    return d.split(". ")[0].rstrip(".") + "." if d else ""


def retry_trigger(data, target):
    """retry-no-runner trigger: default names plus the owner's .controlroom/ci.json names (GitHub documents no wildcard)."""
    names = ["ci", "CI", "Branch screenshots"]
    try: names += json.loads((Path(target) / ".controlroom/ci.json").read_text(encoding="utf-8")).get("retry_workflows", [])
    except (OSError, ValueError, AttributeError): pass
    names = list(dict.fromkeys(n for n in names if isinstance(n, str)))
    return re.sub(rb"(?m)^    workflows: \[.*\]$", ("    workflows: " + json.dumps(names)).encode(), data, count=1)


def generate_copilot(config, target, plan):
    """Generated Copilot instructions: selected philosophies plus every skill, including ones the owner added by hand."""
    skills = {}
    for d in sorted((Path(target) / ".claude/skills").glob("*/SKILL.md")): skills[d.parent.name] = d
    text = {n: p.read_text(encoding="utf-8") for n, p in skills.items()}
    for rel, data in plan.items():
        m = re.fullmatch(r"\.claude/skills/([^/]+)/SKILL\.md", rel)
        if m: text[m.group(1)] = data.decode("utf-8")
    lines = ["---", 'applyTo: "**"', "---", "",
             "<!-- Generated by Controlroom from .controlroom/config.json and .claude/skills/. Do not edit: update regenerates it. "
             "Put your own Copilot rules in another file under .github/instructions/. -->", "",
             "Follow `AGENTS.md` in the repository root, the canon for all agents.", "",
             "Selected philosophies: " + (", ".join(config["philosophies"]) or "core only") + ".", "",
             "When a task matches a skill below, open its file and follow it before starting:", ""]
    lines += [f"- `.claude/skills/{n}/SKILL.md`: {skill_description(t)}".rstrip() for n, t in sorted(text.items())]
    return "\n".join(lines) + "\n"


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


SEEDS = {".controlroom/ci.json": '{"retry_workflows": ["CI", "Branch screenshots"]}\n',
         ".controlroom/release-steps.json": '{"steps": []}\n',
         ".controlroom/version.json": '{"file": ""}\n'}


def functions_md(skills):
    """Generated list of callable skills (name + first sentence of the description), read from the installed SKILL.md files."""
    rows = []
    for rel, data in sorted(skills.items()):
        m = re.match(r"---\nname: (.+)\ndescription: (.+)\n", data.decode("utf-8"))
        if m:
            first = re.split(r"(?<=[.])\s", m[2].strip())[0]
            rows.append(f"| `{m[1].strip()}` | {first} |")
    return ("# Controlroom functions\n\nGenerated at install and update from the installed skills. Do not edit. Never loaded automatically: open it when you want to know what to ask for.\n\n"
            "Say the name (for example \"grill me\") or just describe the task; the agent loads the skill only when needed.\n\n| Function | What it does |\n|---|---|\n" + "\n".join(rows) + "\n")


def install(target, config, adopt=False):
    if not MANIFEST: raise SystemExit("This is an installed copy of the script. Run install and update from a Controlroom checkout.")
    target = Path(target).resolve(); target.mkdir(parents=True, exist_ok=True)
    old, legacy = read_lock(target)
    v1 = is_v1(target, old)
    agents = target / "AGENTS.md"
    project = project_section(agents.read_text(encoding="utf-8")) if agents.exists() else None
    # Plan every write first (path -> bytes), so nothing is written when the migration must stop.
    plan = {rel: (ROOT / rel).read_bytes() for rel in MANIFEST if rel != "AGENTS.md"}
    plan[".controlroom/FUNCTIONS.md"] = functions_md({r: d for r, d in plan.items() if re.fullmatch(r"\.claude/skills/[^/]+/SKILL\.md", r)}).encode("utf-8")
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
    if ".github/workflows/retry-no-runner.yml" in plan: plan[".github/workflows/retry-no-runner.yml"] = retry_trigger(plan[".github/workflows/retry-no-runner.yml"], target)
    plan[".github/instructions/controlroom.instructions.md"] = generate_copilot(config, target, plan).encode("utf-8")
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
    seeded = []
    for rel, data in SEEDS.items():
        if not (target / rel).exists(): (target / rel).parent.mkdir(parents=True, exist_ok=True); (target / rel).write_text(data, encoding="utf-8"); seeded.append(rel)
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
    print("Tell the owner: what Controlroom can do is listed in .controlroom/FUNCTIONS.md (say e.g. \"grill me\").")
    print("Next: offer the instruction audit once (skill `instruction-audit`): clashes, overlaps and old rules in existing AI instructions. Read-only; change nothing without a yes.")
    if old_version and old_version != VERSION:
        print(f"What changed: {old_version} -> {VERSION}" + (" (MAJOR: read the notes in the pull request before relying on it)" if old_version.split(".")[0] != VERSION.split(".")[0] else ""))
        for label, names in (("Added", added), ("Updated", updated), ("Removed", stale)):
            if names: print(f"- {label} ({len(names)}): " + ", ".join(names))
        print("Release notes: the `changes/` fragments in the Controlroom checkout you updated from.")
    elif old_version: print(f"Already on {VERSION}: nothing changed in the installed files." if not (added or updated) else f"Same version {VERSION}; refreshed: " + ", ".join(added + updated))
    if old_version and ".controlroom/version.json" in seeded:
        print("Migration (3.28.0): pull requests no longer edit the version; the `version` workflow sets it after merge from `changes/` fragments (optional `Bump:` line). "
              "Ask the owner which file holds the project's version (for example VERSION or package.json) and put its path in `.controlroom/version.json` as {\"file\": \"<path>\"}; empty keeps it off. Drop manual version bumps from open pull requests.")
    screenshots_migration(target, old_version)
    if legacy: print("Migrated from repo-starter: .repo-starter.lock renamed to .repo-starter.lock.migrated")
    if v1: print("Migrated from repo-starter v1: CLAUDE.md copy of the canon replaced.")
    if moved: print("Moved pre-existing rules under '## Project' in AGENTS.md; quote them in the pull request.")
    if stale: print("Removed files no longer installed:\n- " + "\n- ".join(stale))
    if conflicts: print("Preserved local files requiring manual review:\n- " + "\n- ".join(conflicts))
    mig = owner_steps_issue(target, project_section((target / "AGENTS.md").read_text(encoding="utf-8")) or "") if old_version else None
    if mig: print(f"Owner action needed. Open an issue (label documentation, a click-by-click guide in English) and link it in the update pull request.\nTitle: {mig[0]}\n{mig[1]}")
    return conflicts


def screenshots_migration(target, old_version):
    """Update only: no .controlroom/screenshots.json yet. Ask once; write custom (own flow, untouched) or none only on a yes."""
    f = Path(target) / ".controlroom/screenshots.json"
    if not old_version or f.exists(): return
    wf = Path(target) / ".github/workflows"
    own = sorted(w.name for w in wf.glob("*.y*ml") if "screenshot" in w.name.lower() and f".github/workflows/{w.name}" not in MANIFEST) if wf.is_dir() else []
    if own:
        print(f"This repository has its own screenshot flow ({', '.join(own)}). Controlroom will not touch it. Set type custom so Controlroom says so honestly?")
        kind, raw = "custom", ask("Write {\"type\": \"custom\"}? [Y/n] ").strip().lower()
        yes = raw in ("y", "yes")
    else:
        print("No screenshots.json. Does this project have no visual output at all (no web page, app window or CLI worth showing)?")
        kind, raw = "none", ask("Write {\"type\": \"none\"}? [y/N] ").strip().lower()
        yes = raw in ("y", "yes")
    if yes:
        f.parent.mkdir(parents=True, exist_ok=True); f.write_text(json.dumps({"type": kind}) + "\n", encoding="utf-8")
        print(f"Wrote .controlroom/screenshots.json: type {kind}.")
    elif not raw:
        print(f"Unanswered (no terminal): ask the owner once, then write .controlroom/screenshots.json with type {kind}, or set type app, web, url or cli (see README).")
    else: print("Left unset: set a type in .controlroom/screenshots.json when ready (app, web, url, cli, none or custom).")


STEP_NOTE = {"open": "open", "done": "done, checked", "unknown": "could not be checked"}


def gh_api(path):
    """Read-only GitHub API call through gh. Returns parsed JSON, or None when it cannot be read."""
    try:
        r = subprocess.run(["gh", "api", path], capture_output=True, text=True)
        return json.loads(r.stdout) if r.returncode == 0 and r.stdout.strip() else None
    except (OSError, ValueError): return None


def ruleset_missing(rs, branches, checks):
    """What a ruleset still lacks to protect `branches` as the guide describes. Empty list = complete."""
    miss = []
    if rs.get("enforcement") != "active": miss.append("Enforcement status is not Active")
    inc = (rs.get("conditions") or {}).get("ref_name", {}).get("include", [])
    for b in branches:
        if not any(i in ("~ALL", f"refs/heads/{b}") or (b == "~DEFAULT_BRANCH") for i in inc): miss.append(f"target `{b}` is not listed")
    rules = {r.get("type"): r for r in rs.get("rules", [])}
    for t, label in (("deletion", "Restrict deletions"), ("non_fast_forward", "Block force pushes"), ("pull_request", "Require a pull request before merging"), ("required_status_checks", "Require status checks to pass")):
        if t not in rules: miss.append(f"`{label}` is not ticked")
    have = {c.get("context") for c in (rules.get("required_status_checks", {}).get("parameters") or {}).get("required_status_checks", [])}
    for c in checks:
        if c not in have: miss.append(f"check `{c}` is not listed")
    if not any(b.get("actor_type") == "RepositoryRole" and b.get("actor_id") == 5 and b.get("bypass_mode") == "always" for b in rs.get("bypass_actors", [])):
        miss.append("Repository admin is not on the bypass list (Always allow)")
    return miss


def required_checks(repo, branches, target, api):
    """Check names, read from the repo itself: existing branch protection and rulesets first, else the installed workflows' job names."""
    names = []
    for b in branches:
        p = api(f"repos/{repo}/branches/{b}/protection")
        names += ((p or {}).get("required_status_checks") or {}).get("contexts", [])
    for rs in api(f"repos/{repo}/rulesets") or []:
        d = api(f"repos/{repo}/rulesets/{rs.get('id')}") or {}
        for r in d.get("rules", []):
            names += [c.get("context") for c in (r.get("parameters") or {}).get("required_status_checks", [])]
    if not names:
        for wf in ("ci", "merge-order", "pr-target"):
            f = target / ".github/workflows" / f"{wf}.yml"
            if f.exists():
                m = re.search(r"^jobs:\s*\n\s{2}([\w-]+):", f.read_text(encoding="utf-8"), re.M)
                if m: names.append(m.group(1))
    return list(dict.fromkeys(n for n in names if n))


def owner_steps_issue(target, project, api=gh_api, repo=None):
    """Owner steps as a click-by-click guide. Each step's state comes from the GitHub API (done, checked / open /
    could not be checked). Returns (title, body) for the agent to open, or None when there is nothing to do or no remote."""
    release = setting(project, "Release branch", "main"); integration = setting(project, "Integration branch", "") or release
    if repo is None:
        try:
            url = subprocess.run(["git", "-C", str(target), "remote", "get-url", "origin"], capture_output=True, text=True).stdout.strip()
        except OSError: return None
        m = re.search(r"github\.com[:/]([^/\s]+/[^/\s]+?)(?:\.git)?$", url)
        if not m: return None
        repo = m.group(1)
    info = api(f"repos/{repo}")
    if not info: return None
    base = f"https://github.com/{repo}/settings"; branches = list(dict.fromkeys([release, integration]))
    checks = required_checks(repo, branches, Path(target), api); steps = []
    # 1. Default branch
    if integration != release:
        st = "done" if info.get("default_branch") == release else "open"
        steps.append(("Make `%s` the default branch" % release, st, f"""1. Open {base}/branches
2. Under **Default branch** click the switch icon (two arrows) next to `{info.get('default_branch')}`.
3. In the list pick `{release}`, then click **Update**.
4. Click **I understand, update the default branch.** in the confirmation box.
Result: the **Default branch** section shows `{release}`."""))
    # 2. Ruleset
    name = "protect-" + "-".join(branches)
    sets = [api(f"repos/{repo}/rulesets/{r.get('id')}") for r in (api(f"repos/{repo}/rulesets") or [])]
    sets = [s for s in sets if s]; best = None
    if api(f"repos/{repo}/rulesets") is None: st = "unknown"
    elif any(not ruleset_missing(s, branches, checks) for s in sets): st = "done"
    else:
        st = "open"; named = [s for s in sets if s.get("name") == name]
        best = ruleset_missing(named[0], branches, checks) if named else None
    pat = "".join(f"""   - Click **Add target**, then **Include by pattern**. Type `{b}` and click **Add Inclusion pattern**.\n""" for b in branches)
    chk = "\n".join(f"   - Click **Add checks**, type `{c}`, pick it from the list." for c in checks) or "   - Click **Add checks** and pick each check shown for a pull request."
    note = f"\nStill missing in the existing ruleset: " + "; ".join(best) + "." if best else ""
    steps.append((f"Protect {' and '.join('`%s`' % b for b in branches)} (one ruleset)", st, f"""1. Open {base}/rules
2. Click **New ruleset**, then **New branch ruleset**.
3. In **Ruleset Name** type `{name}`.
4. Set **Enforcement status** to **Active**.
5. Under **Bypass list** click **Add bypass**, tick **Repository admin** (role), set **Bypass mode** to **Always allow**, and click **Add selected**. (This lets the owner merge when a check is stuck.)
6. Under **Target branches**:
{pat}   All of {', '.join('`%s`' % b for b in branches)} must now be listed.
7. Under **Rules** tick exactly these, nothing else:
   - **Restrict deletions**
   - **Block force pushes**
   - **Require a pull request before merging** (leave its sub-options at their defaults; set **Required approvals** to `0` if the owner works alone)
   - **Require status checks to pass**
8. Inside **Require status checks to pass**:
{chk}
   - {len(checks)} check(s) must be listed. Leave **Require branches to be up to date before merging** unticked (ticked, every pull request must be rebased after every merge).
   - Tick **Do not require status checks on creation** (so new branches can be created).
9. Do **not** tick: **Restrict creations**, **Restrict updates**, **Require linear history** (releases are merged with a merge commit, so linear history would block them), **Require signed commits**, **Require deployments to succeed**, **Require code scanning results**, **Automatically request Copilot code review**.
10. Scroll to the bottom and click **Create** (or **Save changes** when editing).
Result: the ruleset list shows `{name}`, status **Active**, applies to {len(branches)} branch(es).
If a ruleset with this name already exists: open it and check each point above instead of creating a new one. Add what is missing.{note}"""))
    # 3. Delete head branches
    st = "unknown" if "delete_branch_on_merge" not in info else "done" if info["delete_branch_on_merge"] else "open"
    steps.append(("Delete head branches after merge", st, f"""1. Open {base}
2. Scroll to the section **Pull Requests**.
3. Tick **Automatically delete head branches**. (It saves by itself.)
Result: the box stays ticked after you reload the page."""))
    # 4. Actions can write (the API does not show it to this token)
    steps.append(("Let Actions write", "unknown", f"""1. Open {base}/actions
2. Scroll to **Workflow permissions**.
3. Select **Read and write permissions**.
4. Click **Save** under that section.
Result: after reload, **Read and write permissions** is still selected."""))
    # 5. Open pull requests with the wrong base
    if integration != release:
        prs = api(f"repos/{repo}/pulls?state=open&base={release}&per_page=100")
        wrong = [p for p in prs or [] if p.get("head", {}).get("ref") != integration and not p.get("head", {}).get("ref", "").startswith("hotfix/")]
        st = "unknown" if prs is None else "open" if wrong else "done"
        which = ", ".join(f"#{p['number']}" for p in wrong) or "each pull request that targets `%s`" % release
        steps.append((f"Re-point open pull requests to `{integration}`", st, f"""1. Open each pull request: {which}.
2. Click **Edit** next to the title.
3. Open the **base** drop-down (it shows `{release}`) and pick `{integration}`.
4. Click **Change base** in the confirmation box.
Result: the pull request header reads `into {integration}`."""))
    if all(s[1] == "done" for s in steps): return None
    out = [f"Only the owner can do these steps (label: documentation). Each state was read through the GitHub API when this issue was opened: **done, checked**, **open**, or **could not be checked**. Skip steps marked done, checked.\n"]
    for i, (what, st, body) in enumerate(steps, 1): out.append(f"## {i}. {what} ({STEP_NOTE[st]})\n{body}\n")
    todo = [str(i) for i, s in enumerate(steps, 1) if s[1] != "done"]
    out.append(f"Done when steps {', '.join(todo)} show the Result described, and the agent's API check reports every step it can check as done.")
    return ("Controlroom owner steps", "\n".join(out) + "\n")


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


# Deliberate differences from repo-starter (owner decision 2026-12-26): Controlroom owns the branch and
# pull request rules. Exact (old, new) pairs applied to the repo-starter text before comparing, so every
# other difference still fails. Remove a pair once repo-starter carries the new text.
DELIBERATE_AGENTS = [
("""3. After the merge, create `dev` if it is missing, and make it the default
   branch (owner action). All section 6 labels""",
"""3. After the merge, create `dev` from `main` if it is missing. `main` stays
   the default branch (never switch it to `dev`). All section 6 labels"""),
("""- Branches: `main` holds only tested releases. `dev` is the beta channel
  and the default branch. Branch from latest `dev`""",
"""- Branches: `main` holds only tested releases and is the default branch.
  `dev` is the beta channel. Branch from latest `dev`"""),
("""  Pull requests target `dev`. The owner squash merges.
""","""  Pull requests target `dev`. The owner squash merges. `dev` is protected
  and never deleted. If it is missing (for example after a release), create
  it again from `main`, but only in a repository whose Project section names
  `dev` as the integration branch.
"""),
("""  step. Push the branch, open a draft pull request. Draft means in
  progress; ready for review means built and checked.""",
"""  step. The claim comment is what marks the step as taken. Push the
  branch and open the pull request ready, never draft; many checks only
  start once it is open. Tell the owner to merge only when the mandatory
  checks are green."""),
("""  needs a force push. Free of conflicts, and CI green if the project has CI,
  before review.""",
"""  needs a force push. Free of conflicts before handoff, and CI green before
  the owner merges."""),
("(except creating `dev` in Setup)", "(except creating or re-creating `dev` from `main`)"),
]
DELIBERATE_FILES = {".claude/skills/planning/SKILL.md": [("(branch, draft pull request)", "(branch, ready pull request)")]}


def deliberate(text, pairs):
    for old, new in pairs: text = text.replace(old, new)
    return text


def parity(rs):
    """Gate for the repo-starter -> Controlroom transfer. rs = path to a repo-starter checkout."""
    rs = Path(rs).resolve(); errors = []
    _, rs_files = manifest(rs)
    for rel in rs_files:
        if rel not in MANIFEST: errors.append(f"repo-starter file not in Controlroom MANIFEST: {rel}")
        elif rel.startswith((".claude/", ".github/workflows/")) and (ROOT / rel).read_bytes() != deliberate((rs / rel).read_text(encoding="utf-8"), DELIBERATE_FILES.get(rel, [])).encode("utf-8"):
            if rel != ".github/workflows/labels.yml" or (ROOT / rel).read_text().splitlines()[1:] != (rs / rel).read_text().splitlines()[1:]:
                errors.append(f"Differs from repo-starter: {rel}")
    base = sections((ROOT / "philosophies/repo-starter/instructions.md").read_text(encoding="utf-8"))
    for head, body in sections(deliberate((rs / "AGENTS.md").read_text(encoding="utf-8"), DELIBERATE_AGENTS)).items():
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


SEMVER = re.compile(r"\d+\.\d+\.\d+")


def version_file(target):
    """Version file of a repository: `.controlroom/version.json` {"file": ...}, else MANIFEST.txt (Controlroom itself). None = automatic versioning is off."""
    target = Path(target); cfg = target / ".controlroom/version.json"
    if cfg.is_file():
        name = json.loads(cfg.read_text(encoding="utf-8")).get("file", "")
        return (target / name) if name else None
    return target / "MANIFEST.txt" if (target / "MANIFEST.txt").is_file() else None


def read_version(vf):
    """The first semver on the first line that mentions 'version' (else line 1), or in a JSON "version" key."""
    lines = vf.read_text(encoding="utf-8").splitlines()
    for l in [l for l in lines if "version" in l.lower()] + lines[:1]:
        m = SEMVER.search(l)
        if m: return m.group(0)
    raise SystemExit(f"No MAJOR.MINOR.PATCH version found in {vf}.")


def fragment_bump(text):
    """`Bump:` wins (`none` = no release); else Breaking: yes = major, Type: Added = minor, anything else = patch."""
    m = re.search(r"^Bump:\s*(major|minor|patch|none)\s*$", text, re.M | re.I)
    if m: return m.group(1).lower()
    if re.search(r"^Breaking:\s*yes\s*$", text, re.M | re.I): return "major"
    return "minor" if re.search(r"^Type:\s*Added\s*$", text, re.M | re.I) else "patch"


def version_bump(target, write=True):
    """Zero-token versioning. New fragments since the commit that set the current version decide the bump (highest wins).
    Writes the version file and prints the new version, or prints nothing when no fragment is new. Pull requests never edit the version."""
    target = Path(target); vf = version_file(target)
    if vf is None: print("Automatic versioning is off (no version file configured in .controlroom/version.json)."); return 0
    git = lambda *a: subprocess.run(["git", "-C", str(target), *a], capture_output=True, text=True)
    cur = read_version(vf); rel = vf.relative_to(target.resolve() if vf.is_absolute() else target).as_posix()
    base = git("log", "-1", "--format=%H", f"-S{cur}", "--", rel).stdout.strip()
    if not base: raise SystemExit(f"No commit found that set version {cur} in {rel}. Fetch the full history (fetch-depth: 0).")
    names = git("diff", "--name-only", "--diff-filter=A", base, "HEAD", "--", "changes/").stdout.split()
    names = [n for n in names if n != "changes/README.md" and n.endswith(".md")]
    if not names: print(f"No new change fragments since {cur}."); return 0
    order = {"patch": 0, "minor": 1, "major": 2}
    kinds = [k for k in (fragment_bump(git("show", f"HEAD:{n}").stdout) for n in names) if k != "none"]
    if not kinds: print(f"No new change fragments that need a release since {cur} (all `Bump: none`)."); return 0
    kind = max(kinds, key=order.get)
    a, b, c = map(int, cur.split("."))
    new = {"major": f"{a + 1}.0.0", "minor": f"{a}.{b + 1}.0", "patch": f"{a}.{b}.{c + 1}"}[kind]
    if write:
        lines = vf.read_text(encoding="utf-8").splitlines(keepends=True)
        i = next((i for i, l in enumerate(lines) if "version" in l.lower() and cur in l), 0)
        lines[i] = lines[i].replace(cur, new, 1); vf.write_text("".join(lines), encoding="utf-8")
    print(f"{new}\n{kind} bump from {cur}: " + ", ".join(names), file=sys.stderr); print(new); return 0


def version_check(base, root=None):
    """0 = the pull request leaves the version alone (the workflow sets it after merge)."""
    root = Path(root or ROOT); vf = version_file(root)
    if vf is None: return 0
    rel = vf.relative_to(root).as_posix()
    old = subprocess.run(["git", "-C", str(root), "show", f"{base}:{rel}"], capture_output=True, text=True)
    if old.returncode: print("Version check skipped: no version file on the base branch."); return 0
    tmp = Path(tempfile.mkdtemp()) / "v"; tmp.write_text(old.stdout, encoding="utf-8")
    if read_version(tmp) == read_version(vf): print("Version check passed."); return 0
    print(f"VERSION CHECK FAILED: this pull request edits the version in {rel}. Remove that change and add a changes/ fragment (optional line `Bump: major|minor|patch|none`); the version is set automatically after merge.")
    return 1


def version_bump_test():
    with tempfile.TemporaryDirectory() as d:
        t = Path(d)
        g = lambda *a: subprocess.run(["git", "-C", d, "-c", "user.name=t", "-c", "user.email=t@t", *a], check=True, capture_output=True)
        g("init", "-q", "-b", "main"); (t / "MANIFEST.txt").write_text("# version 1.2.3\nfile\n"); (t / "changes").mkdir(); (t / "changes/README.md").write_text("x")
        g("add", "."); g("commit", "-qm", "base")
        def run(write=False):
            with contextlib.redirect_stderr(io.StringIO()), contextlib.redirect_stdout(io.StringIO()) as out:
                version_bump(t, write)
            return out.getvalue().strip()
        assert run() == "" or "No new" in run(), "no fragment: no bump"
        assert fragment_bump("Bump: patch\nType: Added\n") == "patch" and fragment_bump("Type: Added\n") == "minor"
        assert fragment_bump("Type: Fixed\nBreaking: yes\n") == "major" and fragment_bump("Type: Fixed\n") == "patch"
        for n, text, want in [("a", "Type: Fixed\n", "1.2.4"), ("b", "Type: Added\n", "1.3.0"), ("c", "Type: Fixed\nBreaking: yes\n", "2.0.0")]:
            (t / f"changes/{n}.md").write_text(text); g("add", "."); g("commit", "-qm", n)
            assert run().splitlines()[-1] == want, f"bump after {n} should be {want}"
        assert read_version(t / "MANIFEST.txt") == "1.2.3", "dry run must not write"
        run(True); assert read_version(t / "MANIFEST.txt") == "2.0.0"; g("add", "."); g("commit", "-qm", "Version 2.0.0")
        assert "No new" in run(), "released fragments must not count again"
        (t / "changes/e.md").write_text("Type: Fixed\nBump: minor\n"); g("add", "."); g("commit", "-qm", "e")
        assert run().splitlines()[-1] == "2.1.0", "Bump: line wins"
        (t / "changes/f.md").write_text("Type: Changed\nBump: none\n"); g("add", "."); g("commit", "-qm", "f")
        assert fragment_bump("Bump: none\n") == "none"
        assert "No new" in run() or run().splitlines()[-1] == "2.1.0", "none must not add a bump"
        (t / "MANIFEST.txt").write_text("# version 9.9.9\nfile\n")
        assert version_check("HEAD", t) == 1, "a pull request must not edit the version"
        g("checkout", "--", "."); assert version_check("HEAD", t) == 0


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
    skills = sorted(d.name for d in (ROOT / ".claude/skills").iterdir() if d.is_dir())
    unlisted = [s for s in skills if f"`{s}`" not in text]
    assert not unlisted, f"README.md skill list is missing: {unlisted}"


def screenshots_selftest():
    """The plan per type, and the store branch helper against a local remote (races, cap, history)."""
    with tempfile.TemporaryDirectory() as d:
        t = Path(d); script = ROOT / "scripts/screenshots.py"
        def run(cfg, **env):
            (t / ".controlroom").mkdir(exist_ok=True); (t / "AGENTS.md").write_text("## Project\n\n- Integration branch: dev\n- Release branch: main\n")
            if cfg is None: (t / ".controlroom/screenshots.json").unlink(missing_ok=True)
            else: (t / ".controlroom/screenshots.json").write_text(json.dumps(cfg))
            e = {"PATH": os.environ["PATH"], "EVENT_NAME": "pull_request", "PR_NUMBER": "7", "BASE_REF": "dev", "REF_NAME": "x", **env}
            r = subprocess.run([sys.executable, "-I", str(script), "plan"], cwd=t, env=e, capture_output=True, text=True)
            return r.returncode, dict(l.split("=", 1) for l in r.stdout.splitlines() if "=" in l)
        assert run(None)[1]["mode"] == "skip", "no file must skip"
        for typ in ("none", "custom"): assert run({"type": typ})[1]["mode"] == "skip", typ
        assert run({"type": "bogus"})[0] != 0, "unknown type must fail"
        app = {"type": "app", "targets": [{"name": "Windows dark", "os": "windows-latest", "run": "x"}, {"name": "mac", "os": "macos", "run": "y"}]}
        rc, o = run(app); m = json.loads(o["matrix"])
        assert o["mode"] == "pr" and o["base"] == "dev" and [x["os"] for x in m] == ["windows-latest", "macos-latest"] and m[0]["name"] == "windows-dark", o
        assert run(app, IS_FORK="true")[1]["mode"] == "skip", "fork PR must skip"
        assert run(app, PR_ACTION="closed")[1]["mode"] == "cleanup", "closed PR must clean up"
        assert run(app, EVENT_NAME="push", REF_NAME="feature")[1]["mode"] == "skip", "non-baseline push must skip"
        assert run(app, EVENT_NAME="push", REF_NAME="main")[1]["mode"] == "baseline", "release branch push is a baseline"
        legacy = {"install": "i", "start": "s", "url": "http://localhost:1", "paths": ["/a"]}
        assert run(legacy)[1]["type"] == "web", "legacy config must read as web"
        assert run({"type": "url", "url_template": "https://p-{pr}.x"})[1]["url"] == "https://p-7.x"
        assert run({"type": "url", "url_template": "https://p-{pr}.x"}, EVENT_NAME="push", REF_NAME="dev")[1]["mode"] == "skip", "url without baseline_url has no baseline"
        subprocess.run(["git", "init", "-q", "-b", "main", str(t)], check=True); g = lambda *a: subprocess.run(["git", "-C", str(t), "-c", "user.name=t", "-c", "user.email=t@t", *a], check=True, capture_output=True)
        (t / "docs.md").write_text("a"); g("add", "."); g("commit", "-qm", "1"); a = g("rev-parse", "HEAD").stdout.decode().strip()
        (t / "docs.md").write_text("b"); g("add", "."); g("commit", "-qm", "2"); b = g("rev-parse", "HEAD").stdout.decode().strip()
        gated = dict(app, only_if_changed=["src/**"]); ev = {"BASE_SHA": a, "HEAD_SHA": b}
        assert run(gated, **ev)[1]["mode"] == "skip", "docs-only change must skip"
        (t / "src").mkdir(); (t / "src/x.cs").write_text("c"); g("add", "."); g("commit", "-qm", "3"); c = g("rev-parse", "HEAD").stdout.decode().strip()
        assert run(gated, BASE_SHA=a, HEAD_SHA=c)[1]["mode"] == "pr", "src change must run"
        assert run(app, BASE_SHA=a, HEAD_SHA=b)[1]["mode"] == "skip", "docs-only change must take no pictures by default"
        assert run(app, BASE_SHA=a, HEAD_SHA=c)[1]["mode"] == "pr", "an unknown file must take pictures"
        assert run(dict(app, ignore=["src/**"]), BASE_SHA=a, HEAD_SHA=c)[1]["mode"] == "skip", "ignore adds to the defaults"
        assert run(app, EVENT_NAME="push", REF_NAME="main", BEFORE_SHA=a, HEAD_SHA=b)[1]["mode"] == "baseline", "baselines always refresh"
        mot = dict(app, motion={"when": ["**/*Motion*"], "fps": 20})
        assert run(app, BASE_SHA=a, HEAD_SHA=c)[1]["motion"] == "false", "no motion setting: no motion"
        assert run(mot, BASE_SHA=a, HEAD_SHA=c)[1]["motion"] == "false", "no matching file: no motion"
        (t / "src/FadeMotion.cs").write_text("m"); g("add", "."); g("commit", "-qm", "4"); d4 = g("rev-parse", "HEAD").stdout.decode().strip()
        o = run(mot, BASE_SHA=c, HEAD_SHA=d4)[1]; assert o["motion"] == "true" and o["fps"] == "20", "a changed motion file must record motion"
        assert run(dict(app, motion=True), BASE_SHA=a, HEAD_SHA=c)[1]["motion"] == "true", "motion without when records for every picture run"
        # Comment: unchanged and changed shots.
        (t / "n").mkdir(); (t / "o").mkdir()
        for f, new, old in (("same.png", b"1", b"1"), ("diff.png", b"2", b"3")): (t / "n" / f).write_bytes(new); (t / "o" / f).write_bytes(old)
        (t / "n/new.png").write_bytes(b"4"); (t / "n/pic.webp").write_bytes(b"5"); (t / "n/cli.txt").write_text("hi")
        text = subprocess.run([sys.executable, "-I", str(script), "comment", "n", "o", "abcdef123", "dev", "http://run", "http://pr", "http://base"], cwd=t, capture_output=True, text=True).stdout
        assert "unchanged" in text and "http://base/diff.png" in text and "no baseline yet" in text and "Screenshots of abcdef1" in text and "```text" in text and "http://pr/pic.webp" in text, text
        # Store branch helper against a local bare remote.
        sh = ROOT / "scripts/screenshots-branch.sh"; bare = t / "remote.git"
        subprocess.run(["git", "init", "-q", "--bare", str(bare)], check=True)
        env = {**os.environ, "SCREENSHOTS_REMOTE": str(bare), "STORE_BRANCH": "screenshots", "KEEP_PRS": "2"}
        bash = lambda *a: subprocess.run(["bash", str(sh), *a], cwd=t, env=env, capture_output=True, text=True)
        assert bash("put", "empty", "pr/1").returncode != 0, "publishing nothing must fail"
        for n in (1, 2, 3):
            (t / f"s{n}").mkdir(); (t / f"s{n}/a.png").write_bytes(bytes([n])); time.sleep(1.1)
            r = bash("put", f"s{n}", f"pr/{n}"); assert r.returncode == 0, r.stderr
        r = bash("put", "s1", "main"); assert r.returncode == 0, r.stderr
        tree = subprocess.run(["git", "--git-dir", str(bare), "ls-tree", "-r", "--name-only", "screenshots"], capture_output=True, text=True).stdout.split()
        assert tree == ["main/a.png", "pr/2/a.png", "pr/3/a.png"], f"cap on PR folders broken: {tree}"
        assert bash("remove", "pr/2").returncode == 0
        bash("fetch", "got"); assert (t / "got/main/a.png").is_file() and not (t / "got/pr/2").exists(), "fetch/remove broken"
        (t / "h").mkdir()
        for n in range(102): (t / "h/a.png").write_bytes(bytes([n])); assert bash("put", "h", "main").returncode == 0
        n = subprocess.run(["git", "--git-dir", str(bare), "rev-list", "--count", "screenshots"], capture_output=True, text=True).stdout.strip()
        assert int(n) < 100, f"history cap broken: {n} commits"


def owner_steps_test():
    proj = "## Project\n- Integration branch: dev\n- Release branch: main\n"
    rs = {"id": 1, "name": "protect-main-dev", "enforcement": "active", "conditions": {"ref_name": {"include": ["refs/heads/main", "refs/heads/dev"]}},
          "bypass_actors": [{"actor_id": 5, "actor_type": "RepositoryRole", "bypass_mode": "always"}],
          "rules": [{"type": t} for t in ("deletion", "non_fast_forward", "pull_request")] +
                   [{"type": "required_status_checks", "parameters": {"required_status_checks": [{"context": "build"}, {"context": "guard"}]}}]}
    def fake(info, ruleset, prs=()):
        def api(path):
            if path == "repos/o/r": return info
            if path == "repos/o/r/rulesets": return [{"id": 1}] if ruleset else []
            if path == "repos/o/r/rulesets/1": return ruleset
            if path.startswith("repos/o/r/pulls"): return list(prs)
            return None
        return api
    todo = owner_steps_issue(Path("."), proj, fake({"default_branch": "dev", "delete_branch_on_merge": False}, None), "o/r")[1]
    assert "## 1. Make `main` the default branch (open)" in todo and "**New ruleset**" in todo and "`protect-main-dev`" in todo, "guide steps missing"
    assert "## 4. Let Actions write (could not be checked)" in todo and "\nDone when steps 1, 2, 3, 4" in todo, "state or end line wrong"
    assert "Automatically delete head branches" in todo
    full = owner_steps_issue(Path("."), proj, fake({"default_branch": "main", "delete_branch_on_merge": True}, rs), "o/r")[1]
    assert "(done, checked)" in full.split("## 2.")[1].split("##")[0] and "## 1. Make `main` the default branch (done, checked)" in full, "done state not detected"
    assert "Done when steps 4 show" in full, "only the unchecked step should remain"
    part = dict(rs, conditions={"ref_name": {"include": ["refs/heads/main"]}})
    gap = owner_steps_issue(Path("."), proj, fake({"default_branch": "main", "delete_branch_on_merge": True}, part), "o/r")[1]
    assert "target `dev` is not listed" in gap, "missing second target not reported"
    assert owner_steps_issue(Path("."), proj, lambda p: None, "o/r") is None, "no API access must mean no issue"


AGENTS_CAP = 25_000   # bytes of a generated AGENTS.md (two philosophies, no Project); it is read on every turn
OWN_AGENTS_CAP = 7_000  # bytes of this repository's own AGENTS.md


def size_cap_check(cfg):
    """Token budget: rare rules go into skills, so the always-loaded canon cannot grow back."""
    n = len(generate_agents(cfg, project="").encode("utf-8"))
    assert n <= AGENTS_CAP, f"generated AGENTS.md is {n} bytes, cap {AGENTS_CAP}: move rare rules into a skill"
    m = len((ROOT / "AGENTS.md").read_bytes())
    assert m <= OWN_AGENTS_CAP, f"AGENTS.md is {m} bytes, cap {OWN_AGENTS_CAP}: move rare rules into a skill"


def self_test():
    owner_steps_test()
    english_only_check()
    screenshots_selftest()
    readme_selftest()
    missing = [rel for rel in MANIFEST if not (ROOT / rel).is_file()]
    assert not missing, f"MANIFEST paths missing from Controlroom: {missing}"
    cfg = {"schema_version": 1, "profile": "test", "philosophies": ["engineering", "work"], "language": "en"}
    size_cap_check(cfg)
    with tempfile.TemporaryDirectory() as d:
        t = Path(d)
        (t / "CLAUDE.md").write_text("Use tabs.\n", encoding="utf-8")
        install(t, cfg)
        agents = (t / "AGENTS.md").read_text(encoding="utf-8")
        assert "> Use tabs." in project_section(agents), "pre-existing CLAUDE.md rules were not moved under Project"
        assert validate(t) == 0
        fn = (t / ".controlroom/FUNCTIONS.md").read_text(encoding="utf-8")
        assert "| `grill-me` | Stress-test" in fn and fn.count("| `") == len(list((t / ".claude/skills").glob("*/SKILL.md"))), "FUNCTIONS.md must list every installed skill"
        update_check_test(t)
        cop = t / ".github/instructions/controlroom.instructions.md"
        assert "engineering, work" in cop.read_text(encoding="utf-8") and "skills/ponytail/SKILL.md" in cop.read_text(encoding="utf-8"), "generated Copilot file missing choices or skills"
        (t / ".claude/skills/mine").mkdir(); (t / ".claude/skills/mine/SKILL.md").write_text("---\nname: mine\ndescription: Owner skill. Use always.\n---\n", encoding="utf-8")
        (t / ".github/instructions/own.instructions.md").write_text("owner rule\n", encoding="utf-8")
        install(t, cfg)
        assert "skills/mine/SKILL.md`: Owner skill." in cop.read_text(encoding="utf-8"), "manual skill not listed after update"
        assert (t / ".github/instructions/own.instructions.md").read_text() == "owner rule\n", "owner Copilot file touched"
        (t / ".claude/skills/mine/SKILL.md").unlink(); (t / ".claude/skills/mine").rmdir(); (t / ".github/instructions/own.instructions.md").unlink(); install(t, cfg)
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
        sf = t / ".controlroom/screenshots.json"; assert not sf.exists(), "no terminal must not write screenshots.json"
        global ask; real_ask = ask
        try:
            ask = lambda prompt: "y"; install(t, cfg); assert json.loads(sf.read_text())["type"] == "none", "no own flow + yes must write none"
            sf.unlink(); (t / ".github/workflows/my-screenshots.yml").write_text("name: mine\n"); install(t, cfg)
            assert json.loads(sf.read_text())["type"] == "custom" and (t / ".github/workflows/my-screenshots.yml").read_text() == "name: mine\n", "own flow must become custom and stay untouched"
            sf.write_text('{"type": "web"}'); install(t, cfg); assert json.loads(sf.read_text())["type"] == "web", "existing file must be left alone"
        finally: ask = real_ask; sf.unlink(missing_ok=True); (t / ".github/workflows/my-screenshots.yml").unlink(missing_ok=True)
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
        version_bump_test()
        assert owner_steps_issue(t, "## Project\n- Integration branch: dev\n- Release branch: main\n") is None, "no remote must mean no issue"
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
    p = sub.add_parser("owner-steps", help="verify the owner steps through the API: prints the guide with fresh states, or says all checkable steps are done"); p.add_argument("target", nargs="?", default=".")
    p = sub.add_parser("validate"); p.add_argument("target")
    p = sub.add_parser("parity", help="check Controlroom covers a repo-starter checkout"); p.add_argument("repo_starter")
    p = sub.add_parser("check-update", help="zero-token check against a Controlroom checkout; exit 10 when an update is worth flagging"); p.add_argument("target"); p.add_argument("upstream")
    p = sub.add_parser("package"); p.add_argument("--output", required=True)
    p = sub.add_parser("readme-check", help="fail when rules/features changed without a README.md update"); p.add_argument("base", nargs="?", default="origin/main")
    p = sub.add_parser("version-bump", help="compute and write the next version from new changes/ fragments (used by the version workflow)"); p.add_argument("target", nargs="?", default="."); p.add_argument("--dry-run", action="store_true")
    p = sub.add_parser("version-check", help="fail when a pull request edits the version itself"); p.add_argument("base", nargs="?", default="origin/main")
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
    elif a.cmd == "owner-steps":
        t = Path(a.target); r = owner_steps_issue(t, project_section((t / "AGENTS.md").read_text(encoding="utf-8")) or "")
        print(f"{r[0]}\n{r[1]}" if r else "Every step that can be checked is done (or there is no GitHub remote or API access)."); raise SystemExit(0 if not r else 4)
    elif a.cmd == "validate": raise SystemExit(validate(a.target))
    elif a.cmd == "version-bump": raise SystemExit(version_bump(a.target, not a.dry_run))
    elif a.cmd == "version-check": raise SystemExit(version_check(a.base))
    elif a.cmd == "readme-check": raise SystemExit(readme_check(a.base))
    elif a.cmd == "parity": raise SystemExit(parity(a.repo_starter))
    elif a.cmd == "check-update":
        flagged, report = check_update(a.target, a.upstream); print(report, end=""); raise SystemExit(10 if flagged else 0)
    elif a.cmd == "package": package(a.output)
    elif a.cmd == "self-test": self_test()
    elif a.cmd == "version": print(VERSION)


if __name__ == "__main__": main()
