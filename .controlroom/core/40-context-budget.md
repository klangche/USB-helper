# Context budget

- One issue, one session. When you open a pull request, run the `handoff` skill, post the `Handoff:` note on the issue, and tell the owner to start a fresh session (`/clear`) for the next task. Do not carry several pull requests in one thread.
- Keep tool output small. Failing CI: `gh run view <id> --log-failed | tail -80`, never the full log. Look at `git diff --stat` before a full diff. Use `grep` or a line range before reading a whole file. Never paste generated files or lockfiles.
- Give a subagent a narrow brief: the pull request number, its diff and the acceptance criteria, never the build history.
- Measure, do not guess: when the owner uses ccusage (free, reads local Claude Code logs), end the pull request body with `Tokens: ~X (ccusage)`.
- Rarely used rules belong in skills, not here. `self-test` caps the size of the generated `AGENTS.md`.
