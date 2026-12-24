#!/usr/bin/env bash
# While Linux does not ship from main (#1096), a release's generated notes leave out the Linux pull requests.
# Reads the notes and writes them without the lines that name Linux.
grep -vi '\blinux\b' || true
