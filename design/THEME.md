# How to make or change a theme

The new design (V2) is one file, `src/UsbHelper.App/V2Theme.axaml`. A theme is a change to that file, or one more file loaded after it. The rules below are locked: a change to them is the owner's call.

## The rule: the whole app, nothing missed

A theme changes everything that can open, not only the main page: the sidebar and header, every page, every flyout and drop-down, every dialog, the wizard, the file pickers' frames, the log, the PDF viewer. This is enforced:

- `design/theme-coverage.json` lists every `.axaml` file with what it is and how many popups or drop-downs it holds.
- `ThemeCoverageTests` fails when a file is added, or a popup, flyout, context menu or drop-down is added, until you have opened it in the new design (light and dark) and updated that list.
- `ThemeCoverageTests` also fails when a kind of field (text box, drop-down, number field, time or date picker) is used without a style of its own in `V2Theme.axaml`.
- Nothing may open in a window of its own (it opens behind the main window and lags the app). Every dialog is an `InAppDialog` on the main window's dialog layer. The dialog layer carries `V2Theme.axaml` while the new design is on, and any open popup is closed before a dialog opens, so a dialog is always on top.

## Where things live

| What | Where |
|---|---|
| Colours, sizes (the V2 resource keys: `V2Canvas`, `V2Surface`, `V2Side`, `V2Line`, ...) | `V2Theme.axaml`, `Styles.Resources`, one set for Light and one for Dark |
| Control styles (buttons, chips, flyouts, ListBox, scrollbars) | `V2Theme.axaml`, below the resources |
| Frame of every dialog, popup and wizard | `Border.dialogcard` in `V2Theme.axaml` (the classic look is in `Themes/DefaultTheme.axaml`) |
| Motion of dialogs, popups, menus and the tab pill (not loaded with reduced motion) | `V2Motion.axaml` |
| The still, soft page behind a dialog or centred popup (never a live blur: too costly) | `Backdrop.cs` |
| Status colours (ok, warning, over limit) | Fixed, never themed |

## The V2 rules (locked, owner 2026-12-24)

The look is set. Change a rule here and in the code together, and only when the owner asks. `V2DesignTests` reads the three value rows and the exceptions table below and checks `V2Theme.axaml`, `V2Motion.axaml` and `DesignShell.axaml` against them.

| Value | Allowed |
|---|---|
| Corner radius | 2, 3, 6, 8, 12, 14, 15, 18, 20, 22 |
| Font size | 8, 10, 11, 12, 13, 14, 15, 18, 24 |
| Duration in seconds | 0.18, 0.2 |

- Corners: 22 dialog, 20 page card and status rail, 18 popup, 14 group inside a card or popup, 12 button and field, 15 round 30 px toggle, 8 chip, 6 scrollbar, 3 tree mark, 2 the small ProAV mark.
- Edges: on every page the card starts where the header buttons do (16 px) and ends at the same place, and the status rail ends where the header row does (`PageEdgeTests`). Only Setup shows the header row: on every other page it folds away and the card and rail rise to 16 px from the top (`HeaderFold.cs`, owner 2026-12-30). The card has 24 px padding on the left, top and bottom and none on the right: each page keeps its own content clear, so every scrollbar stands 8 px from the card's edge (`ScrollBarPlaceTests`). Exception: the USB standards page runs to the card's top and bottom edges, and its text fades under the field and button at the top (owner 2026-12-30).
- Status rail: it lies over every page and never pushes it, and starts closed (`StatusRailOverlayTests`). Closed, all of it opens it; open, the arrow button or its right edge from top to bottom closes it, beside the content and scrollbar, with no colour change under the pointer (`StatusRailTests`).
- Depth: the selected tab and the header buttons use `V2Lift`, the page card and the rail `V2CardShadow`. No see-through surfaces.
- Popups and dialogs: on the main window, over a still, soft picture of the page (`Backdrop.cs`), never a live blur.
- Motion: popups, dialogs and menus fade and grow from 0.96 in 0.18 s; the tab pill and page change take 0.2 s (the pages fade and move 24 px the way the sidebar is walked, `PageMove.cs`, and the header row folds with them); the rail takes 0.36 s and moves as one sheet; opening it glides to a stop, closing it settles a few pixels past its end. Its content rides on it, fading softly at the right edge; the content below the status comes in once the word has lifted out of its way (set in `DesignShell.axaml.cs`). The closed rail's status capsule is the open status bar pushed together, the same height, and its word is dragged into the bar like something soft: it runs like a string through a pipe that stands still at the right edge: up that side, round one corner and left along the bar, first letter first, and back the same way; it never leaves the panel, and the content below stays out of its lane (`StatusMorph.cs`, owner 2026-12-25). Nothing moves when the system asks for reduced motion.
- A scrollbar shows while its page scrolls or the pointer is on it, and fades out in 0.2 s once the pointer leaves it or 1 s after the scrolling stops; a held thumb keeps it (`ScrollBarFade.cs`, `ScrollBarFadeTests`, owner 2026-12-26).
- Buttons keep their size in every state (`ButtonSizeTests`). While pressed, a button or a choice (chip, tab, segment) goes into the page: 3 % smaller around its own centre, a raised one swaps its shadow for an inner one (`V2Sunk`), and it comes back softly in 0.18 s; with reduced motion it just changes. It never slides down (owner 2026-12-25). On a button or chip only what is drawn shrinks, so the click area keeps its full size (`V2ButtonTests`). A chosen one stays raised (owner 2026-12-25).
- Buttons (`V2ButtonTests`): a button that can be pressed is raised like the selected tab (white, `V2Lift`, a `V2ButtonLine` hairline), blue tinted under the pointer and flat while pressed. One that is off is flat (`V2ButtonOff`) with faded text and no shadow. A chosen choice is solid blue, and `Preview | Duration test` looks like the other choices. A button that is only text or a mark (Refresh, the close cross, the info marks, tree and table rows) has the class `plain`.
- A button in a list row, such as Clear in the status panel, has the class `small`: 12 px text, 8 corner, at least 26 high (owner 2026-12-26).
- Header: the three buttons have two lines, a small label over a medium value. "This computer" shows "Not measured" or "Measured" and is read as one sentence; on or off it looks like the buttons beside it and never turns blue (owner 2026-12-26).
- Tree: it is never trimmed. Its lines, the multimedia marks, the tier and the "hubs in front" text always stay.
- Tier ruler (`TierBar.cs`): a limit's line runs under its number. Every limit line is even dots (`TierDotsTests`): orange for camera and audio, dark grey (light grey in dark mode) for the philosophy's general one. Each has one line, at its lowest limit (recommended or max); tier 7 is USB's own max and gets none. The numbers stand on top, and each line's icons sit under its number, on the line: camera; microphone and speaker for audio; all three when both share the limit; a stop sign for the general one (owner 2026-12-25). A row shows its device's icons instead of words: camera, microphone, speaker, or a sound wave when the device does not say which way its audio goes (`KindIcon.cs`, own drawings; owner 2026-12-24). Added computer hubs continue the bar in teal dots.
- Text: English, no emoji icons.

### Exceptions

A value outside the rules needs a row here, with its reason.

| File | Value | Reason |
|---|---|---|

## What a theme may change

Colours of the canvas, surfaces, lines and accent; corner radii; paddings; font weights and sizes; shadows; control shapes. It may not remove a feature, the tree or its lines, the multimedia icons, or the tier text. Light and dark both need values. Text on a surface keeps a contrast of at least 4.5:1.

## Template for a new theme

Copy this to `src/UsbHelper.App/MyTheme.axaml`, load it right after `V2Theme.axaml` (in `DesignShell.axaml`'s `UserControl.Styles` and in `MainWindow.ThemeDialogs`), and change only what differs:

```xml
<Styles xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml">
  <Styles.Resources>
    <ResourceDictionary>
      <ResourceDictionary.ThemeDictionaries>
        <ResourceDictionary x:Key="Light">
          <SolidColorBrush x:Key="V2Canvas" Color="#EEF2FB" />
          <SolidColorBrush x:Key="V2Surface" Color="#FFFFFF" />
          <SolidColorBrush x:Key="V2Side" Color="#F8FAFF" />
          <SolidColorBrush x:Key="V2Line" Color="#E3E8F3" />
        </ResourceDictionary>
        <ResourceDictionary x:Key="Dark">
          <SolidColorBrush x:Key="V2Canvas" Color="#0F1218" />
          <SolidColorBrush x:Key="V2Surface" Color="#1A1F29" />
          <SolidColorBrush x:Key="V2Side" Color="#151A23" />
          <SolidColorBrush x:Key="V2Line" Color="#2A3140" />
        </ResourceDictionary>
      </ResourceDictionary.ThemeDictionaries>
    </ResourceDictionary>
  </Styles.Resources>
  <Style Selector="Border.dialogcard">
    <Setter Property="CornerRadius" Value="18" />
  </Style>
</Styles>
```

## Checklist before a theme or a new popup is done

1. Open every page (Setup, Tests, Log, USB standards, Export, Settings) in light and dark.
2. Open every header popup (Judged by, Compare against, This computer) and every drop-down.
3. Open every dialog: the wizard, Open blank YAML, Report computer, Report bug, About, Update, Session, Refresh, the PDF viewer, the log.
4. Run `dotnet test`. If `ThemeCoverageTests` fails, a file or popup is new: fix it, then update `design/theme-coverage.json`.
5. Add one line to `design/DECISIONS.md` with the date and reason.
