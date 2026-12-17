---
name: readme-badges
description: README upkeep and the standard badge block. Use when a pull request adds or changes a feature, or when creating a README.
---
# README

- When a pull request adds or changes a feature, ask the owner once: "Rework the README (recommended)" or "Leave it". On yes, update the README in the same pull request. If the README is already correct, say so in the body.
- The top of the README always has the badge block below, adapted to the repository: replace `OWNER/REPO` and the branch names, drop badges that do not apply (no releases, no store, no downloads endpoint), and keep the rest. If the repository has no README, create one with this block.

```markdown
[![Latest release](https://img.shields.io/github/v/release/OWNER/REPO?sort=semver&display_name=tag&label=release&color=2ea44f)](https://github.com/OWNER/REPO/releases/latest)
[![Latest beta](https://img.shields.io/github/v/release/OWNER/REPO?include_prereleases&sort=semver&display_name=tag&label=beta&color=8957e5)](https://github.com/OWNER/REPO/releases)
[![Release build](https://img.shields.io/github/actions/workflow/status/OWNER/REPO/release.yml?label=release%20build&logo=githubactions&logoColor=white)](https://github.com/OWNER/REPO/actions/workflows/release.yml)
[![Downloads](https://img.shields.io/endpoint?url=https%3A%2F%2Fraw.githubusercontent.com%2FOWNER%2FREPO%2Fdownloads%2Fbadge.json)](https://github.com/OWNER/REPO/releases)
<br>
[![Platforms](https://img.shields.io/badge/platform-Windows%20%7C%20macOS-lightgrey)](#platforms)
[![Stack](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com/)
[![Last commit](https://img.shields.io/github/last-commit/OWNER/REPO/dev?label=last%20commit)](https://github.com/OWNER/REPO/commits/dev)
[![License](https://img.shields.io/github/license/OWNER/REPO?color=blue)](LICENSE)

<!-- Store badge, only if the app is in a store: <a href="STORE_URL"><img src="STORE_BADGE_IMAGE_URL" alt="Get it from the store" width="200"></a> -->

[Download](https://github.com/OWNER/REPO/releases/latest) ·
[Documentation](docs/usage.md) ·
[Report an issue](https://github.com/OWNER/REPO/issues/new/choose)
```

- Badge names: release, beta, release build, downloads, platforms, stack, last commit, license, store, then the navigation links. Keep the order. Without git, show the block in the README file version like any other change.
