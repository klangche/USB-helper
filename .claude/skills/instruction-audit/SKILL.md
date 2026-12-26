---
name: instruction-audit
description: Offer a short audit of existing AI instructions after Controlroom is installed or updated or the AI model changes, and run it only after a yes. Use right after install or update, when the model changes, or when the owner asks to check rules for clashes, duplicates or outdated advice.
---
# Instruction audit

Opt-in and read-only. Never start without a yes. Works in a repository, a plain AI chat, or any other agent; it needs no script and no Claude Code command.

## Ask

After install or update finishes, ask once per install or update with native clickable choices, recommend "Not now" unless step 4 of a manual install quoted pre-existing rules, then recommend "Run now":

- Run now
- Not now

Then stop and wait. Silence is a no. Skip the offer when nothing besides Controlroom's own files exists.

## When the model changes

Rules written for one model can be dead weight or wrong for another, so offer again on a model change. Keep it nearly free:

- Record the model name you run as, in one line of `.controlroom/audit.json` (`{"model": "<name>"}`), whenever the owner answers the offer, yes or no. Without a repository, say the name in the chat and keep it in memory if there is any.
- At the start of a session, read only that file and compare. Same name: say nothing and do nothing more. Different name: make the same offer once, then update the file.
- If you do not know your own model name, or there is no recorded one, stay silent. Never ask the owner what model you are and never offer twice for the same change.

## What to read

Only instruction text, never source code:

- Repository: `AGENTS.md` `## Project`, `CLAUDE.md`, `GEMINI.md`, `.github/copilot-instructions.md`, `.cursorrules`, `.claude/`, other rule files the owner points to.
- Chat or no git: the rules, custom instructions and memory the owner pastes or names. Ask for them if none are in view.

## Report

One short list, no edits:

1. Clashes: two rules that cannot both be followed, with both quoted and where they live.
2. Overlaps: the same rule written twice (including copies of Controlroom's own text).
3. Old rules: advice that no longer fits the repository or tools (missing files, removed branches, retired tools).
4. Costly rules: long text always loaded that could live in an on-demand skill.

Each finding: the quote, its source, a suggested fix. Say plainly when nothing is found.

## Change

Change nothing in the report step. For fixes, ask which findings to apply. Apply only the approved ones, in one pull request (or a clearly versioned file change without git), and never edit a file Controlroom owns above `## Project`.
