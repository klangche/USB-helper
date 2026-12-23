---
name: to-tickets
description: Break an approved plan or spec into tracer-bullet issues that declare what blocks them. Use after planning when the work is more than one pull request, or when the owner asks for tickets.
---
# To tickets

Adapted from `to-tickets` in mattpocock/skills (MIT, Copyright (c) 2026 Matt Pocock).

Turn an approved plan into issues. One issue becomes one branch and one pull
request (AGENTS.md section 6).

## Slice

- Each ticket is a **tracer bullet**: a narrow but complete path through every
  layer (schema, logic, interface, tests), demoable or verifiable alone.
- Size each ticket to fit one fresh context window.
- Do prefactoring first: make the change easy, then make the easy change.
- Exception, a wide mechanical change (a rename across the codebase): expand
  (add the new form beside the old), migrate in batches, then contract
  (delete the old form). Each batch is its own ticket.

## Order

Give every ticket its **blocked by** list (tickets that must finish first, or
`none`). The frontier is every ticket whose blockers are done; work one or two
at a time (focus mode). Write `after #N` in the pull request body for each
blocker so the `merge-order` check enforces it.

## Confirm, then publish

1. Show the numbered list: title, blocked by, what it delivers. Ask whether the
   granularity and the blocking edges are right. Iterate until approved.
2. Publish blockers first, so each ticket can cite real issue numbers. Label
   every issue on creation. Avoid file paths and code snippets in tickets;
   they go stale.
3. Do not close or edit the parent issue.

Ticket body: what to build (behavior, from the user's view), acceptance
criteria as a checklist, blocked by.
