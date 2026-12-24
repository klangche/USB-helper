# How to make or change a theme

The new design (V2) is one file, `src/UsbHelper.App/V2Theme.axaml`. A theme is a change to that file, or one more file loaded after it. Nothing else holds colours, radii or fonts of the new design.

## The rule: the whole app, nothing missed

A theme changes everything that can open, not only the main page: the sidebar and header, every page, every flyout and drop-down, every dialog, the wizard, the file pickers' frames, the log, the PDF viewer. This is enforced:

- `design/theme-coverage.json` lists every `.axaml` file with what it is and how many popups or drop-downs it holds.
- `ThemeCoverageTests` fails when a file is added, or a popup, flyout, context menu or drop-down is added, until you have opened it in the new design (light and dark) and updated that list.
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

1. Open every page (Setup, Tests, Log, Export, Settings) in light and dark.
2. Open every header popup (Judged by, Compare against, This computer) and every drop-down.
3. Open every dialog: the wizard, Open blank YAML, Report computer, Report bug, About, Update, Session, Refresh, the PDF viewer, the log.
4. Run `dotnet test`. If `ThemeCoverageTests` fails, a file or popup is new: fix it, then update `design/theme-coverage.json`.
5. Add one line to `design/DECISIONS.md` with the date and reason.
