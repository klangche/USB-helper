---
name: pr-rules
description: Pull request mechanics: CI retry, release steps, branch deletion, branch targets, owner-only steps issue, no-git versioning. Use when opening, updating or reviewing a pull request, or working without git.
---
# Pull request rules (details)

The always-loaded core is in AGENTS.md. Also load `pr-artifacts` when the change is testable or graphical.

- A failure caused by GitHub is re-run automatically (`retry-no-runner`,
  watched workflows in `.controlroom/ci.json`, default `["ci", "Branch
  screenshots"]`; update regenerates the workflow trigger from it): no runner, up to 3
  times; lost runner or failed "Set up job" (GitHub's own annotation, never log
  text), once. Any real build or test failure is never re-run.
- Steps only a person can do after a release are listed in
  `.controlroom/release-steps.json` (`{"steps": [{"title": "...", "url": "..."}]}`,
  edited by the owner; `## Project` stays untouched). Merging the release
  opens one issue with a direct link for each (`release-steps`).
- Head branches are deleted automatically after merge: a repository setting
  (`https://github.com/OWNER/REPO/settings`, Pull Requests, "Automatically
  delete head branches"). The owner steps issue lists it as a checkbox with
  this link. Never delete `main`, `dev` or the release branch.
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

The pull request body ends with a line `Tokens: ~X (ccusage)` when the owner uses ccusage (free, open source, reads local Claude Code logs), so tokens per pull request can be compared.

## Without git (AI chat, no repository)
- Every change is one numbered version of the file (`name.v3.md`); the previous version is kept, never overwritten. Rolling back means restoring a kept version.
- Show the test link or file first, together with the version.
- Each version carries a version number and a changelog line (what changed, what was tested, what was not).
- Stay on one stable version until the owner approves the next; announce which versions depend on which.
- Before replacing anything, say what will change and how to roll it back.

## Required settings
- Default branch is the release branch; protection on the integration and release branches requires the CI check. Controlroom sets them for the owner, or guides and verifies read-only: `gh api repos/<owner>/<repo> --jq .default_branch` and `gh api repos/<owner>/<repo>/branches/<branch>/protection --jq .required_status_checks.contexts`.
- Extra labels (created by `labels-extra`): `critical`, `idea`, `security`.
  Add `critical` on top of the type label only when the product is broken for
  users now, data or security is at risk, or a release is blocked. Everything
  else is not critical. `idea` and `security` are used by `focus-mode` and
  `security-check`. A label is missing: create the item anyway, tell the owner.
