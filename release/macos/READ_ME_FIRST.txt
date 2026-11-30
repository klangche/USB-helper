USB-helper {version} for macOS (universal)

This app is signed ad hoc, not by an Apple developer account. Drag
USB-helper.app to the Applications folder and open it. The first time,
macOS says Apple could not verify it. If you trust this download:

1. Click Done.
2. Open System Settings > Privacy & Security.
3. Under Security, click Open Anyway next to USB-helper, and confirm with
   your password.

This is needed once for each version you download; later starts of that
version and in-app updates do not ask again. If macOS instead says the app is damaged and offers no Open Anyway,
open Terminal and run:

   xattr -dr com.apple.quarantine /Applications/USB-helper.app

This clears quarantine only from USB-helper.app. It does not change Gatekeeper
settings or affect other files. Then open USB-helper.app from Applications.
No .NET installation is needed.

Source PDFs are drawn by PDFium (https://pdfium.googlesource.com/pdfium/),
Copyright 2014 The PDFium Authors, under the BSD 3-Clause and Apache 2.0
licences, built by pdfium-binaries (https://github.com/bblanchon/pdfium-binaries,
MIT licence), through PDFtoImage (https://github.com/sungaila/PDFtoImage,
MIT licence).
