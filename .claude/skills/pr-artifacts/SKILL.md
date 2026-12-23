---
name: pr-artifacts
description: Test links, unsigned installer artifacts and screenshots for pull requests. Use when a pull request has a build, an installer (.msix .msi .exe .dmg .pkg) or a graphical change.
---
# Test links, installers, screenshots

- Testable before merge: if the change is an app or anything the owner
  should try, CI runs on `pull_request` and uploads the build as an artifact
  (or a preview link). The pull request body starts with a `Test here`
  section linking it (the Actions run's artifacts or the preview). Update it
  when CI finishes; mark ready only after that. If no artifact can be made,
  say why at the top and explain how to test. The owner must never have to
  merge just to test.

- Unsigned installer artifacts (`.msix`, `.msi`, `.exe`, `.dmg`, `.pkg` and
  similar) can be flagged by Chrome Safe Browsing ("contains malware",
  "suspicious site") even when clean: new, rarely downloaded, unsigned files
  score low, and GitHub serves Actions artifacts as `<name>.zip` from a blob
  host.
  1. Triage first. Did the build script, manifest, dependencies or
     third-party actions change since the last clean release? Is the size
     about the same as the previous one? Any unexpected binaries or scripts
     inside? If anything differs, stop and treat it as real. Write the
     triage in the pull request.
  2. Never tell humans to download installer artifacts in a browser. The
     `Test here` section (and any reminder or doc) gives
     `gh run download <run-id> -R <owner>/<repo> -n <artifact-name>` plus the
     SHA-256 instead of a link. The CLI is not subject to Safe Browsing.
     Other artifacts keep the browser link.
  3. Prefer a signed package when the project has a certificate. Unsigned is
     acceptable only when the store signs it.
  4. CI prints the SHA-256 of every artifact in the run summary
     (`sha256sum` into `$GITHUB_STEP_SUMMARY`).
  5. If a browser warns anyway: verify the hash, use Keep in Chrome's
     download list, and report the false positive at
     https://safebrowsing.google.com/safebrowsing/report_error/ and
     https://www.microsoft.com/wdsi/filesubmission.
  6. Never rename, password-zip or obfuscate the file to dodge the warning.
     It looks like malware and does not fix the cause.

- Screenshots: a pull request with a graphical change shows the changed
  views next to the integration branch's, as set by `type` in
  `.controlroom/screenshots.json` (`app`, `web`, `url`, `cli`, `none`,
  `custom`). The `pr-screenshots` workflow stores them on a `screenshots`
  branch and comments once, updated in place. The PR body says which type, or
  why none. A project with no visual output sets `none`. When CI cannot run
  (AI chat without git), the agent takes screenshots itself and shows them
  with the version.
  Show the changed area, not just the main window: crop each shot to the
  dialog, panel or component the pull request changes (open it first if it
  is hidden), name the file after that area, and list the areas in the PR
  body. A whole-window shot is added only for layout-wide changes. For
  `web` and `url`, a `paths` entry may be `{"path", "name", "selector",
  "click"}`: `click` opens the view, `selector` crops to it. For `app` and
  `cli`, the target's command writes one shot per changed area.
