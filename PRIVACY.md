# Privacy policy

_Last updated: 2026-12-31. Applies to USB-helper (Windows, macOS and the Microsoft Store version)._

USB-helper runs on your computer. It has no advertising and no analytics or telemetry. It needs no account to use; only free Pro outside the Store version asks you to sign in with GitHub, and only then does the developer receive anything from the app (see below).

## What the app reads

It reads your computer's USB, display and system information (model, ports, devices, monitors) to draw the tree and check it. This stays on your computer. It does not read serial numbers, hardware or provisioning ids.

## Camera and microphone

The camera and the microphone are used only after you pick one on the Tests tab, while that tab is shown or a test runs, and after your computer's own permission question where it has one. To list the camera sizes, Linux opens each camera briefly without reading a picture. If you say no, only the camera or microphone test stops; the rest of the app works.

The camera test counts frames and can show a live preview. It never saves camera pictures by itself. The microphone test shows the level. Only when you press Record is sound kept, in memory, until you record again or close the app; you can play it back through a speaker you choose. It is written to a file only if you choose to save the recording, where you pick. The app sends neither pictures nor sound anywhere. A screenshot you export shows what is on screen at that moment.

## What is stored on your computer

- **Settings** (a file in the app's settings folder): your choices, your company logo if you add one, that you have Pro from the Microsoft Store, and, if you unlock by GitHub sign-in or with a code, the email address and code.
- **Your own files**: custom guides and the cache of source PDFs you opened.
- **Log**: kept in memory, and copied to a `log` folder next to the settings while the app runs. It can contain device names, the company name and the licensed email. The copy is deleted when the app closes normally. After a crash, at most three copies are kept so the app can offer to include one in a report, until you answer that prompt.

You can delete all of this by removing the app's settings folder. Opening an export directly ("Open") also leaves a copy in a `USB-Helper export` folder in your temporary folder.

## What the app sends

Only these web requests. Apart from the GitHub sign-in you start yourself, they hold no personal data. Each one shows your IP address to that server; the update and database checks also send the app name and version (`USB-helper/<version>`):

- **Update check** at start and on Refresh (can be switched off in Settings), and database and USB standards updates at start, on Refresh and on Check for updates: to GitHub (`api.github.com`, `raw.githubusercontent.com`, `github.com`). GitHub's privacy statement applies.
- **Free Pro** (not in the Store version): the GitHub sign-in when you start it, to `github.com` and the developer's Pro server; and, in an app unlocked with a code, a request at start for the list of retired codes.
- **A source PDF**, only when you click it, from the manufacturer's website.
- **Microsoft Store**: in the Store version, the app asks Windows whether you own the "USB-Helper Pro" add-on, and buying it is handled by Microsoft. The developer gets no purchase data from the app. Microsoft's privacy statement applies.

Unlock codes are checked offline. The app does not send your email anywhere.

## Free Pro by GitHub sign-in (not in the Store version)

You approve the sign-in on github.com. The app asks only to read your email addresses. It sends the sign-in token once to
the developer's Pro server (Cloudflare, Inc.), which asks GitHub for your username and verified email, gives back a code
and does not keep the token. Saved: the date, your GitHub username and account number, your email and the code, to give you Pro, give the
same code again and be able to retire it (GDPR Article 6(1)(b)). Also saved: how many times you have signed in and the
date of the last time, only to spot problems with sign-in or sharing (legitimate interest, Article 6(1)(f)). The developer can stop a code, or block a person who
misuses it (legitimate interest). A blocked person's email address and GitHub account number stay on the server's block
list so that sign-in can refuse them. The date of the block is saved too, and the other sign-in details are kept, without the code. A copy of both lists, without the codes, is kept in the
developer's private repository on GitHub. An app with a code asks the server for the list of retired codes when it
starts and it has or had a code; that request holds nothing about you, and the list is only fingerprints (SHA-256) of stopped codes, without
names or emails. You can also withdraw the app's access at
github.com/settings/applications. To have your data removed, see "Licence emails" below.

## What you choose to share

Exports (PDF, text, setup file, PNG, zip, log) are saved only where you choose and sent nowhere by the app. They can contain device and monitor names, the computer's manufacturer and model, the room or company name and licensed email you entered, and system log messages. Serial numbers, the computer's name and user names in folder paths are left out, and the log messages are kept as they are, so look through an export before you share it. File > Report this machine and File > Submit bug or request save one file where you choose (your text, the computer's make, model and chip, the USB tree, displays, results, log, a crash log if you report a crash, and system data such as firmware, drivers, power, displays, audio and camera devices, storage and recent system events) and open a GitHub issue form that only has the type, title, model, platform and version filled in, plus the measured USB facts for a machine report. The app uploads nothing: you attach the file yourself.

From version 0.20.1, official builds encrypt that file, both as a report and as a setup file. You can look through its tree and log by opening it in USB-Helper; the other data in it is not shown. The developer can decrypt a file you attach. The encryption is not a security measure: the key is inside the app, so a skilled person can get it. Treat a shared file as readable by others.

## Licence emails

This is the only personal data the developer (Linus Klang, who is responsible for it) keeps. For a code made by hand: your email address, the date and the code (sealed), stored in a private repository on GitHub (GitHub, Inc., United States; see GitHub's privacy statement). For a GitHub sign-in: your GitHub username and account number, email address, the date and the code, the number of sign-ins and the date of the last one, stored with Cloudflare, Inc. (United States), and a copy with a fingerprint of the code instead of the code in that private repository. The address may also be in that repository's records of the runs that made the code. The address is used only to make, deliver and look up your code, because you asked for it (GDPR Article 6(1)(b)). It is not shared or used for anything else.

It is kept until you ask to have it deleted. You can ask to see it, correct it or have it deleted: reply to the message that gave you the code, or open an issue (issues are public, so leave your email address out; after a GitHub sign-in your username is enough). Deleting removes you from the list, the block list and those run records; the fingerprint of a stopped code stays, and a deleted person can sign in again; older versions of the list remain in that private repository's history, which only the developer can read. You can complain to your data protection authority; in Sweden that is IMY (<https://www.imy.se>).

## Children

The app is not aimed at children and collects nothing from anyone using it.

## Changes and contact

Changes are made in this file and the date above is updated. Questions or deletion requests: open an issue at <https://github.com/klangche/USB-helper/issues/new/choose>.
