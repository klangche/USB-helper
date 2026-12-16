# Design layer (side track, branch `design`)

A completely separate UI shell over the same engine, view models and data, behind the owner-only "New design" switch (licence linus.klang@gmail.com). Never merged to `dev` without the owner's ok. All text English.

## Shell (approved mockup v4)
- Left sidebar: View (Tree, Overview, Results), Actions (Export, Tests, Settings).
- Always-visible header: philosophy with signer, ticked systems, "Judge this computer", warning count. Warnings, details and overview open as popups.
- Always-visible live line (the aliveness strip) at the bottom.
- Tree is today's tree: HOST, green USB line, separate grey Displays line, tiers, hubs, real statuses.

## Windows and Mac identical
Same window, sidebar, header and live line on both. Everything lives in the sidebar and popups, so the menu bar shrinks to File (Refresh, Settings, Exit) and Help (Check for updates, Unlock, About), the same order on both; on macOS they appear only in the native menu bar (no duplicate in the window). Only what macOS requires is added natively: the app menu (About, Settings, Quit), Edit and Window. No other per-OS differences.

## Colours
5 brand colours (surface, ink, accent, line, muted) set by the theme. Status colours (green, grey, orange, purple, red) are fixed and never theme-dependent.

## Readability rules
Tree text at least 14 pt, tier text at least 13 pt, ink on surface at least 4.5:1 (`python design/palette.py check`), checked in light and dark.

## Build slices
1. Extract the tree area from MainWindow into a UserControl used by both windows (no visual change).
2. DesignWindow shell: sidebar, header, live line, popups.
3. Settings layout for the new design.
