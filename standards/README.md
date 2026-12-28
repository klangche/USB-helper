# The USB standards page

`usb-standards.yaml` is the **only** place for what the page says. The app's page and its PDF are built from it. There is
no second copy to keep in step: every build of the app takes this file from here, and installed apps download a newer
one at start and show it from the start after that.

## Edit it

Change `usb-standards.yaml`, open a pull request to the `database` branch, and merge it when its checks are green. They
load the file with the app and fail on a misspelt key, a missing picture, a section without a source or a link that is
not `https`.

A section:

```yaml
- group: Cables                 # heading in "Go to section"
  name: E-marker                # button in "Go to section"; every name once
  title: The chip in the cable
  sources:
    "USB Type-C 2.5, section 4.9": typec     # a name under links:, or a full https link
  blocks:                       # shown in this order
  - text: A paragraph.
```

| Block | Written as |
|---|---|
| Paragraph | `- text: ...` |
| Small heading | `- heading: ...` |
| Bold start of a paragraph | `- lead: {"Which to choose:": "the rest"}` |
| Table, first row is the header | `- table: {columns: "*,2*", rows: [[A, B], [c, d]]}` |
| Colour legend | `- legend: {Power: power, Ground: ground}` |
| Boxes side by side | `- parts: {per row: 3, items: [...]}` |
| Link | `- link: {"Read more": "https://..."}` |
| Button to another section | `- go to: {"See the cable lengths": Cable lengths}` |
| The USB4 setup drawing | `- tree:` (see the USB4 section) |

A box has a `title`, an optional `note`, and at most one drawing:

| Drawing | Written as |
|---|---|
| Picture from `pictures/` | `picture: emarker` and `width: 720` |
| Coloured list | `lanes:` |
| The cable's lanes | `cable lanes:` |
| USB-C plug | `usb-c plug:` `power only`, `usb 2.0`, `full-featured` or `every pin`; `open pins: [B6, B7]` |
| Plug in its socket | `plug in socket:` `one way up` or `turned over` |
| USB-A plug | `usb-a plug:` `charging only`, `usb 2.0` or `usb 3` |

Colours: `power`, `ground`, `setup`, `usb2`, `usb3`, `extra`, `router`. Quote a text that holds `: ` or starts with a
quote, and `"Yes"` and `"No"`.

A new kind of drawing needs code in the app.

## Rules

- Only what a source backs up. What comes from experience, a maker's claim or an opinion says so in its own words.
- "Router" is never written alone: "USB4 router".
- Pictures are ours. Nothing copied from a manufacturer, and no reference photos.
- Old pictures are always kept. Before a picture in `pictures/` is replaced or removed, copy it to
  `source/archive/` as `YYYY-MM-DD_HHMM_name.webp` (UTC, when that version was made). Nothing there is deleted.

## Folders

- `pictures/`: the pictures the page shows, at full size. The app ships and downloads these.
- `source/`: how they are made. Never shipped or downloaded.
  - `archive/`: every earlier version of the pictures, dated. The page does not show them.
  - `cable-render.py` draws every other picture from 3D parts shared by all of them. From the root of this branch, with
    Python 3.11: `pip install bpy==5.0.1 numpy pillow && python standards/source/cable-render.py`
    (`--only NAME`, `--draft`).
  - `plug-pins.py` draws the two "plug in the socket" diagrams (`plug-way-up`, `plug-way-over`): `python standards/source/plug-pins.py`, needs Pillow.

The drawn plug and USB4 diagrams are code in the app (`StandardsView.axaml.cs` on `dev`). The source links are under
`links:` and each section's `sources:` in the file.

## Versions

Every content change raises the number in the title of the last section ("Versions"), adds a row to its table and one
to `VERSIONS.md`. In the row before it,
change the "current" link to the commit that held that version (`tree/<commit>/standards`).
