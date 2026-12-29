## Test here
Link to the CI artifacts or preview, or why none exists and how to test. Update when CI finishes. For installer artifacts (`.msix`, `.msi`, `.exe`, `.dmg`, `.pkg`): the `gh run download <run-id> -R <owner>/<repo> -n <artifact>` command and the SHA-256, not a browser link.

Screenshots (graphical changes, only where the source has a UI per `type` in `.controlroom/screenshots.json`): link, or why none.

Closes #

## What changed

## Checks run (with results)

## Not verified

## Merge order and dependencies
Target: the integration branch from `## Project`. First line `Merge order: N of M` (1 merges first; required when other PRs are open). Write `after #N` for every PR that must merge first (checked by `merge-order`): 

## Checklist
- [ ] Targets the integration branch, target merged in (no rebase), no conflicts
- [ ] Mandatory checks green
- [ ] `changes/` fragment added (declares the bump; the version is set after merge, never edited here)
- [ ] One change only
- [ ] Installer artifacts only: reminder text uses `gh run download`, the SHA-256 is printed in the run summary, and the triage (build script, manifest, dependencies, third-party actions, size, contents) is written in this PR
- [ ] Needs follow-up (rules, memory notes, MANIFEST or docs may be out of date)

## Tokens
`Tokens: ~X (ccusage)`, or `not measured`.

## Reviewer verdict
