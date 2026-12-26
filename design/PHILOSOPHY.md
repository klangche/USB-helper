# Design philosophy

Owner rules come first. Where this file and `AGENTS.md` differ, `AGENTS.md` wins.

1. Professional first: dense, legible, keyboard first. No emojis; real icons and symbols are fine when they carry meaning (see `apple-design`).
2. One source of truth: `design/tokens.json`. Never hard-code a color or radius that a token covers.
3. Golden ratio colors: hue step 137.5 degrees, usage shares fall by 0.618 per color. Always ask the owner for 4, 6 or 8 colors first; 6 if they have no preference.
4. Concentric corners: inner radius = outer radius minus the padding between them, never below half the outer radius.
5. Contrast: ink on surface at least 4.5:1 (checked by `palette.py check`).
6. Every design decision gets one line in `design/DECISIONS.md` with date and reason.

## Design layer (a new look for any project)

Use when the owner wants to try a whole new look without touching the engine or data. Applies to a desktop app, web page or CLI.

7. Own branch `design`, a side track. Never merged to the integration branch without the owner's ok.
8. Separate UI layer: own windows or pages and layout over the same engine, view models and data. Behavior never forks; every command stays reachable.
9. An owner-only switch (licence or email) selects the layer. The default look stays untouched.
10. Mockup first: a plan and a mockup image using the project's real content (never invented data) are approved by the owner before building.
11. Important state is always visible (selected rules, scope, mode, warning count) in a fixed header. Details, warnings and secondary views open as popups.
12. Where the app watches something, an always-visible live indicator bound to real data proves it is live.
13. Brand colors are set by the theme (`tokens.json` `colors`). Status colors (ok, warning, error, info, unknown) are fixed, never themed, and match the app's real status set. Add them with `palette.py generate --status fixed`.
14. Identical on every OS: same window, layout and menu items in the same order. Add only what the OS requires (macOS: app menu with About, Settings, Quit, plus Edit and Window).
15. Readability minimums: body text at least 14 pt, secondary text at least 13 pt, ink on surface at least 4.5:1, checked in light and dark.
16. Screenshots only where the source has a UI. UI presence is decided by `type` in `.controlroom/screenshots.json` (none = no UI); a CLI or library gets none unless it renders from another kind of source.
17. English only, all text.

Regenerate with `python design/palette.py generate --colors 6 [--status fixed]`; verify with `python design/palette.py check`.

## Motion and interaction

Values live in `tokens.json` under `motion`; `palette.py check` enforces the submenu values. Source: owner decision, 2026-12-16.

18. Submenus use one method only: a five-point safe triangle (pointer, the submenu's near corners and far corners) plus a 50 ms hover intent. No other delays, no diagonal-only variants. The item under the pointer takes over after 50 ms; a pointer moving inside the triangle keeps the open submenu. Cards or popups over the menu are exempt from the triangle.
19. Confirm with a pulse: one short pulse on the control that was used (for example a saved button), never a toast alone.
20. Expand the same element instead of swapping views, so the user keeps their place.
21. Crossfade state changes (label or icon swaps) with a slight blur; never hard-cut.
22. Scrollable lists rubber-band past the edge and spring back.
23. Reveal content with masks, not only opacity.
24. Stage the focus: when a popup or card opens, dim or mute the background; one focus at a time.
25. Fitts: primary and frequent targets are large and close to the pointer; pointer targets at least `target_min_px`.
26. Hick: at most `menu_max_items` choices per group; group or search beyond that.
27. Doherty: respond within `response_ms`; if work takes longer, show progress at once.
28. Micro-transitions take at most `micro_ms`. Honor reduced-motion: no movement, crossfade only.

## Light and depth (neumorphism, opt-in)

Soft light and shadow, not a look. Reference: ui-neumorphism by AKAspanion (MIT). Source: owner decision, 2026-12-24.

29. Use it only for lighting, shadows and depth on an existing design; never change layout, components, palette or content because of it. Use it fully (a whole neumorphic look) only when the owner asks.
30. Two shadows per surface: a dark one toward the lower right and a light one toward the upper left, both from one fixed light source. The surface color equals the background. Raised = outer shadows; pressed or selected = inset shadows.
31. Derive shadow colors from the surface token (a darker and a lighter shade of it), as CSS variables per theme (light and dark), so a theme switch swaps them. Do not hard-code them.
32. Keep it readable: ink on surface at least 4.5:1, state never shown by shadow alone (add a label, icon or color), and focus rings stay visible. Check in light and dark.
33. Use it sparingly: a few key surfaces (cards, toggles, sliders), not every element. Adopt the ui-neumorphism library only if the owner asks; the rules above work with plain CSS.
