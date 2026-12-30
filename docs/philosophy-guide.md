# Your USB philosophy in USB-Helper

A guide for manufacturers who have not used USB-Helper before (#376).

## What USB-Helper does with your file

USB-Helper checks a USB setup: a computer, and the docks, hubs, extenders,
cables, cameras and microphones behind it. It judges the setup with a
**philosophy**: how a manufacturer counts a USB path, and the limits it sets.
Your philosophy is one small text file. When a user picks it in "USB
philosophy", every device is judged by your counts and your limits, and the
result names your document as the source.

USB-Helper **measures the setup itself**. It also knows the computers: their
built-in hubs, their chips, their ports and whether they extend a desktop over
MST. None of that goes in your file. A file that tries (for example with
`mst`) is rejected, with the reason.

## The three things you decide

1. **What you count.** `chain` is the hubs in a row in front of a device, the
   computer's own hubs included. `tiers` is USB's tiers, from the computer's
   root hub to the device. `room` is only the hubs in the room, not the
   computer's own.
2. **Your limits.** For each count: a recommended number (a warning above it),
   a maximum (a fault above it), or both. You can be stricter for cameras,
   microphones or speakers (HID devices too, in the wizard), on USB 2 or USB 3, or on one computer chip.
3. **Your cables.** Notes on cable lengths, and the cable models you approve,
   with the hubs and tiers each adds. These are notes only: they never change
   a result.

How the computer's own hubs are counted, and how much active cable adds a
tier, are part of the first choice: you pick which of the app's facts to use,
and never give the computer's hubs yourself. For a count of your own, with
weights, ask the USB-Helper owner.

## Quote your own documents

Every limit in a manufacturer philosophy carries the **exact words** it comes
from, and the source they are in: the document's title, its version or date,
and its link or PDF. Name the page when you can. Copy the words as they are,
with no rewording. USB-Helper shows them next to each result, so a user can
see where a number comes from.

## Two ways to write it

- **The wizard (easiest).** It needs an unlocked USB-Helper: ask the
  USB-Helper owner for an unlock code. Then pick **Custom** in "USB
  philosophy", click **Wizard...**, and choose **A manufacturer's philosophy**.
  It asks one question at a time, lists what is still missing, checks the file
  as the database will, and **Export...** saves it.
- **The template.** [`v5/guides/.template.yaml`](https://github.com/klangche/USB-helper/blob/database/v5/guides/.template.yaml)
  on the database branch is a complete philosophy with placeholder words. Each
  key has a comment saying what it means, and ten examples show the usual
  setups (stricter on USB 2, cameras stricter, a room rule for all laptops,
  tiers with cable length, an approved active cable, ...). To use an example,
  remove the `# ` in front of its lines. It needs no unlock code.

## Test your file

In USB-Helper, open **Settings** and click **Test a philosophy file...**; this
works without an unlock code. Pick your file. USB-Helper reads it exactly as it
reads the philosophies it ships, then either says it loads, or lists every
problem with its line number.

Name the file `<your-name>-<YYYY-MM-DD>.yaml`, with the date of your sign-off
inside it, for example `acme-2026-12-01.yaml`.

## Send it back

Send the file to the USB-Helper owner, with the documents you quote, or their
links. A new version is a new file with a new date; the old one is kept as
history. Your sign-off (your name, role, company and the date) says who
approves each version.
