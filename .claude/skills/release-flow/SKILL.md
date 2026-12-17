---
name: release-flow
description: Release stop, branch settings on update, post-merge follow-up and update check. Use before a feature pull request, at a release, after a merge, or when asked to update controlroom.
---
# Release flow

## Release stop

- `Release after features: N` in `## Project` (default 5; 0 = off). Skipped
  when the integration and release branch are the same.
- Before opening a feature pull request (title `Added:`), run
  `python scripts/controlroom.py release-check` (or count the `Type: Added`
  fragments in `changes/` that are on the integration branch but not on the
  release branch). At or over N: do not start the feature. Stop, tell the
  owner, and propose a release pull request (integration to release, with
  its merge order) for the owner to approve.
- `Fixed:`, `Changed:` and `Security:` pull requests are never blocked.

## Branch settings on update

- An update never edits `## Project`. If it has no `Integration branch:`,
  behaviour stays as today (`main`) until the owner approves the proposed
  `Integration branch: dev`, `Release branch: main`, `Release after features: 5`
  (`update --adopt-branches` writes them). New installs get these values.
- When `update` prints "Owner action needed" (the default branch is still the
  integration branch while the release branch differs), open that issue as
  printed, with its direct links, and link it in the update pull request.

## Post-merge update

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

## Update check

- The `update-check` workflow uses no AI and no tokens. Weekly, and when a
  release pull request opens, it compares the installed Controlroom with
  Controlroom `main` and keeps one rolling issue `Controlroom update
  available`. It flags minor and major versions and changed rules or
  philosophy text, and ignores other patch releases. Without git, compare the
  installed version with the latest once per release.
- Never update on your own. When the owner says `update controlroom` (also `update control room`, `update Control-Room`, `update ControlRoom`: ignore case, spaces and hyphens), run the
  update and close the issue in that pull request.
