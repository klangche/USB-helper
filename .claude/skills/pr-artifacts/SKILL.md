---
name: pr-artifacts
description: Test links, unsigned installer artifacts, screenshots and skipping needless CI runs for pull requests. Use when a pull request has a build, an installer (.msix .msi .exe .dmg .pkg) or a graphical change, or when CI runs too much.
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

- Pictures are true and WebP: the real app or site from that commit, with
  real or realistic data, no mockups, no personal data. A broken picture
  fails the run. Stills are stored as lossless WebP (the workflow converts
  Playwright and `$OUT` PNGs when the runner has `cwebp` or ImageMagick;
  otherwise the PNG stays). `.png`, `.webp` and `.gif` show as pictures.
  Docs, changelog, `.controlroom/` and files listed in `ignore` in
  `screenshots.json` take no pictures; any other file does. Baselines on the
  integration and release branches always refresh.

- No run that cannot change the result: skip a build, test or picture for a
  change that cannot affect it, and let unknown files start everything.
  Release pull requests run everything. Cheap governance checks
  (`readme-check`, `merge-order`, `version-check`) always run.
  1. Skip with a job-level `if`, never a workflow `paths` filter. GitHub
     reports a job skipped by `if` as success, so a required check passes.
     A workflow skipped by a path or branch filter reports nothing, the
     required check stays pending, and the pull request cannot merge.
  2. Let one small job decide what to run. If it fails, run everything:
     a job that needs it must use `if: always() && ...`, because a job
     skipped only since its `needs` job failed can pass a required check.
  3. Take pictures in the job that already built the app, not in a second
     runner. Run expensive runners (macOS first) only for what only they
     can show or break.

- Motion: a change that moves (animation, fade, slide, loading) gets an
  animated WebP, anything else a still. Set `"motion": {"when": ["**/*Motion*"],
  "fps": 25}` in `screenshots.json` (type `app` only; `when` limits it to
  those paths, and without the setting nothing extra runs). The target's
  command gets `$MOTION_DIR` and writes `frame-0001.png`, `frame-0002.png`
  there. It does one unrecorded pass first, forces motion on (system
  reduced-motion off), and records slowed (8x) so no frame is missed; the
  workflow plays the frames at real speed, `fps` a second, as
  `<target>-motion.webp`. Motion is shown, not compared. No frames means no
  motion picture, never a failed run.
