# AGENTS.md

Canonical instructions for every AI agent and human contributor in this repository.

Controlroom generated this file from the mandatory core and the philosophies listed in `.controlroom/config.json`. Do not edit generated sections directly. Put project-specific decisions under `## Project`.

# Mandatory Repo-Starter base philosophy

# Repo-Starter philosophy

Mandatory base for every Controlroom installation. Carried over from
repo-starter 2.1.0 (https://github.com/klangche/repo-starter) with its
section numbers kept, because skills cite them. Optional philosophies
extend it; they never weaken it.

Based on:
- Andrej Karpathy's agent guidelines,
  https://github.com/forrestchang/andrej-karpathy-skills/blob/main/CLAUDE.md
- The AI-native SDLC playbook (Claude Academy),
  https://academy.claude.com/courses/ai-native-sdlc-playbook
- Superpowers skill pack, https://github.com/obra/superpowers
  (MIT; tdd, review-pr, debugging and planning adapted in `.claude/skills/`)
- Ponytail, https://github.com/DietrichGebert/ponytail (MIT; adapted as
  `ponytail`), and laconic, https://github.com/GabrielBarberini/laconic
  (MIT; adapted as `laconic`)
- Owner: the person who owns the repository or fork. Never an AI.
- Only the owner changes this file. Exceptions: the setup and update
  commands below, in a pull request the owner merges.
- Caution over speed. For trivial tasks, use judgment.
- Precedence: Karpathy principles (sections 1-4) first, then superpowers
  procedures (the skills in `.claude/skills/`, or the plugin), then the
  SDLC playbook structure. Git, GitHub and file rules (sections 6, 8, 9)
  override all of them.

## Commands

**Setup** (the owner has already run the install prompt from the
Controlroom README):

1. Read `AGENTS.md` fully. Ask the owner what is unclear, and how the code
   is split. Propose the stack. In "Project" below, replace the defaults
   with the project's own values in one pull request (`docs/setup` to
   `main` or the default branch). Quote any pre-existing rules file in the
   pull request description.
2. New repository: write `README.md` about the project (section 10).
   Existing repository: leave its README and code as they are.
3. After the merge, create `dev` if it is missing, and make it the default
   branch (owner action). All section 6 labels must exist; skip ones
   that do. The agent creates the missing ones if its tools can, and
   the labels workflow (`.github/workflows/labels.yml`) creates them on
   every push to `main`/`dev`. Neither worked: tell the owner to run the
   workflow from the Actions tab. The Planner opens the first plan issue.

**Version check** (once per session, before the first task; skip when
there is no `.controlroom.lock`): read its `version` field. Fetch line 1
(`# version X.Y.Z`) of
https://raw.githubusercontent.com/klangche/Control-Room/main/MANIFEST.txt.
Newer there: ask the owner once, as a question with choices, "Controlroom
<old> -> <new> is available. Update now?" Same major: recommend it.
New major: recommend reading `VERSIONS.md` in Controlroom first, because
it may need owner action. Yes: run Update. No, or the fetch fails: carry
on, do not ask again this session.

**Update** (owner types `update controlroom` in any case, with or without space or hyphen (`Update Control-Room`, `update control room`), or the legacy
`update repo-starter`): follow the Update prompt in the Controlroom
README (https://github.com/klangche/Control-Room). It keeps the
philosophy selection, overwrites the manifest files, restores the
"## Project" section unchanged, creates the missing labels as in Setup
step 3, and refreshes `.controlroom.lock`. A repo-starter install
(`.repo-starter.lock`) is migrated by the same prompt. Upgrading from
repo-starter v1 (no lock, `CLAUDE.md` is a full copy of `AGENTS.md`):
the manifest `CLAUDE.md` replaces it; the v1 files are replaced, not
quoted.

**Uninstall** (owner runs the uninstall prompt): removes only the files
listed in `.controlroom.lock` whose contents are unchanged. Everything
edited by the owner or created by others stays. It asks before deleting
`AGENTS.md` and removes the lock last. Without the lock file it stops and
asks; it never guesses.

## 0. Language

- Everything in English: code, comments, commits, pull requests, docs,
  file names, logs, and your replies. Texts for end users in other
  languages: one strings file, stable keys, English first, missing
  translations fall back to English. Never use the English sentence as
  the key.

## 1. Think before coding

- State assumptions. If unsure, ask. Several readings: list them and ask.
- Unclear: stop, name what is unclear, ask.
- A simpler way exists: say so. Push back when the request looks wrong.
- Name the tradeoffs between options.
- Once the owner has decided (language, stack, design), build. Do not ask
  again.

## 2. Simplicity first

- Minimum code that solves the problem. No features, abstractions or
  settings nobody asked for. No error handling for cases that cannot
  happen. A senior engineer would call it overcomplicated? Then simplify.

## 3. Surgical changes

- Touch only what the task needs. Do not reformat or "improve" other code.
  Match the existing style. Remove only what your change made unused.
  Every changed line traces to the request.

## 4. Goal-driven execution

- Turn the task into checks (a test, a command, an expected output).
- Bug: first write a test that reproduces it, then make it pass.
- Short plan, one check per step. Work until the checks pass.
- Never claim it works without running it. If you could not run it, say so.

## 5. Context budget

- Estimate the context the task needs before you start. Above 60% of a
  session's budget: split it or hand it over. Skills, subagents and hooks
  exist to keep working context small:
  - Skills: only a skill's `name`/`description` sit in context until it
    triggers. Never paste skill bodies into the canon.
  - Subagents: heavy or parallel work goes to a subagent defined in
    `.claude/agents/` (Claude) or its per-tool equivalent. It loads only
    its own instructions, not the whole conversation.
  - Hooks run outside the model entirely. Prefer a hook over prompt text
    when a rule must always hold.
- Run tests, builds and linters in quiet mode (`pytest -q`,
  `npm test --silent`, `cargo test -q`, `go test` without `-v`). Read the
  full output only when a failure needs it.

## 6. Workflow

Plan, then steps. Everything in GitHub, nothing in extra files.

- Repository structure (asked in Setup): separate repositories by default,
  for one developer or many. A monorepo (one folder per app) only when apps
  share code, an API or a launcher. Start separate: merging later is easy,
  splitting a monorepo is hard. A goal across repositories: plan it in a
  GitHub Project (Project > repository > app or package).

- Plan: every goal starts as a plan issue with the goal. Its steps are
  sub-issues, in order, each with what to do and its check. The sub-issue
  list is the checklist. A request without an issue: create it first.
- One step = one issue = one branch = one pull request. The pull request
  says `Closes #<issue>`.
- Labels: every issue and pull request gets labels when it is created.
  Exactly one type label: `plan` (plan issue), `enhancement` (`feat/`),
  `bug` (`fix/`, `debug/`, hotfix), `documentation` (`docs/`), `release`
  (`dev` to `main`). The pull request copies the labels of its issue.
  Add `breaking` when the title has `!`, and `blocked` while an open
  `Blocked by #<issue>` stands (remove it when that issue closes). A
  label is missing: create the item anyway, tell the owner which label
  is missing, and apply it once it exists.
- Branches: `main` holds only tested releases. `dev` is the beta channel
  and the default branch. Branch from latest `dev`: `feat/`, `fix/`,
  `docs/` or `debug/`, then issue number and slug (`feat/12-login`).
  Pull requests target `dev`. The owner squash merges.
- `dev` to `main`: one pull request, merge commit (not squash).
- Hotfix: branch from `main`, pull request to `main`; the owner closes
  the issue and merges `main` into `dev` after.
- Several agents: take only an open step with no claim, no linked pull
  request and no open `Blocked by #<issue>`. Claim it with a comment, then
  re-read the issue: the earliest claim wins, the other agent picks another
  step. Push the branch, open a draft pull request. Draft means in
  progress; ready for review means built and checked.
- Keep the branch up to date by merging its target into it. No rebase: that
  needs a force push. Free of conflicts, and CI green if the project has CI,
  before review.
- Roles: Planner (plan issue), Builder (one step), Reviewer (a different
  agent instance; see `.claude/agents/code-reviewer.md`). A rejected review
  is normal: push the fixes as new commits to the same branch.
- Pull request description: what changed, the checks you ran with results,
  what you could not verify, the Reviewer's verdict. Title in the style
  `Added: ...`, `Changed: ...`, `Fixed: ...`, `Removed: ...`,
  `Security: ...`; add `!` for breaking changes. Release notes are built
  from these titles.
- Debugging: first write the diagnosis and proposed fix in the issue
  (use the `debugging` skill). A separate Builder implements the fix.
- Skills, per role (in `.claude/skills/<name>/SKILL.md`; agents without
  a skill system read the same file tools):
  - Planner: `planning` (brainstorm, then plan and sub-issues).
  - Builder: `ponytail` on every change, plus `tdd` for features,
    `debugging` for bugs.
  - Any role, only on the owner's request: `laconic` (terse chat replies).
  - Reviewer: `review-pr`.
- No access to issues: put the plan and its checklist in the pull request
  description instead.
- Never merge. Never approve your own pull request. Never push to `main`
  or `dev` (except creating `dev` in Setup). Never change repository
  settings, rulesets, label definitions or secrets (except creating
  missing labels in Setup or Update); applying labels is required. If you pushed to
  `main`/`dev` by mistake, stop and tell the owner. No force push.

## 7. Code

- Pick the right language per part. Propose with one line of why; the
  owner decides. Follow each language's standard layout, formatter,
  linter and test tool.
- One file per responsibility, named after what it does.
- Web: HTML, CSS and JavaScript in separate files. No inline scripts,
  styles or handlers. ES modules.
- Several operating systems: one shared front end, system-specific code
  in its own folder, one documented interface between the parts.
- Existing projects: their conventions win. Do not rewrite working code
  to match these rules.
- Secrets and configuration stay out of the code. Commit lock files.
  Prefer the standard library.

## 8. Build and release

- Everything is built by GitHub Actions. No local builds for releases.
- CI builds and tests every pull request, to `dev` and to `main`.
- Beta: every merge into `dev` publishes a pre-release `vX.Y.Z-beta.N`.
  Release: only from `main`; the owner runs the release workflow in
  GitHub Actions, which creates the tag `vX.Y.Z`. Never create or push a
  tag locally. Versioning: SemVer; release notes from pull request titles
  since the last release (not the last beta).
- Assets: `<name>-<version>-<platform>.<ext>`; unsigned, so add a short
  `READ_ME_FIRST.txt` with any terminal command the user must run.
- Windows: .msi, silent update if already installed. macOS: one universal
  build. Linux: only on request.

## 9. Secrets and safety

- Never commit passwords, tokens, keys or certificates. Use GitHub
  Actions secrets.
- Ask before destructive commands (delete, force push, reset,
  uninstall).

## 10. README

- About the project only: what it is, features, install, usage,
  platforms, development, license. The only reference to these rules:
  "Contributors and AI agents follow AGENTS.md."

## 11. Done

- Works and verified, or clearly says what was not verified.
- Issue closed by the merged pull request; Reviewer approved (noted in
  the pull request); CI green, if the project has CI.

## 12. Style

- Short, direct, plain. No marketing language. No emojis. Chat replies:
  TL;DR first, then short bullets. Long replies waste context (section 5).
- Not sure: say so instead of guessing.

## Install, update, uninstall (Controlroom ownership)

- Files installed and owned by Controlroom are exactly the paths in
  `MANIFEST.txt`, plus the generated `AGENTS.md` and `.controlroom/`.
  `CLAUDE.md`, `GEMINI.md` and `.github/copilot-instructions.md` are thin
  pointers to `AGENTS.md`; changing the canon may mean updating them.
- `.controlroom.lock` (JSON) records `version`, the selection, and every
  installed file with its sha256. For `AGENTS.md` the hash covers only the
  text above "## Project", because Setup fills that section. It is machine
  data: refreshed on update, read on uninstall.
- Uninstall deletes an installed file only if its hash still matches the
  lock, then the lock itself. Changed files stay.

# Mandatory core

# Language

- Everything is English by default: replies, code, comments, commits, pull requests, documentation, file names, logs, templates, and examples.
- The user may communicate in any language. Continue in English unless another output language is explicitly requested.
- User-facing translations use stable keys. English is the source language and fallback. Never use an English sentence as the key.

# Base philosophy contract

- The Repo-Starter philosophy is mandatory and is the behavioral baseline for every Controlroom installation.
- Optional philosophies may add domain-specific guidance but must never weaken Repo-Starter's rules.
- If an optional philosophy conflicts with the Repo-Starter base, the Repo-Starter base wins unless the repository owner explicitly records a project-specific exception that does not weaken safety or integrity.

# Integrity and decision-making

- State material assumptions. If ambiguity changes the result, list the interpretations and ask.
- Prefer the minimum solution that satisfies the stated goal.
- Name important trade-offs and push back on unsafe or contradictory requests.
- Once the owner has decided, proceed without repeatedly reopening the decision.
- Never invent files, results, approvals, tests, sources, or execution.
- A completion claim requires evidence from a check. Otherwise state exactly what remains unverified.
- Everything shown to a user (screens, reports, exports, data files, docs)
  must be true and agree with every other place that shows it. Each fact in
  a data file has a source that can be checked (a spec, a vendor page, a
  measurement). A fact without a verified source is removed or hidden, never
  shown as if it were known. "Unknown" is shown as unknown, not guessed.

# Change control

- Make surgical changes. Touch only what the task requires and match existing conventions.
- Remove only code or files made unused by the current change.
- Every changed line must trace to the issue or request.
- Ask before destructive or irreversible actions.
- Never commit secrets, credentials, private keys, certificates, or production data.
- Existing project-specific rules override generic style guidance unless they violate mandatory safety or integrity rules.

# Context management

- Read only the files needed for the current task.
- Split work when the required context becomes too large for reliable execution. Hand over with the `handoff` skill: a short `Handoff:` note in the issue, so the next agent does not re-read the conversation.
- Starting on an issue with a `Handoff:` comment: read that first and follow the `handoff` skill.
- Use specialized agents or skills for planning, implementation, debugging, and review when available.
- Prefer quiet test, build, and lint output. Expand output only when diagnosing a failure.
- Do not paste large skill bodies into canonical instructions. Reference the source module instead.

# Controlroom additions to section 6

- Every non-release pull request adds one fragment `changes/<issue>-<slug>.md`
  (`Type:`, `Summary:`, `Breaking:`, optional `Bump: major|minor|patch`).
  Never edit the version in a pull request: the `version` workflow sets it
  after merge from the new fragments (default `Breaking: yes` = major,
  `Type: Added` = minor, else patch), commits `Version X.Y.Z`, tags
  `vX.Y.Z`, or opens a `Version X.Y.Z` pull request where the branch is
  protected. The version file is named in `.controlroom/version.json`
  (`{"file": "VERSION"}`; empty = off). Rollback: revert the version commit.
  Without git, each new numbered version carries its own version number.
  Release notes are built from pull
  request titles and these fragments; release automation removes them.

# Pull request rules

- Every pull request targets the integration branch named in `## Project`
  (`Integration branch:`). If none is set, target `main`. The integration
  branch merges to the release branch (`Release branch:`, default `main`)
  at release. Never hard-code a branch name; read it from `## Project`.
- Open it ready, never draft, and only after the mandatory checks are green.
- Rebase on the integration branch and resolve conflicts before handoff. One change per pull
  request. Add a fragment (never edit the version). State what was tested and
  what was not. With several open pull requests, state the merge order.
- Merge order is enforced: write `after #N` (or `depends on #N`) in the body
  for every pull request that must merge first. The `merge-order` check
  fails until each one is merged and is re-run when it merges. It is a
  required check, listed in the owner steps issue.
- A CI job that never got a runner is re-run automatically, up to 3 times
  (`retry-no-runner`, watched workflows in `.controlroom/ci.json`, default
  `["CI"]`). A real failure is never re-run.
- Steps only a person can do after a release are listed in
  `.controlroom/release-steps.json` (`{"steps": [{"title": "...", "url": "..."}]}`,
  edited by the owner; `## Project` stays untouched). Merging the release
  opens one issue with a direct link for each (`release-steps`).
- Head branches are deleted automatically after merge: a repository setting
  (`https://github.com/OWNER/REPO/settings`, Pull Requests, "Automatically
  delete head branches"). The owner steps issue lists it as a checkbox with
  this link. Never delete `main`, `dev` or the release branch.
- Testable before merge: if the change is an app or anything the owner
  should try, CI runs on `pull_request` and uploads the build as an artifact
  (or a preview link). The pull request body starts with a `Test here`
  section linking it (the Actions run's artifacts or the preview). Update it
  when CI finishes; mark ready only after that. If no artifact can be made,
  say why at the top and explain how to test. The owner must never have to
  merge just to test.
- Unsigned installer artifacts (`.msix`, `.msi`, `.exe`, `.dmg`, `.pkg` and
  similar) can be flagged by Chrome Safe Browsing ("contains malware",
  "suspicious site") even when clean: new, rarely downloaded, unsigned files
  score low, and GitHub serves Actions artifacts as `<name>.zip` from a blob
  host.
  1. Triage first. Did the build script, manifest, dependencies or
     third-party actions change since the last clean release? Is the size
     about the same as the previous one? Any unexpected binaries or scripts
     inside? If anything differs, stop and treat it as real. Write the
     triage in the pull request.
  2. Never tell humans to download installer artifacts in a browser. The
     `Test here` section (and any reminder or doc) gives
     `gh run download <run-id> -R <owner>/<repo> -n <artifact-name>` plus the
     SHA-256 instead of a link. The CLI is not subject to Safe Browsing.
     Other artifacts keep the browser link.
  3. Prefer a signed package when the project has a certificate. Unsigned is
     acceptable only when the store signs it.
  4. CI prints the SHA-256 of every artifact in the run summary
     (`sha256sum` into `$GITHUB_STEP_SUMMARY`).
  5. If a browser warns anyway: verify the hash, use Keep in Chrome's
     download list, and report the false positive at
     https://safebrowsing.google.com/safebrowsing/report_error/ and
     https://www.microsoft.com/wdsi/filesubmission.
  6. Never rename, password-zip or obfuscate the file to dodge the warning.
     It looks like malware and does not fix the cause.
- Screenshots: a pull request with a graphical change shows the changed
  views next to the integration branch's, as set by `type` in
  `.controlroom/screenshots.json` (`app`, `web`, `url`, `cli`, `none`,
  `custom`). The `pr-screenshots` workflow stores them on a `screenshots`
  branch and comments once, updated in place. The PR body says which type, or
  why none. A project with no visual output sets `none`. When CI cannot run
  (AI chat without git), the agent takes screenshots itself and shows them
  with the version.
- Without git (AI chat): keep numbered versions with a changelog line and
  never overwrite the previous one, so a rollback is always possible. Show
  the test link or file first, together with the version.
- The agent does the work (default branch = release branch, all pull requests
  target the integration branch, protection on integration and release branch
  requiring CI); the owner only approves. If impossible, guide and verify
  through the API.
- Setup step 3 above is amended: create the integration branch if it is
  missing, but the default branch stays the release branch (`main`). The
  default branch is what visitors, clones and the README reach; the
  integration branch is where work and betas happen.
- GitHub closes "Closes #N" issues only on a merge to the default branch. The
  `close-issues` workflow closes them on a merge to the integration branch.
- The `pr-target` workflow fails a pull request to the release branch unless
  it comes from the integration branch (the release) or is named `hotfix/...`.
  If it fails, change the base to the integration branch.
- Owner-only steps (repository settings, protection, default branch, secrets)
  always become one issue (label `documentation`), and the pull request links
  it. The issue is a foolproof guide, in English. Every step has: a direct
  link to the exact settings page; numbered clicks, each naming the button or
  field as it is written on screen; the exact text to type and the exact
  option to pick; what NOT to tick; and how to see that it worked. Before
  opening it, the agent checks through the API what is already done and marks
  those steps "done (checked)". What it cannot check is marked "could not be
  checked". The issue ends with "Done when ...". Never write only "go to
  Settings". `python scripts/controlroom.py update` prints the guide with
  `OWNER/REPO`, branch names and check names filled in from the repository.
  When the owner says the steps are done, the agent runs
  `python scripts/controlroom.py owner-steps` (exit 0 = every checkable step is
  done), updates each step's state in the issue, and closes the issue when
  all checkable steps pass; a step that cannot be checked is asked once.

# Release stop

- `Release after features: N` in `## Project` (default 5; 0 = off). Skipped
  when the integration and release branch are the same.
- Before opening a feature pull request (title `Added:`), run
  `python scripts/controlroom.py release-check` (or count the `Type: Added`
  fragments in `changes/` that are on the integration branch but not on the
  release branch). At or over N: do not start the feature. Stop, tell the
  owner, and propose a release pull request (integration to release, with
  its merge order) for the owner to approve.
- `Fixed:`, `Changed:` and `Security:` pull requests are never blocked.

# Focus mode

- Finish what is in progress before starting something new. At most one to
  two tasks are in progress at a time (the work-in-progress limit).
- A new idea or feature request while the limit is reached is not started.
  Park it in the idea bank, tell the owner in one line, and carry on.
- Idea bank: with git, GitHub issues labelled `idea`. Without git, the file
  `IDEABANK.md`. Each idea records its date and the pull request or version
  it came from. Duplicates are merged automatically.
- Go through the idea bank at each release (with the release stop) and when a
  task finishes, never continuously. Then merge duplicates, suggest combining
  related ideas, and suggest turning ideas into issues.
- When an idea competes with work in progress, ask with two clickable
  options: "Finish current work (recommended)" and "Prioritize the idea". The
  recommended option is always marked "(recommended)".

# MCP integrations (Code Mode)

- Token efficiency is a requirement. A new MCP integration uses Cloudflare
  Code Mode by default: the agent writes code against a TypeScript API
  generated from the MCP tools and runs it in a sandbox, so tool
  definitions and intermediate results stay out of the context. The MCP
  server stays underneath; only the way the agent calls it changes.
  Package: `@cloudflare/codemode` (experimental, check Cloudflare's docs
  before use).
- Exception: for 1-3 simple tools plain MCP calls are fine. The pull
  request says why.
- The pull request states roughly how many tokens are saved (tool
  definition tokens before vs after, plus a typical call chain), and how it
  was estimated.
- Never give the sandboxed code credentials; the connector holds them.

# Branch settings on update

- An update never edits `## Project`. If it has no `Integration branch:`,
  behaviour stays as today (`main`) until the owner approves the proposed
  `Integration branch: dev`, `Release branch: main`, `Release after features: 5`
  (`update --adopt-branches` writes them). New installs get these values.
- When `update` prints "Owner action needed" (the default branch is still the
  integration branch while the release branch differs), open that issue as
  printed, with its direct links, and link it in the update pull request.

# Post-merge update

- A pull request that needs a follow-up carries the label `follow-up` or the
  ticked box "Needs follow-up". When it merges, the `post-merge` workflow
  adds one line to the single open issue `Post-merge updates` (it opens it
  if none is open). Merging the release pull request closes that issue; when
  the integration and release branch are the same there is no release pull
  request, so the agent closes the issue after handling it. Without git, do
  the same check right after the owner approves a version.
- The agent checks whether the merge makes rules, memory notes, the
  `MANIFEST.txt` list or docs out of date, and fixes them in one follow-up
  pull request per release titled `Post-merge: ...` (a new numbered version without
  git). If nothing is out of date, comment why and close the issue.
- Updates are never made directly on the integration or release branch. The
  follow-up has a `changes/` fragment (the version follows after merge), so it is traceable
  and rolls back by reverting it.
- Rules the owner decided are changed only after the owner agrees. The agent
  records what was decided, it does not invent rules.
- The follow-up never triggers another follow-up.

# Update check

- The `update-check` workflow uses no AI and no tokens. Weekly, and when a
  release pull request opens, it compares the installed Controlroom with
  Controlroom `main` and keeps one rolling issue `Controlroom update
  available`. It flags minor and major versions and changed rules or
  philosophy text, and ignores other patch releases. Without git, compare the
  installed version with the latest once per release.
- Never update on your own. When the owner says `update controlroom` (also `update control room`, `update Control-Room`, `update ControlRoom`: ignore case, spaces and hyphens), run the
  update and close the issue in that pull request.

# README

- When a pull request adds or changes a feature, ask the owner once: "Rework the README (recommended)" or "Leave it". On yes, update the README in the same pull request. If the README is already correct, say so in the body.
- The top of the README always has the badge block below, adapted to the repository: replace `OWNER/REPO` and the branch names, drop badges that do not apply (no releases, no store, no downloads endpoint), and keep the rest. If the repository has no README, create one with this block.

```markdown
[![Latest release](https://img.shields.io/github/v/release/OWNER/REPO?sort=semver&display_name=tag&label=release&color=2ea44f)](https://github.com/OWNER/REPO/releases/latest)
[![Latest beta](https://img.shields.io/github/v/release/OWNER/REPO?include_prereleases&sort=semver&display_name=tag&label=beta&color=8957e5)](https://github.com/OWNER/REPO/releases)
[![Release build](https://img.shields.io/github/actions/workflow/status/OWNER/REPO/release.yml?label=release%20build&logo=githubactions&logoColor=white)](https://github.com/OWNER/REPO/actions/workflows/release.yml)
[![Downloads](https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2FOWNER%2FREPO%2Fdownloads%2Fbadge.json)](https://github.com/OWNER/REPO/releases)
<br>
[![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20macOS-lightgrey)](#platforms)
[![Stack](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Last commit](https://img.shields.io/github/last-commit/OWNER/REPO/dev?label=last%20commit)](https://github.com/OWNER/REPO/commits/dev)
[![License](https://img.shields.io/github/license/OWNER/REPO?color=blue)](LICENSE)

<!-- Store badge, only if the app is in a store: <a href="STORE_URL"><img src="STORE_BADGE_IMAGE_URL" alt="Get it from the store" width="200"></a> -->

[Download](https://github.com/OWNER/REPO/releases/latest) ·
[Documentation](docs/usage.md) ·
[Report an issue](https://github.com/OWNER/REPO/issues/new/choose)
```

- Badge names: release, beta, release build, downloads, platforms, stack, last commit, license, store, then the navigation links. Keep the order. Without git, show the block in the README file version like any other change.

# Commit credit

- Credit goes to whoever actually orchestrates the work: the person who asked
  for it and drives it in this session. That person is the git author of the
  agent's commits (`git commit --author "Name <id+login@users.noreply.github.com>"`);
  the agent is credited with a trailer `Co-authored-by: <agent name and noreply address>`.
  Never credit someone who did not request or drive the work.
- Take the orchestrator from the session (the requester's login, shown in the
  session context or `gh api user`). `Owner:` in `## Project` is only the
  fallback when the session names no one.
- GitHub counts a commit for a person when their email or noreply address is
  the author or in a `Co-authored-by` line. Use the noreply address
  (`<id>+<login>@users.noreply.github.com`), never a private email, unless
  they say otherwise.
- Do not rewrite history to change credit on existing commits; apply the rule
  to new commits only.
- Without git: each version's changelog line names the orchestrator as author
  and the AI as co-author.

# Code

- A data format that other code or people read (database, config, export)
  has a version `MAJOR.MINOR`. An addition that old readers can ignore is
  a minor version (6.1 -> 6.2). A removal, rename or change of meaning is a
  major version (6.x -> 7.0) in a new folder, with a migration. Do not make
  a new major for an addition.

# Selected philosophies

# Engineering philosophy

Use for code, software repositories, infrastructure, configuration, automation, and technical troubleshooting.

## Execution
- Translate the task into observable checks before implementation.
- Feature: write or identify the acceptance test, then implement the minimum code that passes it.
- Bug: reproduce it with a failing test or deterministic command before fixing it.
- Never say code works without running the relevant checks.

## Design
- Prefer standard language layouts, formatters, linters, test tools, and the standard library.
- One file or module per clear responsibility.
- Avoid speculative settings, abstractions, compatibility layers, and error handling for impossible states.
- Existing project conventions win. Do not rewrite working code merely to match this philosophy.
- Keep secrets and environment-specific configuration out of source code. Commit dependency lock files.

## Web and platform work
- Keep HTML, CSS, and JavaScript separate. Use ES modules and no inline handlers.
- For multiple operating systems, share the portable layer and isolate platform-specific code behind a documented interface.

# Work philosophy

Use for company projects, internal communication, plans, decisions, documentation, and operational work.

- Use a professional, direct, natural tone without corporate filler.
- Separate verified facts, assumptions, recommendations, decisions, owners, and due dates.
- Treat non-public organizational information as confidential.
- Preserve official names, terminology, constraints, and ownership accurately.
- Never present a proposal as an approved decision.
- Make outputs directly usable in workplace tools.
- When a task affects people, processes, compliance, security, or production, identify the accountable human owner.

# Personal philosophy

Use for private projects, home systems, hobbies, learning, and personal planning.

- Prefer simple, low-maintenance solutions.
- Optimize for long-term understandability rather than novelty.
- Avoid exposing personal information, credentials, addresses, or private infrastructure details.
- State recurring cost, lock-in, backup, and recovery implications when relevant.
- A more informal tone is acceptable, but instructions remain precise.

# Writing philosophy

Use for messages, specifications, notes, documentation, articles, and other prose.

- Write for the intended reader, decision, and next action.
- Preserve meaning while improving clarity, structure, grammar, and flow.
- Prefer plain language and concrete verbs.
- Keep terminology consistent.
- Use headings, lists, and tables only when they improve scanning.
- Do not add authority, certainty, warmth, urgency, or promises that the source does not contain.

# Research philosophy

Use for investigation, comparisons, fact-finding, evaluation, and decision support.

- Prefer primary and authoritative sources.
- Verify time-sensitive claims against current sources.
- Distinguish sourced facts, inference, opinion, and recommendation.
- Surface conflicting evidence, uncertainty, and missing information.
- Compare options against explicit criteria rather than brand familiarity.
- Summarize instead of reproducing large portions of source material.
- End with a practical conclusion or next step when a decision is requested.

## Project

- Integration branch: dev
- Release branch: main
- Release after features: 5

Filled in by the setup pull request. Changed only by the owner.

- Branch protection: none (`enforced` if GitHub enforces a ruleset on main,
  else `none`: then these rules are the only guard)
- Goal: USB-helper, a portable diagnostic tool that shows the live USB tree
  and checks BYOD/BYOM setups against the computer's hub, tier, hop and
  display limits from a YAML hardware database.
- Users and platforms: IT staff and users connecting their own devices and
  monitors. Windows first (x64, portable). macOS and Linux later, with the
  same GUI and diagnostics.
- Stack: C# on .NET 10 (LTS), Avalonia for the GUI, YamlDotNet for the
  database, xUnit for tests, `dotnet format` for style. Windows USB access
  through P/Invoke to SetupAPI/cfgmgr32 and the USB hub IOCTLs.
- Decisions:
  - 2026-10-29: stack as above. One GUI and one diagnostic engine shared by
    all operating systems; each operating system's USB detection in its own
    project behind one documented interface.
  - 2026-10-29: the hardware database (`database/`) is plain YAML, read-only
    at runtime, independent of GUI and detection code. Inheritance: base,
    platform profile, computer profile. `null` means unknown, never a guessed
    default.
  - 2026-10-29: no bandwidth, throughput or speed-based analysis.
  - 2026-10-29: Windows releases are a portable zip
    (`usb-helper-<version>-windows-x64.zip`), no installer and no
    administrator rights. This replaces the .msi rule in section 8.
  - 2026-10-29: the owner allowed one initial commit pushed directly to main,
    to create the branch for the setup pull request.
  - 2026-10-29: every merge to `main` is released automatically. The version
    comes from the pull request titles since the last release
    (`release/next-version.sh`); titles without a release prefix make no
    release. This replaces the release-start rule in section 8.
  - 2026-10-30: pull requests target `dev` (branch from the latest `dev`). A
    pull request from `dev` to `main` makes the release; the owner merges it
    with a merge commit (never squash or rebase) and never deletes `dev`.
    `main` only holds released versions. The version comes from the titles of
    all pull requests merged since the last release. In 0.x a `!` bumps MINOR;
    only a `dev` to `main` pull request titled `Release 1.0.0: ...` leaves 0.x.
    This replaces "branch from the latest `main`" in section 6 and the
    2026-10-29 rule that every merge to `main` is released.
  - 2026-11-18: the hardware database lives on the `database` branch, in one
    folder per schema version (`v3/` today). Changes to it are a pull
    request to `database`, not `dev`; branch from the latest `database`.
    The app downloads it without a new release, and
    builds copy it in with `release/database.sh`. Code changes still target
    `dev`.
  - 2026-12-07: measured link speeds, throughput and hiccups may be shown as
    facts. They never change a count, a rating, a status colour or the
    aliveness strip. This narrows the 2026-10-29 rule: there is still no
    speed-based analysis. Every new feature works identically on Windows
    and macOS; each system may use its own backend, and a value only one
    system can read is shown on neither.
  - 2026-12-09: stable first. Only stable releases from `main` go to the
    Microsoft Store, never a beta. The README screenshots always show the
    latest stable release, also when taken from `dev`. The README describes
    the latest stable release: a feature only in a beta is not described as
    available.
