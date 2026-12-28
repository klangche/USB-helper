# USB-helper hardware database

This branch holds the hardware database of [USB-helper](https://github.com/klangche/USB-helper): the USB facts, the
operating systems and chips, the philosophies (guides) of USB-Helper and the ProAV manufacturers, and the computers with
known issues. It is the only source: every build of the app takes its files from the head of this branch, and the app
can download newer files from here without a new app version (#288).

```
v3/                  the files for apps that read database format 3 (schema_version in base.yaml)
├── base.yaml        facts from the USB specification
├── platforms/       one file per operating system, with its chips
├── guides/          one file per philosophy: what it counts (chain, tiers, hubs) and its limits
└── computers/       one file per machine with known issues
```

`standards/` holds the app's USB standards page: one file, its pictures and how they are made. Edit it with
[standards/README.md](standards/README.md). This branch is never removed by the weekly branch cleanup.

`docs/` is the public web discussion paper for pro AV. It draws itself from `standards/`, the newest USB-Helper philosophy and
`docs/proav.yaml`, so there is no second copy to keep in step.

## Changing a file

Open a pull request to this branch. Its checks load the files with the app code of `dev` (and of the last release when
that reads the same format) and run the tests, so a file the app cannot read never lands. How the files are written:
[docs/database.md](https://github.com/klangche/USB-helper/blob/dev/docs/database.md).

## A new format

When the app's database format changes, a new folder (`v4/`) is added here first, next to `v3/`. `v3/` stays and keeps
serving the apps that read format 3.

`v5/` (#516) has Linux in place of Ubuntu and Debian, and no Android or iPhone/iPad. `v4/` stays as it was, so apps that
read only format 4 (0.11 and older) keep getting updates. A change that holds for both formats goes into both folders.

`v6/` has `displays.max_external` in the platform files, per chip: the lowest standard of each operating system and chip family (owner decision 2026-12-15). `v5/` stays as it was; apps that read only v5 keep getting v5 updates. From v6 on, an addition that only adds fields is a minor version (`schema_minor` in `v6/base.yaml`), not a new folder: an app ignores fields of a newer minor in base, platform and computer files. Only a change that removes or renames something needs `v7/`.

A change that would make a released app refuse the files, such as a changed philosophy or platform, always goes into a
new folder (`v6/`, ...), never into an existing one (owner, 2026-12-07). The pull request's `last-release` check loads
the files with the code of the last release: a load error there ("... is not a platform", "must be ...") means a new
folder. A failing test that only expects other data is not that: the app still reads the files.
