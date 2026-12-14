Type: Fixed
Summary: The export popup has an "Export all" button that ticks every part and saves. A name is optional for the PDF too. File names are "<name>_YYYY-MM-DD_HH.MM.zip", or "usb-helper_YYYY-MM-DD_HH.MM.zip" without a name. The Windows export is much faster: the system data is read in the background while the name and place are chosen, with fewer and cheaper PowerShell queries. The zip file is written only when the export is finished, so it is never locked or half written, and the window shows a short "Making the export" line instead of freezing.
Breaking: no
