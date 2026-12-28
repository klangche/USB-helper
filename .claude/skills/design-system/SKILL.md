---
name: design-system
description: Colors, corner radii, the design card and the design layer. Use when choosing or
  changing a palette, color, corner radius or design token, when starting UI
  work in a repo without `design/`, when handing design over, or when the owner
  wants to test a whole new look.
---
# Design system

Read `design/PHILOSOPHY.md` and `design/HANDOFF.md` first (if `HANDOFF.md`, `DECISIONS.md` or `tokens.json` are missing, create them after the first `generate`). Values live in
`design/tokens.json`; do not hard-code what a token covers.

## Palette
1. Ask the owner how many colors: 4, 6 or 8 (clickable choice; 6 is the
   default if they have no preference). Ask for a base hue if they have a brand.
2. Run `python design/palette.py generate --colors N [--hue H] [--radius R] [--status fixed]`.
   It writes `tokens.json`, `palette.md` and `palette.png` (needs Pillow for the PNG).
3. Golden ratio: hue step 137.5 degrees, use shares fall by 0.618.
4. Save `palette.png` and `palette.md` to the project files too.
5. Add one line to `design/DECISIONS.md`.

## Status colors
`--status fixed` appends ok, warning, error, info and unknown after the brand
colors in `tokens.json`. They never change with the theme; use only those the
app's real status set needs.

## Design layer
To test a new look, follow rules 7-17 in `design/PHILOSOPHY.md`: branch `design`,
separate UI layer over the same engine, owner-only switch, approved mockup first.

## Radius
Concentric: inner = outer minus padding, never below half the outer
radius (a 16 px card never has a nested radius under 8 px).

## Motion and interaction
Rules 18-28 in `design/PHILOSOPHY.md`, values in `tokens.json` `motion`. Submenus
always use a five-point safe triangle and 50 ms hover intent, nothing else. Use
the tokens (`response_ms`, `micro_ms`, `target_min_px`, `menu_max_items`); do not
hard-code them.

## Verify
`python design/palette.py check` must pass (CI runs it). Update
`design/HANDOFF.md` when stopping, so a human studio or another agent can continue.

## Light and depth
Rules 29-33 in `design/PHILOSOPHY.md`. Neumorphic light and shadow is opt-in and
only for lighting and depth, never for the actual design, unless the owner asks
for the full look. Offer it as a clickable choice when a UI looks flat.
