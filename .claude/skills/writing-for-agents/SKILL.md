---
name: writing-for-agents
description: Rules for writing documents agents read. Use when creating or editing a skill, AGENTS.md, CLAUDE.md, GEMINI.md or any prompt or doc an agent is pointed to.
---
# Writing for agents

Adapted from `writing-for-agents` in mattpocock/skills (MIT, Copyright (c) 2026 Matt Pocock).

An agent runs the same document many times. Write so each run takes the same
process.

- **Pointers.** A description or a line naming a doc is a pointer: its wording,
  not its target, decides when the agent reaches the material. State what it is
  and list each distinct trigger once, leading word first. Sharpen weak wording
  before inlining the material.
- **Two loads.** Always-loaded text costs context on every turn; each extra
  document costs the owner attention. Spend both only where they pay.
- **Hierarchy.** Steps first, then reference the agent consults, then
  reference pushed to a separate file behind a pointer. Inline what every path
  needs; disclose what only some paths need.
- **Completion criteria.** End each step on a checkable, exhaustive condition
  ("every modified file accounted for"), not a vague one ("understood").
- **Positive wording.** State the behavior wanted. A ban puts the banned
  behavior in context; keep prohibitions for hard guardrails and pair them
  with the target.
- **Leading words.** Reuse one established term (tracer bullet, frontier)
  instead of repeating a sentence.
- **Prune.** One source of truth per meaning. Do not restate what the
  environment already shows (scripts, config, directory layout). Delete lines
  that do not change behavior and lines gone stale. Keep a document short.
