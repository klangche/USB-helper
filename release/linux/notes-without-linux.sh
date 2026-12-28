#!/usr/bin/env bash
# While Linux does not ship from main (#1096), a release's generated notes leave out the Linux pull requests.
# Reads the notes and writes them without the pull requests whose title begins with Linux; a change that also
# ships on Windows or macOS keeps its line.
grep -Ev '^\* (Added|Changed|Fixed|Removed|Security): (\[[^]]*\] )*Linux\b' || true
