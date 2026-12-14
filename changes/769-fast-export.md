Type: Fixed
Summary: The Windows export is much faster: the system data is read in the background while the name and place are chosen, with fewer and cheaper PowerShell queries. The zip file is written only when the export is finished, so it is never locked or half written, and the window shows a short "Making the export" line instead of freezing.
Breaking: no
