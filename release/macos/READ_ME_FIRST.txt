USB-helper {version} for macOS (universal)

This app is signed ad hoc and not notarized by Apple: USB-helper is not yet
in the paid Apple Developer Program, so macOS quarantines the download. Drag
USB-helper.app to the Applications folder. Before the first start, open
Terminal and run:

   xattr -dr com.apple.quarantine /Applications/USB-helper.app

This clears quarantine only from USB-helper.app. It does not change Gatekeeper
settings or affect other files. Then open USB-helper.app from Applications.
Without it, macOS says Apple could not verify the app and offers Move to
Trash; if it also offers Open Anyway in System Settings > Privacy & Security,
that works too. This is needed once for each version you download; in-app
updates do not need it. No .NET installation is needed.

Source PDFs are drawn by PDFium (https://pdfium.googlesource.com/pdfium/),
Copyright 2014 The PDFium Authors, under the BSD 3-Clause and Apache 2.0
licences, built by pdfium-binaries (https://github.com/bblanchon/pdfium-binaries,
MIT licence), through PDFtoImage (https://github.com/sungaila/PDFtoImage,
MIT licence).
