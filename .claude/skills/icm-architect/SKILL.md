---
name: icm-architect
description: Structure a process, knowledge base or messy folder so folders carry the agent architecture (ICM workspace). Use when the owner asks to organize a repo, vault or process for agents, "make this an ICM", or to audit a folder layout.
---
# ICM architect

Adapted from RinDig/icm-architect (MIT, Copyright (c) 2026 Jake Van Clief), based
on the Interpretable Context Methodology (arXiv:2603.16021). This is the short
form. The upstream skill adds forms, templates and helper scripts; install it
for those: copy `icm-architect/` into `.claude/skills/`.

## Invariants

1. One folder, one job, stated in a file inside it.
2. A small, stable entry file (`AGENTS.md`, under about 60 lines) that routes
   and holds no content.
3. Numbered folders (`01_`, `02_`) where order matters; each step's output is
   the next step's input.
4. Each working folder has a `CONTEXT.md`: inputs, process, outputs, check.
5. Reference material (rules, voice, schemas) lives apart from per-run
   artifacts (drafts, outputs).
6. Every step ends at a check: a person, a script or a small model. A failed
   check stops the run.
7. A step loads only what it needs, never the whole workspace.
8. Plain Markdown with relative links that resolve; one home per fact.
9. Status lives on disk as files; generated indexes are rebuilt, not edited.
10. New units of work are copies of a template.

## Steps

- **Build** (from a description): ask what the repeating unit of work is, where
  the owner stops to check, what stays the same every run, and what "done"
  produces. Their pauses become stage boundaries. Propose the smallest folder
  tree that fits and get approval before creating it.
- **Restructure** (existing folder): classify every file as catalog, contract,
  reference, product or dead; map what references it; propose the migration
  and wait for approval; migrate with history kept (`git mv`); verify every
  link still resolves.
- **Walk test** (done criterion): an agent with no memory, given only the
  files, can say where it is and what comes next.

Controlroom's own layout (`AGENTS.md` canon, thin pointers, `.controlroom/`)
already follows invariants 2 and 8; do not restructure it with this skill.
