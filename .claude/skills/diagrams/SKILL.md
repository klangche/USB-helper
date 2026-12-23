---
name: diagrams
description: Draw a diagram (architecture, flowchart, sequence, state, ER, timeline, swimlane, org chart, roadmap) as one self-contained HTML file with inline SVG, styled from the design tokens. Use when the owner asks for a diagram, chart of a process or system, or a visual in a pull request or doc.
---
# Diagrams

Adapted from cathrynlavery/diagram-design (MIT, Copyright (c) 2025 Cathryn Lavery).
This is the short rule set. The upstream skill has 50+ diagram types, importers
(Mermaid, draw.io, Excalidraw, PlantUML) and checkers; install it only when the
owner needs those: `npx skills add cathrynlavery/diagram-design`.

## Steps

1. Pick the type from the question the diagram answers: flow (what happens
   next), structure (what contains what), sequence (who talks to whom, in
   order), state (what can change into what), timeline (when). State the
   choice in one line before drawing.
2. Take colors, radii and fonts from `design/tokens.json` (`design-system`
   skill). No tokens yet: ask the owner for the palette; never invent a brand.
3. Write one `.html` file with inline SVG: no external fonts, scripts or
   images, so it opens offline and survives a screenshot in CI.
4. Check it before handing over (every item):
   - Text is at least 12px and readable at 100% zoom.
   - Contrast meets WCAG AA; meaning never depends on color alone.
   - Every node and arrow has a label; arrows do not cross where a reorder
     avoids it; at most about 9 nodes per diagram (split otherwise).
   - Text sits inside its box; nothing overlaps.
   - No emojis; labels and shape carry the meaning, icons only where they add meaning (`apple-design`).
5. Render it (Playwright screenshot) and look at the image. Attach the
   screenshot to the pull request when the diagram is part of the change.

## Style

Quiet and professional: one accent color for the single thing to look at,
neutral grays for the rest, thin lines, generous spacing, left-to-right or
top-to-bottom reading order, title and one-line takeaway above the figure.
