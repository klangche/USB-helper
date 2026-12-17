---
name: security-check
description: Offer an opt-in security check of the owner's own project after a stable release, and run it only after a yes. Use right after a release to main is published, or when the owner asks for a security check, pentest or bug hunt of their own app.
---
# Security check

Opt-in. Never start without a yes from the owner for this release.

Uses `elementalsouls/Claude-BugHunter` (MIT code, CC BY 4.0 content), an external
Claude Code plugin with web-vulnerability skills and slash commands. It is not
vendored here: it contains offensive material, a CLI, and an optional
HackerOne token.

## When

After each stable release (merge to `main` with a published tag), once the
release steps issue exists. Not on a fixed weekday: the check follows the
release, so it tests what shipped. Prereleases and `dev` are skipped.

## Ask

Ask with native clickable choices, once per release, and recommend "Not now":

- Run now
- Run later (the owner names when)
- Not now

Then stop and wait. Silence is a no.

## Run (only after a yes)

1. Confirm scope in writing with the owner: which assets (repository, deployed
   URL, API) are theirs, and which are explicitly out of scope. Anything the
   owner does not own or administer is out of scope. Without confirmed
   ownership, do not test; offer a code-only review (`review-pr`) instead.
2. Install the plugin only if missing, from its own repository, after
   reading its install script; ask before storing any token. Do not run
   third-party scripts you have not read.
3. Start passive: dependency and configuration review, then recon on the
   confirmed assets only. Active testing against a live service needs a second
   explicit yes naming that service.
4. Report findings by severity with reproduction steps in one issue, labelled
   `security`; share details privately when the repository is public.
   Fixes follow the normal rules: one pull request each, with tests.
5. Record in the release notes that a check ran, its date and scope. Say what
   it did not cover.
