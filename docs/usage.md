# Using USB-helper

The window, the tree, the log, the exports and the settings in detail.

Start USB-helper from the Start menu (installer) or `USB-helper.exe` in the
`USB-helper` folder (portable zip; see [Install](install.md)). The window opens at once and
shows what it is reading
("Loading database...", "Reading USB devices...", "Reading displays..."); the
profiles and the tree fill in as they arrive. The window shows the USB tree.
Its root is this computer, named after its computer profile when one matches,
else by the manufacturer and model Windows reports, else by its machine name;
its children are the computer's ports with something on them (#370). Both halves
of a USB-C connector, its USB 2 and USB 3 halves, which the system shows on two
buses and often on two controllers, are one row, "USB-C port 1"; another port is
named as the system names it, "Port 3". After the ports, "Built into the
computer" holds the devices inside it (a webcam, a fingerprint reader,
Bluetooth: in the computer's own container on Windows, or on a port the system
calls internal), and, only when something cannot be placed on a port, "Other USB
ports (not identified)", whose hover says why; it stays open while the tree follows what is plugged in. Controllers and root hubs are no
rows: the port's hover names the controller and root hub of each half. A USB4 dock is its own row below
its port, "USB4 dock: PS9010 (router, depth 1, 40 Gbps (2 × 20))", with the dock's hubs below it. The
last part is the link rate the USB4 link runs at now (#580): lane speed times lanes ("10 Gbps (1 × 10)",
"20 Gbps (1 × 20)", "40 Gbps (2 × 20)"). Windows reads it from the dock's USB4 router (its lane speed and width) and
macOS from the Mac's Thunderbolt port (current link speed, width and bandwidth), no administrator rights; the same
dock on the same port gives the same value on both. It is shown only when the system can tell: with no reading
(an older system, a dock behind another dock, an asymmetric link) the row has no rate, never a guess. Plain USB 3
devices stay "10 Gbps or more". The rate is a fact for the reader: it never changes a count, a tier or a rating.
It is in `setup.json` (`usb4_rate`), `tree.txt` and the PDF tree, and "Compare with a setup file..." (Settings) names a
difference in it.
The two halves of a USB 3 hub are one row, "USB3.2 Hub + USB2.0 Hub (1DA0:901A,
USB 2 + USB 3)", with the ports of both below it; it has the worse status of its
two halves, and a mark on its line goes on both halves' lines. A dropped USB 3 hub
stays one row too, with "(disconnected)". Every other hub
and device names the bus of its port: "WPP20 (6993:B022, USB 2)". The Mac and the
PC show the same tree for the same setup.

The selected philosophy's limits are noted in Copy tree as text and in the PDF
report (#371); since #399 the window's rows show only their status, with the
tier and the hubs in front on the row's hover. The limits are noted in its own measure:
on the row where its recommended or max is reached ("Ochno: chain max 5 hubs ·
reached here") or passed ("PureLink: tiers recommended 4 tiers · passed here (5)"), and on the
deepest hub of each path still within it, with how many more hubs fit behind it
("Ochno: chain max 5 hubs · 2 more fit behind"); each label names the
philosophy's measure, here Ochno's chain. A recommendation is orange ("Above
recommendation"), a maximum purple ("Exceeds limit"). A device rule, such as a camera rule, is marked on the rows of that kind only, with
how many more hubs fit in front of the device. When the two halves of a hub shown as
one have different markings, each names its bus.
Only what the philosophy states is marked: without a limit there is no marking.
The counts are this computer's as measured (#368); without a profile for this
computer, the first ticked system's. Copy tree as text and the PDF report add the
markings after the row.

Thin lines join the items, starting at the
computer. Each line is drawn in the worst status of everything it leads to: a
tree within limits is green all the way, and one purple or missing (red)
device colours its path up to the computer while its neighbours within limits
stay green. The short line into each hub and device keeps that item's own
status colour, and a dot in that colour is in front of its name. The result
word follows the name only when the item is not within limits, and such a row
has a light background in its status colour; a row within limits shows no word.
The words say what the app knows (#543):

| Colour | Word | When |
|---|---|---|
| Green | within limits | within every limit of the philosophy, no observed fault |
| Orange | above recommendation | above a `recommended` value |
| Orange | reconnected | unplugged and back in this session |
| Purple | exceeds limit | above a `max` value (predicted) |
| Purple | above USB's maximum | more than 7 tiers (`usb.max_tiers` in base.yaml, USB 2.0 §4.1.1), whatever philosophy is picked, also none (#658); the finding starts "USB-IF:" (#660) |
| Purple | fault observed | the operating system reports an error on the port or device |
| Red | missing | seen earlier in this session, no longer present |
| Grey | not enough evidence | no profile, a limit not defined, or a count that is incomplete |

Hubs and devices show
the product name they report, falling back to the Windows name. A port on a hub is not
a row of its own: the hub or device on it shows the port number in a small box
in front of its name (the computer's port rows have the box themselves), and a disconnected
device keeps the number of its last port. Hovering the box shows the port
(#266): its name and bus, a small connector drawing (rounded for USB-C, with
the USB 2 pair and the USB 3 lanes green when in use, grey when not, an empty
outline when not detected), whether it is USB-C, the other half of the
connector on the other bus when it is known (the companion port, or the halves
paired while testing ports), and whether it is one of the computer's own ports,
inside the computer or on a hub. USB-A versus USB-B, the DisplayPort lanes,
power and the cable's e-marker are never read, so the hover says they are not
detected. While hovering, the rows from the computer to that port are
highlighted in light blue. Empty ports are left
out.

A camera or an audio device has a symbol in front of its name (#276): 📷 for a
camera, 🎙 for a microphone or speaker, both for a webcam with a microphone.
Hovering the symbol says what the device is, how the app knows (reported by the
operating system, or selected by you), why it is judged more strictly (cameras
and audio devices send a steady stream, so they get a lower depth), and the
limits of the guide in use for that kind with their source. When the system
does not say, select the kind by hand: right-click a device row (or press
Shift+F10 or the menu key) and choose Camera, Audio, Camera and audio, or
Neither; "Use what the system reports" removes it. A kind selected by hand has
"✎" after its symbol, is judged by the same stricter rules, is noted in the log
("Device kind of … selected by hand: camera") and is carried in the setup export.
Like the cable marks, it lasts until the app closes. A port with a problem keeps its own row, "Port 2: ...", with what is on
it below. Only the port rows (and the built-in and other groups) can be collapsed: click
a row's chevron, double-click it, or use the left and right arrow keys to hide or
show what is on it; while it is hidden the row's name is bold. Only the ports of
the selected controller (see below) are open. The computer's row, the Displays
group and everything below a port row are always open. Until you select an item
or open or close a port row, the
tree follows what is plugged in: a controller that gains hubs or devices and
then has more than the selected one is selected and opened, and the others
are collapsed. Here disconnected devices count too, so a dropped dock keeps
its place until a bigger tree arrives or its disconnected devices are
cleared. A selected controller that loses devices stays selected, so a brief
drop does not jump away and its disconnected devices stay in view; a tie
never switches. After your own choice, it is kept while the app runs;
Refresh follows again, starting from the busiest controller by connected
hubs and devices. A
DisplayLink device is shown as a display: a "Display" badge and "Extended
display: DisplayLink driver required" before its name;
every hub above it says it "has a display". After the ports, a
"Displays" group lists each active monitor with its name and output type, for
example "DELL U2723QE (HDMI)"; a monitor without a name, often the built-in
panel, is listed as "Monitor". A monitor is shown under a USB hub or device
instead when Windows says both belong to one physical device: they have the
same container id (for example a USB-C monitor and the USB hub built into it;
the monitor is shown under the highest USB node of that device). Nothing else
places a monitor: the container shared by everything built into the computer
links nothing, and a monitor without a match stays in the group. The log says
when a monitor is shown under a USB node and when that ends. While a
DisplayLink device is connected, indirect monitors
are not listed in the group: they stay under their DisplayLink device.
Selecting the group or a monitor in it does not change which ports are open;
a monitor shown under a USB node selects that node's controller, like anything
else under it.
The group follows monitors as they are connected and removed, and the log
lists the monitors at start and each one connected or removed. A hub or
device on a port that Windows reports as a USB-C connector (from its port connector
properties) has a "USB-C" badge after its name; this changes no result. Empty
ports are not in the tree; the log lists the flag of every port Windows
reports it for. The computer's row shows its hub count, device count and deepest
tier, for example "Hubs: 3 (2+1), devices: 7, deepest tier: 4". The devices are
the connected USB devices, each counted once whatever its bus; hubs (both halves
of a USB 3 hub), root hubs, controllers and ports are not devices. The
numbers in brackets are the hubs per bus, always in the same order: USB 2
(the USB 2.0 tree), then USB 3 (the SuperSpeed tree, USB 3.0 to 3.2). USB4 has
no hubs: a USB4 dock is a USB4 router, and its USB hubs count on USB 2 and USB 3
(#359). When a controller reports a USB4 router, the counts add it, for example
"Hubs: 4 (2+2) · USB4 routers: 1", and the dock has its own row below its port
(see above). When several ports of that controller are in use, the system does
not say which one has the router: it is then named under "Other USB ports". The
log says "USB4 routers of …: 1"
with what reports it. Without a router there is no USB4 part. The first number is
the sum of the hubs on each bus. A USB 3 hub has a half on each bus and the
operating system reports each half as a hub, so one USB 3 hub counts once on USB 2
and once on USB 3: "Hubs: 2 (1+1)". A USB 2 hub counts on USB 2 only. Each bus
has its own chain and its own limits: the hub limits are judged per bus, not on
the sum. The deepest tier is that of any bus. Hovering the counts shows which bus
is which. The counts are the whole computer's, over all controllers. Copy tree as text and the PDF report show
the counts the same way. When the operating system reports no bus at all, there
are no brackets, just the total. The counts say "at least" when a hub, port or bus
could not be read; a hub on a port whose bus is not reported is in the total but
on no bus.
The side panel has a small table, "Hubs, devices and tiers", for what the status
field covers: the whole computer, named as in the tree's header, whatever is
selected (#399), with the same count as the header: first the hubs as in the row counts, "Hubs: 3 (2+1)", and the
devices, "Devices: 7", then one line each for USB 2 and USB 3, each with that bus's
own hub count and deepest tier, the marked active cables counted.
A bus with nothing on it shows zeros; when nothing is connected there is no
table. The numbers say "at least" in the same cases as the row counts, and
when the operating system reports no bus at all the table has one line, "All
buses together".
Each hub and device row
shows its own depth at the right, for example "Tier 4, 2 hubs in front" ("1 hub
in front"; just "Tier 2" with none); hovering the row shows it too. The hubs in
front are the external hubs between the computer's own port and the row, and
the hubs marked on that path. They are information only: no limit is judged by
them. Controllers, hubs built into the computer and
monitors show none. Copy tree as text, the log, the export and the PDF report
keep one line per port ("Port 1 [USB-C]") and the result word on every hub and
device.
Next to the tree is a
summary with the overall result, the status field, disconnected and
reconnected devices and the findings. The overall result, the status field
and the findings cover the whole computer, named under "Status" as in the
tree's header, with the same count (#399). While the tree follows what is plugged in (see above), the selected controller
decides which ports are open: at start, and when that controller disappears,
the controller with the most connected hubs and devices (built-in hubs not
counted) is selected; on a tie the first in the tree, and a controller that
grows past it is selected. Clicking anything stops the following, and the
ports stay as they are until you open or close them, or Refresh. The tree
and the disconnected list always show everything. At the first start only this
computer is measured and nothing is ticked, and a welcome popup asks how you
use the app; click a picture. **Personal troubleshooting** starts that way
every time; closing the popup chooses it. **Pro AV** checks the same systems on every
computer, without measuring this one: Windows Intel, Windows AMD and Mac M-series
(`macos-apple-silicon`), and the platform profile for the detected operating
system and processor when it is another one; uncheck them to judge by others. **Mixed Personal & Pro AV** measures this computer and ticks
Windows Intel, Windows AMD, Mac M-series and Mac Intel.
With "remember" on in Settings, the systems checked last time are used
instead. When the database has none of these, nothing is checked and every
line is grey (not enough evidence). "This computer, measured", above the
operating systems, is on at start for Personal troubleshooting and off for
Pro AV; tick it to judge this computer too.
Computer profiles are never checked
automatically. In the top bar, the philosophy menu (its button names the picked philosophy, for example "USB-Helper philosophy" or "PureLink philosophy") holds the philosophies (guides) on top (USB-Helper,
then PureLink, Ochno, Unisynk and any other guide file, one at a time;
USB-Helper is picked at start and the picked one is kept through restarts and updates, and a guide that is pending verification is not listed). USB Standard is not in the menu: USB-IF's limits are the hidden hardware base under every philosophy, not a
philosophy of its own; a pick of it from an older version becomes USB-Helper (#660) and, below a line, the operating systems with a tick per chip (Windows
Intel / AMD / ARM, macOS Intel / M-series / A-series, Linux Intel / AMD /
ARM). "Simulate computer" is one list of computers, mostly laptops (judged as if the connected setup were plugged into them, their built-in hubs counted as tiers) and machines with known problems or lower limits (computer profiles, never the default). Tick any number; each ticked line is its own result line. Any mix of chips
and computers can be checked. Each line then shows the worst result over the
checked profiles, judged by the picked philosophy; the status field says
"Judged by the PureLink philosophy". The
status panel has one row per judged system, in up to three groups: "This computer"
(while it is measured), "Systems" and "Simulated computers". A group shows only when
something in it is judged. A row is a dot and a name, with nothing more when it is within
limits; chips of one operating system with the same result share a row ("Windows Intel,
AMD"). Otherwise the row says "Over limit", "Fault", "No MST" or "Not fully known" at the
right; a click on a row that is not fully known says why. What is wrong is under "Problems",
above the groups, worst first and each thing once: a missing device (with its Clear), a
fault the system reports, a passed limit with the computers it is true for ("Tier 8, limit 7
· macOS M-series"). Devices with the same cause share an entry, such as "Too deep: 4
devices", each still named. One device has one line per limit ("Tier 6, or 7 on macOS M-series
(recommended limit 5)"), and two with the same name are numbered. The first three entries, four lines each, show until
"Show all". Clicking a line selects its device in the tree, as a click in the tree does,
and opens what was counted, part by part with its origin (#326); what you opened stays open
when the results are built again (#406). The status box says "Over limit on 2 of 7" when
limits are passed and nothing worse is seen. Below the groups are the counts. The result and the line naming
the guide stay at the top of the open panel while the rest scrolls.
What is not known about one hub or device
(for example whether its port is built in) is in that row's hover in the tree
("Not known: …"), what is not known about the computer itself in the
computer's row, and both in the log, never a row of their own. The exported log ends
with every group in full under "Results by outcome" ("Same issue on:",
"Not enough evidence on:", "Within limits on:"), and the PDF report lists them too. This
computer is one of the systems unless "This computer, measured" is unticked, for example "MacBook Pro (16-inch, 2021), measured" (#368):
its own computer file if there is one, else its operating system and chip,
judged with what it measures, such as the hub an M1 Max hides inside itself
(its tier limit) or Windows saying a hub is part of the computer, wherever the
philosophy accepts `detected`, and a device built into it, such as the
webcam, as having no computer hub in front (#399). A checked profile with this computer's
operating system and chip is this computer, so it is judged with what this
computer measures too (#649). Every other checked profile is judged with the
database's values only, so a Mac
with "Windows Intel" checked judges Windows as Windows is in the database: its
computer file or chip value, a hardware fact every philosophy takes (#659). When the philosophy counts "at least" for unknown hubs, a checked
system with no accepted value is judged as a minimum (#574): above a limit it
is marked, within it the count is incomplete. Otherwise a checked system with
no accepted value, or one whose operating
system or chip the philosophy does not cover, is grey with the note "OS and/or
chip is not defined in the X philosophy. Stability is not judged on this
philosophy.", it gets no limit marks in the tree, its findings are not listed
under "Problems", and the "Overall" line says "Not enough evidence: OS and/or chip not
defined in the philosophy". When a checked system is grey although the
philosophy has a limit for it, the "Overall" line says "Not enough evidence: a
count is incomplete" (also when another grey system has no limit);
"Not enough evidence: no profile, or no limit to judge by" is only for when nothing is
checked or no grey system has a number in the philosophy. Below it are only
the checks that are exceeded: hubs, tiers and external displays, each with its count and
limit. The hubs line shows the hubs as in the row counts and the bus that is over
its limit, for example "External hubs: 3 (2+1), limit 1 on USB 2 (exceeded)". A check that is within its limit, or whose limit or count is unknown,
is not shown there; it is in the log. A profile within limits shows only "within limits".
With several profiles checked, the findings come from
the strictest one only and name it (see the [diagnostic rules](database.md#diagnostic-rules)). Plug and unplug
devices: only the affected part of the tree changes. A device that is
unplugged stays red at its last port ("missing"); one that comes back is
orange ("reconnected", was purple before #543) and is listed with the time it
came back. Click "Clear" next to it to reset it.

Is an active cable or extender plugged in that the tree does not show? Click
the small "+" in the middle of the line into the hub or device
behind the cable (or select that item and press Enter or the context menu
key) and pick what it adds from a short menu: None, +1 Hub, +2 Hub (active
extender), +3 Hub, +1 Tier or +2 Tier. "+N Hub" adds N hubs to the hub count of
that port's bus and, by itself, N tiers to everything behind that line, because
every hub is a tier. "+N Tier" adds only N tiers, for an extender or repeater
that is not a hub. The marked line is drawn dashed with a badge saying what it
adds, for example "+2 Hub" or "+1 Tier", so it is clear that you added it and
Windows did not detect it.
Below the list, "Active cable" takes the cable's length in metres and its bus
(USB 2 or USB 3), then Set. Each guide works out what that length adds: Crestron
gives the first 5 m (USB 2) or 3 m (USB 3) free, then one tier per further 5 m
or 3 m, so a 10 m USB 2 cable adds one tier; a guide that does not count cable
length, such as Ochno, ignores it. The badge then says, for example, "10 m USB 2
active copper cable".
Under it, pick the cable's type (passive, active copper, active optical,
USB4/Thunderbolt), one of the selected philosophy's approved models or "Other
cable", and whether it is the host cable (#372). It is ticked at first on a
computer port. Tick it for the cable between two daisy-chained docks too. A
passive cable adds no tiers, whatever its length. A model brings its rated length,
type and bus, and the hubs and tiers its maker says it adds: an Ochno O-EC extension
cable adds none. Hovering the marked row shows the selected philosophy's notes on
that cable, which the PDF report also lists, for example "PureLink: passive USB 3.2
Gen 1 about 2 m (indicative); PureInstall PI6600 (21002) is rated 5 m", or "Ochno:
O-EC-10 is not allowed as the host cable." These notes never change a status.
Click the "+" again to change the mark, or pick "None" to remove it. Marks last until the app closes.

Choose File > Show log to open the log: every event of this session with
its time, newest at the bottom. It lists the start and loading stages, the
database load result, the hardware base's limits with their sources ("USB-IF base (base.yaml, not a philosophy):
usb.max_tiers 7, ..." and one "USB-IF base source: ..." line each, #660), which database is in use ("Database in use: built in,
2026-11-18 (9c92cfe)"), the database update check, per controller its hubs per bus ("Hubs of ...: 3 (2+1)
(USB 2+USB 3)", and "USB4 routers of ...: 1" when a USB4 dock is connected, with how many are on ports whose bus is not reported), per
hub which ports Windows reports as USB-C or not
(ports it says nothing about are left out), every connect, disconnect,
reconnect and error the operating system reports, every profile you check or
uncheck, every cable mark, and every finding when it appears, including the
ones about unknown limits. After the first read and after every USB change
(and every display change that shows), it also lists the whole tree as text,
so the log shows how the tree looked at each moment. Click "Export" in the log
window to save it as a text file (`usb-helper-log-<date>-<time>.txt`), for
example to send with a bug report; File > Export log does the same from the
main window. The log is kept in memory only and starts empty each time the app
starts.

To explain a setup to someone, or to report one to the developers, click
"Export" (the side menu, or File > Export). Export needs Pro: while locked
it leads to the Pro part of Settings. Once unlocked, it asks for the room or system
name (not saved between runs) and what to include. Only the PDF report is
ticked at first; when the PDF is not available (the tree is not read
yet) it is greyed out, its tooltip says why, and nothing is ticked. A PDF needs
a room name. One ticked part is saved as that file alone
(`usb-helper_<room>_<date>_<time>.pdf`, `.txt`, `.json` or `.png`); several
are saved as one zip, `usb-helper_<room>_<date>_<time>.zip` (without the room
when none is entered). The parts:

- `setup.json`: everything the app detected and found, with a `format_version`:
  the app version, the computer (manufacturer, model, processor, platform
  profile), the checked profiles, every controller, hub, port
  and device (name, vendor and product id, USB-C and user-connectable flags),
  your active-cable marks (each as its hubs and tiers, `{"hubs": 2, "tiers": 2}`;
  a file from an older version has one number N per mark, which is read as
  +N hubs), the monitors and their output type, and each
  checked profile's result with every finding, the unknown ones included,
  the database in use (`database`, for example "Database v4 · 2026-11-24
  (abc1234)") and the philosophy with its file and sign-off (`philosophy`).
  From 0.20.1 official builds write this file encrypted, with a readable note at
  the top; File > Load setup and "Compare with a setup file..." read it, and
  older readable files. With it, a ticked Tree or Log is also written as
  `tree.txt` or `log.txt`. A build without the key writes it readable.
- `tree` (inside `setup.json`, owner 2026-12-17): the tree as text, as File > Copy tree as text gives it. With
  "Tree" unticked it is left out; "Tree" alone, without the setup, gives a `tree.txt`.
- `screenshot.png`: the main window as shown.
- `usb-standards.pdf`: the USB standards page. Alone, it is saved as
  `usb-standards_<date>_<time>.pdf`.
- `log` (inside `setup.json`): the log; "Log" alone, without the setup, gives a `log.txt`. The file still loads for Compare.
- `diagnostics.json` (zip only): the raw data of this computer from read-only
  system commands (no administrator rights), in named `sections` (`system`,
  `usb`, `thunderbolt`, `power`, `drivers`, `displays`, `audio_video`, `events`,
  and on a Mac `storage`) under a `schema_version`. A reader ignores sections
  it does not know, so new ones never break an old export. Left out: serial
  numbers, hardware and provisioning ids, the computer's name, and user names
  in folder paths. Device names and the system log's messages are kept, as
  they are what a diagnosis needs. A command that fails is listed with its
  error. It lets the developers check features such as USB4 link speed and
  fault reasons from one export.
- `report.pdf`: the PDF report (see below), only when unlocked (see
  [Unlock](#unlock)) and a room name is entered. If the PDF cannot be made, a zip still holds the other
  files and the log says why.

When they are set, the company name (only when unlocked) and the room head the tree and
File > Copy tree as text ("Company: ...", "Room: ...") and are in `setup.json`. The licensed email is in the PDF
only: exported files, the copied tree and the report leave it out ("left out" in the log).

The export holds device and monitor names and vendor and product ids, but no
serial numbers: the Windows device paths, which can hold them, are replaced by
positions in the tree ("1/1/2"), the Windows container ids are replaced by
numbered ones that still show which devices belong together, and `setup.json`
leaves out the computer's
network name, which is often an asset or service tag. When Windows reports no
manufacturer and model, the window, and so `screenshot.png` and `tree.txt`,
name the computer by its network name instead. The developers can load
`setup.json` in the tests as if the app had detected it, so a reported setup
becomes a test case.

The PDF report ("USB Tree Report") needs Pro, a room name and a read
USB tree; the export page says when the tree is missing ("Wait until the USB tree
is read"). The report covers all controllers, in this order:

- **Summary**: the computer, the checked profiles, the overall result and the
  hub, USB device, tier and display counts; below the hub count, the hubs per bus, for
  example "(2+1): USB 2, USB 3", then "· USB4 routers: 1" when there are any.
- **USB tree**: the tree as in the window, with its status colours.
- **Results**: each checked profile with its result, then each check that is
  not within limits with its measured value, limit, result and the profiles it
  applies to. Limits that are not in the database are listed in grey.
- **Displays**: each monitor, its output type and the USB device it is
  connected to.
- **Findings**: one short line each, grouped as detected facts, verified
  database facts, predicted risks and unknowns. A group with nothing in it is left out.

The top of the first page has the company logo (the light-theme logo when there
is one), or the company name when there is no logo, level with the title "USB Tree Report", then the room when one is
entered, the date and app version, "Licensed to <email>" when set, and the database and philosophy used. The footer of every page has the company name and
the room, "Generated by USB-helper
<version>", "Licensed to <email>" when set, and "Page X of Y".

No profile for your computer yet? Click "Report computer" (under
"Simulate computer", or File > Report computer). In one step it copies this
computer's profile to the clipboard, opens the
project's "Computer profile" form in the browser with the model, platform and
version filled in (#487), and shows the profile in a popup with Copy and Close;
paste it into the form. The profile holds what the app detected: the
manufacturer and model exactly as Windows reports them, the processor, the
matching platform profile, the USB controllers with their root hub ports, and
the number of active external displays. It sets no limits, so it uses the
platform profile's, and the status is `unverified`. It never holds the company
name, room or licensed email. The developers add model-specific limits from
cited sources. In the philosophy wizard, **Send to the project...** next to
Copy (in the review) does the same for a philosophy with the "Philosophy" form.

The menu bar at the top has File (Refresh, Report computer, Export
log, Export, Show log, Copy tree as text, Settings, Exit) and Help (Check for updates, Unlock, About USB-helper). Copy tree as text puts
the tree on the clipboard as plain text, the same text the log gets, for
pasting into an email:

```
Dell Inc. Latitude 7450 (Hubs: 3, devices: 1, deepest tier: 5)
|-- USB-C port 1 [USB-C]
|   `-- [+2 hubs] Dock (USB 2) - within limits
|       `-- Port 1
|           `-- Keyboard (046D:C31C, USB 2) - within limits
`-- Displays
    `-- DELL U2723QE (HDMI)
```

Closing the window (its close button or Alt+F4) asks **Minimize** or **Close**;
tick "Always do this" to keep the answer. Settings, "When closing the window",
holds the same choice (Ask, Close, Minimize). Exit, Quit, an update and a
shutdown never ask. A minimized window stops the camera picture, the microphone
bars and a recording; a timed test goes on.

Each row has its badges in brackets (what a marked cable adds, such as "+2 hubs" or "+1 tier", "USB-C",
"Display"), the result word after " - " and its notes in parentheses.

Press Alt, or Alt with the underlined letter (for example Alt+F for File), to
use the menu from the keyboard. Check for updates runs the update check again
(see [Updates](install.md#updates)) and also says when the running version is up to date or the
check failed; it is greyed out where the app has no update check (outside
Windows). About shows the running version, the database in use ("Database: built
in, <date> (<commit>)" or "Database: updated <date> (<commit>)", see
[Database updates](#database-updates)), the license, the icon's attribution,
a note on known quirks and a link to this repository. One quirk: the tree
shows the names devices give themselves, and many USB 3 hubs call their USB 2
half "USB2.1 Hub". There is no USB 2.1; it is a USB 2.0 hub with extra power
saving.

### Device names

Each hub and device in the tree is named the same way on Windows and macOS:

1. The product name the device reports about itself, when it has one.
2. Otherwise, when the public USB ID list (`usb.ids`, built into the app) has
   both its vendor and its product, by the vendor and product id shown in
   parentheses after the name. The tree shows the vendor's first word and the
   product, for example "Logitech Unifying Receiver"; a product that already
   names its vendor stands alone ("HP4470C"). A hub starts with HUB, then its
   maker and USB version: "HUB Microchip USB 2.0", or "HUB Genesys" when the
   list gives no version. Hover the row for the full name ("Microchip
   Technology USB 2.0 Hub", company ending dropped).
3. Otherwise the name the system gives, or "USB hub" / "Unknown USB device".

A USB controller is named from the public PCI ID list (`pci.ids`, built into
the app) whenever the system gives its PCI vendor and device id: Windows and
Intel Macs do. The same chip then gets the same name on both, for example
"Intel 600 Series Chipset Family USB 3.2 Gen 2x2 (20Gbs)" or "AMD
Raphael/Granite Ridge USB 3.1"; the words every controller has ("xHCI Host
Controller") are left out, while EHCI, OHCI and UHCI stay, as they tell a
chip's companion controllers apart. Hover the row for the full name and the system's
own ("USB xHCI Compliant Host Controller", or "XHC1" on a Mac). Apple silicon
controllers are not PCI devices and keep the name macOS gives.

Names are for reading only: they never change a count, a rating or a colour.
The built-in USB and PCI ID lists (`usb.ids`, `pci.ids`) are refreshed with
`release/hardware-ids.sh`; the README and the About window credit them. USB
controllers keep the system's name for now (#645).

## Custom philosophy

While unlocked, the philosophy menu lists **Custom** last, after the ProAV
guides: your own guide. Its **Wizard...** button opens the philosophy wizard
(below). Picking Custom before you have saved one, or clicking **Edit raw
file...**, opens the Custom editor: the guide as YAML text, in the same
shape as the other guides (see [database.md](database.md#custom-guide)), with
every operating system and chip. It starts with your saved guide, else with a
blank one: every value empty, so everything falls back to USB-Helper's guide
until you fill it in. Leave a value empty to use the value above it, write a
number for a limit, or `none` for no limit. The blank records the unlock email
as a note ("Made by <email>").

- **Download blank YAML...** saves the blank to a file you pick, for example to
  fill in elsewhere or send to someone.
- **Open file...** loads a `.yaml` file into the editor (nothing is saved yet).
- **Save** checks the text as every guide is checked. With problems, they are
  listed with their line (`custom.yaml:12: ...`) and nothing is saved; the
  previous Custom guide stays. Without problems it is saved as `custom.yaml`
  next to the settings file and used at once: the status field says "Judged by
  the Custom philosophy".
- **Close** closes the editor. Custom picked and closed without saving leaves
  the previous philosophy picked.

**Wizard...** on Custom opens the philosophy wizard: on the draft you kept, else
on the dated Custom in use with every answer filled in, as a new version dated
today, else a new philosophy that starts from the USB-IF standard (tiers,
at most 7, the computer's hubs as measured). Numbers have + and - buttons and
sliders; bus, cable type and devices are drop-downs. On
the left it lists the questions by section, each marked current (●), flagged
(⚑), done (✓) or needed (!). Clicking one jumps there. On the right is the
current question, under a bar that counts only the required questions.

1. **Type and name:** custom or manufacturer, and the name in the menu. A
   manufacturer philosophy also needs a short name for its file (lower case
   letters, digits and dashes).
2. **Source:** documents with a link or a PDF, and the words the philosophy is
   built on. Both are required for a manufacturer philosophy, optional for a
   custom one.
3. **What you count:** chain, tiers, room, or a count of your own: the path
   elements it adds up (`root_hub`, `computer_hub`, `hub`, `marked_hub`,
   `cable_length`, `usb4_router`, `device`) and how much each counts, for
   example `marked_hub=2`.
4. **Limits** for each count: recommended and maximum, as whole numbers or
   `none`. A manufacturer philosophy also needs the quote and its source.
5. **The computer's own hubs**, asked only when a count adds them: which values
   to accept, and what to assume when they are unknown. **Active cables**,
   asked only when a count converts a cable's length: the metres per tier on
   USB 2 and USB 3.
6. **Special cases:** the same limit and quote questions for cameras, microphones,
   speakers, both kinds of audio or HID, one bus, or one system or chip.
7. **Cables:** notes per cable type and bus, and approved cable models. They
   are notes only and never change a result.
8. **Needs a newer app:** shown only when the file you opened lists it.
9. **Notes:** free text, kept word for word; a blank line starts a new note.
10. **Sign-off and review:** your name, an optional role, the company and the
    date, today by default. The review shows a summary, the questions still
    flagged, and the file itself with **Copy**. Every problem is listed with a
    link to its question: what the wizard checks, then the same load check the
    app runs on every philosophy.

With no problem left, **Save as Custom** writes `custom-<date>.yaml` next to
the settings file and uses it as Custom at once. `custom.yaml` is never
changed. A second save on the same day replaces that day's version. For a
manufacturer philosophy, **Export...** saves `<short name>-<date>.yaml` where
you pick.

Previous, Next, Flag, Previous flag and Next flag move through the questions.
**Close**, or the window's X, asks whether to keep the answers as a draft.
**Keep the draft** keeps them in `philosophy-draft.json` next to the settings
file; the wizard opens on them next time. **Discard** removes the draft, and so
does a save.

Custom is kept as the picked philosophy through restarts. Locking the app
hides Custom and USB-Helper's guide applies; so it does at start when the app
is locked or `custom.yaml` is missing or invalid (the log says why). The file
is kept, and Custom is back once unlocked.

Custom in the v4 format (#401) is a file `custom-<YYYY-MM-DD>.yaml` next to
`settings.json`, written like the database's philosophies: dated and signed off
on that date (#389, #396). With several, the newest is used and the log names
it and the older ones, for example "Custom: using custom-2026-12-05.yaml (signed
off 2026-12-05 by …); 1 older version kept: custom-2026-12-01.yaml". A v4 file
is used in place of `custom.yaml`, which is kept as it is and never changed;
until there is a v4 file, or when the newest has a problem (the log says which),
`custom.yaml` is judged as before. The philosophy wizard writes these files.
"Edit raw file..." still opens the text editor on `custom.yaml`; saving it
there while a dated file is in use keeps the dated file in use, and the log
says so ("Custom stays custom-2026-12-05.yaml: …").

**Converting an old Custom (#432).** At the first start with an old
`custom.yaml` as Custom and no dated file, a bar offers once to convert it.
**Convert...** opens the wizard filled in from the old file. Each question it
answers is marked "from your old Custom" in the list, and the others are
marked "new". What has no exact match now is never guessed: the question shows
a note with the old value and why, and the answer is left to you. That covers
the old `hubs` count and its limits (the closest is `room`), limits per bus,
`mst` (now read from the computer files), the note for an exceeded limit, the
link, and every value that was empty, including a missing camera and audio
limit (each used USB-Helper's value then). Limits for one system or chip become
special cases; one that was looser than the limit above it, or `none`, gets a
note too: it used to replace that limit, and now the strictest limit that
applies wins.
**Not now** closes the bar; it does not come back. Either way `custom.yaml`
is kept unchanged, and Custom is judged as before until the conversion is
saved.

## Guide details and sources

A philosophy's details sit behind the ⓘ after its name and ProAV mark, in the USB
philosophy menu and after "Judged by …" over the results (#397). Its hover
gives the menu line (what it counts and its limits), who signed it off and
when, with its file (#389), and its source. A click opens a panel with
everything: what each count adds up, in words; every limit with its quote and
source; the special cases (cameras, per bus, per operating system); the cable
notes and models; and the sources. The ProAV mark has a one-line hover only.

Under "Sources" in that panel are every PDF and web link of the guide's
sources, each by its name (#333). A PDF has a small PDF mark and opens in the
app's own viewer, at the quoted page when the guide gives one; a link opens in
the browser. A PDF is downloaded only when you click it, into `sources-cache/`
next to `settings.json`, and checked: it must be a PDF, and its size and
fingerprint must match the guide's. When the download fails or gives no PDF,
the address opens in the browser and the app says why. When the fingerprint
differs, the viewer says "This source has changed since the guide was written".
A PDF without a public download (for example behind a login) asks for a copy
you have, checks it against the fingerprint, and keeps it. The viewer scrolls,
zooms, shows the page number and saves a copy; when it cannot start, the
system's PDF app opens the file.

## Testing several ports

To test a setup on more than one of the computer's ports, unplug it and plug it
into another port (#342). When the same hubs and devices, by vendor and product
id, come back behind another of the computer's own ports, the app sees a move,
not a disconnect, also when the unplug and the plug-in arrive as two changes:
the tree follows the setup, nothing turns orange for "reconnected", and the
status field says, for example, "The setup moved from Port 1 (USB-C, USB 3) to
Port 2 (USB 2)." What did not come back is listed as missing, and stops being listed as soon as it
shows up where the setup is now, one for each of identical devices. Two of
the computer's ports with the same name are told apart by their hub, for
example "Port 1 on Root hub 2". On Windows the USB 2 and USB 3 halves of one
connector count as one port, named after the USB 3 half, from the first time
they are seen together: when the devices on them have the same physical
location (the connector's ACPI `_PLD`, which a USB-C port shares even when its
halves are on two controllers), or when the hub reports them as companions.
Until then, an empty USB-C port whose halves are on two controllers shows as
two ports. On a Mac, the USB 2 and USB 3 root ports of one dual-role (USB-C)
controller are one connector from the start (#358). A connector with both halves
on USB-C is named "USB-C port 1", "USB-C port 2" and so on. A move takes both
halves along, also when the USB 2 hubs arrive in one change and the USB 3 hubs
in the next. Plugging the whole setup back into the port it left is a replug,
not a reconnect: the status says "The setup was plugged back into USB-C port
1." A single device that drops and comes back while the rest of the port stays
connected is still marked "reconnected".

Each port tried keeps its last result. Only ports that had the same devices
are compared, so a device that was not plugged in on one port is not a
difference, and each difference is logged once. How the ports differ is listed with the
findings, in the log and in the PDF report: a device that has an error on one
port only, that runs on USB 2 on one ("On Port 2 the Camera runs on
USB 2 (USB 3 on Port 1).") or a setup within the limits on one port and over
one on another. The exported log ends with, and the PDF report has, "Ports
tested": "Tested on 2 of 3 ports: Port 1 within limits, Port 2 above recommendation
(Camera on USB 2). Port 3 not tested." The number of ports comes from the checked
computer's file, one per USB entry under `ports` (the ASUS ROG Strix G713RW: 3). When the
system shows more ports than the file has entries, one entry stands for several
ports (the MacBook Pro has one `thunderbolt4` entry for three), so the ports
seen this session count instead, as they do without a file. A port with a
built-in device on it (the webcam, a fingerprint reader, Bluetooth) is not one
of the computer's ports: Windows says so with the device's container or its
`_PLD` "user visible" bit, which USB-helper uses when the port itself does not
say (#399). When the system does not say which ports are the user's (Intel Macs,
and some Windows computers such as the owner's HP EliteBook), an empty port
cannot be told from a built-in one, so only the ports tried and the ports the
system says are the user's count, and there is no total: "Tested on 1 port:
USB-C port 1 unknown. The system does not say how many ports this computer
has." The two halves of a connector are "USB-C port
N" when the system says it is USB-C, or, when it does not, when its `_PLD`
shape is oval (#399). On Apple silicon each USB controller drives the Mac's own USB-C
receptacles, so its root ports are the Mac's own (#359). Nothing is
saved; "Refresh and clear log" starts over.

## Tests window

The **Tests** button is hidden for now (#730): the window below is built but
not reachable until the button comes back.

When it is shown, the **Tests** button in the top bar opens the Tests window (#715), about the
size of the app. It is the same on Windows and macOS. It is not modal: the app
stays in use, and the tests keep running when the window is closed; the
button then reads "Tests · Running 0:42".

On the left, every test has a tick and starts ticked; untick what you do not
want, then press **Start**. **Stop** ends the run and keeps the results until
the next Start. The ticks cannot change while a test runs. Tests that are
planned but not built yet (system log events, the AV test) are listed under
**Coming**: they cannot be ticked and never show a result.

On the right, the live results are on top and the live log is below.

- **Speed** watches the traffic of every drive and network adapter that
  reports counters, about once a second, and only while the test runs. The
  numbers come from the system's own counters; USB-helper never reads from or
  writes to a drive itself: copy a file to see it move. Rates need two
  readings, so for about two seconds it says "Measuring"; stopped
  before then, it says no speed was measured. Each device gets a
  chart of the last 60 seconds: read in blue, write in orange, and the link's
  signalling rate as a dashed line (the raw rate of the link, not usable
  speed). Beside it are the newest read and write rates and the link. A hub
  or dock gets the sum of the drives and adapters below it, both halves of a
  USB 3 hub together; other traffic through it is not counted. Devices with
  no traffic counters found, such as a mouse, a headset or a camera, are
  listed under "Not measured", never shown as 0. On a system with no counters at all, Speed
  says so.
- **Reconnects** counts, per device, how often it was plugged in, unplugged or
  reconnected during the run. Unplugging a dock counts every device on it,
  and the two halves of a USB 3 hub count as one, as in the tree. Where USB
  changes cannot be followed, it says so instead of "nothing plugged".
- **Live log**: what the tests see, newest at the bottom, with the time:
  the start and stop, each device whose counters were found, every second a
  device moves data ("Samsung T7: read 412 MB/s, write 0 B/s"), and every
  plug, unplug and reconnect. It keeps the last 1000 lines.

The results are facts only: no test changes a count, a tier or a rating.

## Aliveness strip

The strip at the bottom of the main window, just above the footer, shows that
USB-helper is watching (#470). On the left it says "Watching", or "Not answering" when USB
changes cannot be followed. In the middle a live line scrolls from right to
left over the last 30 seconds, newest on the right, over a thin grey centre
line with a small tick every 5 seconds that scrolls with it. The line keeps
moving while the app is busy or not in front. On the right is the time of the last log line, for example "last event
09:30:05". The strip only shows; it is not clickable.

The line's height and colour follow the app's result. Above the centre line is
the result of the checks; below it, a problem the app measured:

| Line | When |
|---|---|
| Green, high above the centre line | Within limits, or not enough evidence |
| Orange, just above the centre line | Above a recommendation |
| Green, on the centre line | Nothing plugged into the computer's own ports (built-in ports, such as a webcam's, do not count) |
| Red, below the centre line | A device reconnected this session, a limit is exceeded or a fault is observed |
| No line | USB changes cannot be followed: live updates are off, or reading the USB tree fails |

The result decides: while it is red, unplugging everything does not bring the
line back up; Refresh, which clears the reconnected devices, does. A change of
level glides over about half a second.

There is no heartbeat: only events move the line.

- A device plugged in makes a bump up; a device unplugged, a dip down.
- A device that dropped and came back makes small ripples.
- Every other log line makes a small tick.
- What you do is a thin vertical line with a label beside it, and the same
  text as a log line (#714). Like any log line it makes a small tick; it does
  not restart the line. It covers every
  popup opening and closing, by its title ("Opened Settings", "Closed
  Settings"), each setting you change ("Setting changed: Offer beta
  versions, on"), unlock and removing the code (never the code itself),
  starting and stopping the tests ("Tests started: Speed, Reconnects",
  "Tests stopped after 1:05"), saving the log and copying the tree. Refresh
  and picking a philosophy keep their own labels; a philosophy switch also
  restarts the line from the centre.

When USB changes cannot be followed, the line stops and scrolls away; when they
can again, a new line starts at the right edge. The log says "USB changes
cannot be read" and "USB changes can be read again". While the window is
minimized the strip does not redraw.

## Sessions

A session lasts from the start of USB-helper, or from "New session", until it
closes. Its log, its disconnected and reconnected devices and its findings are
kept in memory only. The log's first line, and the exported log's header, name
the instance: "USB-helper 0.11.0 started 2026-11-22 09:30", or after a new
session "New session 2026-11-22 21:30 (USB-helper 0.11.0)".

An app left open through sleep or for days would otherwise keep an old session
(#341). So when the computer slept (the clock jumped more than 5 minutes
between two checks, made every 30 seconds), or when the window is activated on
a later day than the session started, USB-helper asks once: "The computer
slept. Start a new session?" or "USB-helper has been open since Sunday 22
November. Start a new session?"

- "New session" clears the log, the disconnected and reconnected devices and
  the findings, and reads the USB tree again, as "Refresh and clear log" does.
  "Save the log first" opens Save log before; when that is cancelled or fails,
  the session is kept and nothing is cleared. Cable marks and settings stay.
- "Keep this session" clears nothing; the log says "Kept the session after
  sleep (12 h)". It is not asked again until the next sleep, or the next day.

When a newer version has been installed while this window stayed open, it
asks instead, for example "USB-helper 0.12.0 is installed; this window is
0.11.0. Restart now?": "Restart" starts the installed version and closes this
one, "Later" keeps this window.

## Unlock

Pro adds Export (PDF report, text, setup file and screenshots), company branding,
the Custom guide and beta updates. It is free for now. It is unlocked in
Settings, under License and Pro features ([how Pro works](pro.md)). Until then Export in the side menu is
muted and says **Pro**; clicking it opens a popup with **Get Pro** and
**Close**. Right after Pro is unlocked, a popup says what it opened.

- **Store version:** **Get USB-Helper Pro** opens a popup with the steps;
  **Get Pro** there opens Microsoft's own purchase window.
- **Other versions:** **Sign in with GitHub**. A popup shows the steps and a one-time code; **Get
  Pro** copies the code and opens github.com/login/device, where you paste it and
  approve USB-Helper. If the code expires or something fails, the popup says why
  and offers a new code. Pro then unlocks and keeps working offline. It does not switch on beta updates; tick **Offer beta versions** for
  that. The [privacy policy](../PRIVACY.md) says what is saved and how to have
  it removed.

Pro may cost money later. If USB-Helper gets its own store, we plan to move existing Pro there and will do our best, but can't guarantee it.

A key (unlock code) from the project owner, each for one email address, also
gives Pro, and puts the email on the PDF report. The Store version takes no new
keys.

Choose Help > Unlock Pro with key..., enter the email and the key and click
"Unlock". A key for another email is refused ("This code does
not match this email"). Once unlocked, the
status line at the bottom of the window shows "Unlocked to <email>"; click it
to open the popup again, where "Remove code" locks the app again (not in a
free-unlock build, below). The email and code are kept in the settings file
(see below) and checked at every start. A beta can also be unlocked for
everyone (never a stable release); the status line of that beta then shows
"Unlocked (free beta)". A build without the unlock secrets (for example one
built from source) refuses hand-made codes; **Sign in with GitHub** works there
too.

## USB standards

The USB standards page in the left menu is a reference: old and new USB names,
cable lengths, USB-C and USB-A plugs with their pins, DisplayPort Alt Mode,
DisplayLink, USB4 routers compared with a regular hub and dock, and how cables
are built, the e-marker, USB audio, USB power standards, why some products charge only from USB-A, and
adding power in the middle. Each card links its source.

**Go to section** stays at the top, names the section you are reading and opens
every section in one popup; each card's small headline says where you are.
The **Search** field beside it takes words with **and** (also without it) and **or**, and lists the
places where the words stand closest together first. The text can be selected and
copied. A click on a picture or a diagram shows its card large over the window,
and a click or Esc closes it. **USB standards (PDF)** on the Export page saves the
whole page, with its drawings, tables and source links.

The page's text, tables, sources and pictures are one file and a picture folder,
[standards/](https://github.com/klangche/USB-helper/tree/database/standards) on the
database branch. A change there is built into the next version, and installed apps
download it at start, on Refresh and on Help > Check for updates, and show it at
once (not when **Download database updates** is off). Without a network, or when
the newer file cannot be read, the page in use stays.

## Settings

File > Settings opens the settings. Each change is saved at once. Under Tools, at
the bottom, **Welcome guide** is the first button. It opens the welcome popup
again: Personal troubleshooting (this computer only), Pro AV (Windows Intel and
AMD, Mac M-series) or Mixed Personal & Pro AV (this computer, those and
Mac Intel; ARM and Linux stay unticked). A card replaces what
is ticked; closing the popup keeps it. The card that matches the ticks has a
blue outline. After a card is picked, the app
goes to Setup and the status panel bounces. The other settings:

- **Test a philosophy file...** (#376) reads a philosophy file, for example one
  a manufacturer wrote, exactly as the database reads its philosophies. It says
  the file loads, with its name and sign-off, or lists every problem with its
  line. Name the file `<name>-<YYYY-MM-DD>.yaml`, with the date of its sign-off.
  For manufacturers, [philosophy-guide.md](philosophy-guide.md) explains what
  goes in the file.

- **Check for updates at start** (on by default; also when a window inside the app closes after 30 minutes without a check): off, the app does not ask
  GitHub after it starts or on Refresh; Help > Check for updates still works.
  A Refresh within 15 minutes of the last check does not ask for a new app
  version again.
- **Download database updates** (on by default): off, the app does not ask
  GitHub for newer database files or a newer USB standards page and keeps what it has; see
  [Database updates](#database-updates).
- **Offer beta versions** (on by default, only when unlocked): off, only
  stable releases are offered, and a newer beta alone counts as up to date.
  While locked the box is greyed out and unticked and only stable releases are
  offered. The
  choice made while unlocked is kept and comes back on unlock. A beta that is
  not unlocked says in Help > Check for updates that new betas need Pro,
  instead of that it is up to date.
- There is no database format setting (#389): the app always uses the
  newest format that loads. The window's bottom right shows the database in
  use, for example "Database v4 · 2026-11-24 (abc1234)"; hover it for where it
  came from, the commit and the other formats built in.
- **Remember the checked profiles between starts** (off by default): on, the
  chips ticked and the philosophy picked in the philosophy menu are ticked and picked again
  at the next start, instead of the default systems (Windows Intel, Windows AMD,
  Mac M-series and the detected one) and USB-Helper's guide. Computers are never
  checked at start. If no chip was ticked, the start is as without the
  setting.
  Turning it off forgets them.
- **Company name** and **Company logo** (only when unlocked): shown in the top
  bar and on the PDF report; the name is also in the exports. While locked
  they are greyed out (get Pro just above, under License and Pro features), and
  what was set before is kept. The name is saved when you leave the box.
  "Choose image..." takes an SVG, PNG or WebP image; transparency is kept, and
  an SVG stays vector on the PDF. The crop tool then opens with a fixed frame,
  3 times wider than high: drag the image to move it, zoom with the "Zoom"
  slider or the mouse wheel, or click "Fit whole image". Only what is inside
  the frame is kept; parts of the frame outside the image stay transparent.
  "Save" keeps the crop, "Cancel" keeps the previous logo. "Adjust crop..."
  opens the crop tool again for the same image, and "Remove" removes the logo.
  Where an image fits (the top bar, the PDF header) an uploaded logo is always
  shown, even when it is hard to see on the theme; the company name takes its
  place only when there is no logo. The name is for text: the logs, the text
  export and the footer of the PDF.
- **The logo on both themes (#340, #399).** The app follows the system's
  light or dark theme. Under the logo, Settings shows it on a "Light background"
  and a "Dark background" side by side, each as that theme shows it. Each has
  "Invert for dark mode" (or light), which shows an inverted copy (colours
  inverted, transparency kept) that "Keep" saves for that theme and "Cancel"
  drops; closing Settings while the copy shows keeps it too (#360). "Upload a
  logo for the dark theme" (or light) uses the same file picker and crop tool.
  Both inverted copies can be kept, one per theme, and each can be removed
  again with "Remove", which goes back to the uploaded logo on that background.
  When the logo's contrast with the top bar is below 3:1 on a theme (for
  example a black logo on the dark theme), that preview also says "This logo
  is hard to see on the dark theme" (or light). The logo is never put on
  another background plate. On each theme the top bar shows that theme's own
  logo, else the uploaded logo; a theme change while the app runs updates it at
  once. The PDF has a white page, so it
  uses the light theme's choice. A new, recropped or removed logo also removes
  the theme logos made from the old one.

## Database updates

The hardware database is built into the app, and newer files reach a running
copy without a new app version (#290). Each start, in the background and next
to the update check, and again on Refresh and on Help > Check for updates, the
app asks GitHub for the newest change on the `database` branch. Only when that
change differs from the last one it checked does it look at the files of its
database format and at the USB standards page. When their newest change is newer than
the database in use, the app downloads the files, loads and checks them as at
every start, stores them in the `database-cache` folder next to
`settings.json`, and uses them at once: the menus fill in again with the same
ticks and the same philosophy. Custom is checked again against the new files and
falls back to USB-Helper's guide when it no longer fits, as at start.

GitHub allows 60 requests an hour from one internet address, shared by everyone
behind it. When they are used up, the app says that there were too many checks
from this network and when to try again.

At the next start the app uses the newer of its built-in database and the
stored one. A stored database that no longer loads (for example after an app
update that reads another format) is ignored, and the log says why. When there
is no network, GitHub does not answer in time or limits the requests, or a file
does not load, the database in use stays, the log gets one line, and nothing
pops up. The setting **Download database updates** turns this off.

The settings are stored in `%APPDATA%\USB-helper\settings.json` (the user's
roaming app data folder), the same for every copy of the app, so they survive
updates and moving the app's folder. With a roaming Windows profile they
also follow the user to other computers, remembered profiles included.
The logo is kept in the `branding` folder next to that file: the original
image, the crop and the cropped images; a theme's own logo is kept the same way
in `branding-light` or `branding-dark`. Without the file the defaults apply. A
file that cannot be read is named in the log with the reason, and the
defaults apply; it is only replaced when a setting is changed.
