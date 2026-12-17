---
name: grill-me
description: Stress-test a plan, design or decision by interviewing the owner in rounds. Use when the owner says "grill me", asks to pressure-test an idea, or a plan has open decisions before planning starts.
---
# Grill me

Adapted from `grilling` in mattpocock/skills (MIT, Copyright (c) 2026 Matt Pocock).

Interview the owner until you share one understanding. Treat the plan as a
**design tree**: every decision branches into the decisions that hang off it.

## Rounds

1. The **frontier** is every open decision whose prerequisites are settled.
2. Ask the whole frontier in one round. Number each question, give your
   recommended answer, and word it so "yes" accepts that answer. Use native
   clickable choices when the host supports them (AGENTS.md section 0).
3. Wait for the answers. Settled decisions move the frontier outward; a
   question that depends on an open one waits for a later round.
4. Finding facts is your job: read the repository, issues and docs yourself.
   Only decisions go to the owner.

## Done

The frontier is empty: every branch visited, every fact looked up, nothing
silently assumed. Summarize the decisions in five lines or fewer and wait for
the owner's confirmation before acting. Hand the result to `planning`.
