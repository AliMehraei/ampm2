# Changelog

All notable changes to ampm2 are recorded here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and versions follow [Semantic Versioning](https://semver.org/).

## [Unreleased]

## [1.10.4] - 2026-12-25

### Changed
- **The `+N` chip is now a dropdown.** Click it to see every address of the app (the one on the row included); each entry opens in the browser.

## [1.10.3] - 2026-12-25

### Fixed
- **An app behind many names no longer overflows its row.** When a web server (Herd, Valet) serves one app under many hostnames, the row showed a chip for each and ran over the CPU, RAM and uptime columns. It now shows the port, one address (the shortest, not `www.`), and a `+N` chip whose tooltip lists the others. The name cell is also clipped, so a row can never draw over its neighbours.

## [1.10.2] - 2026-12-25

### Added
- **Proxied addresses next to the ports.** When a local web server forwards an address to an app's port (for example Apache `ServerName salestoolui-m.localhost` with `ProxyPass / http://127.0.0.1:5183/`), that address now shows as a blue chip next to the app's port chip, and clicking it opens it in the browser. ampm2 reads the config files of Apache (WAMP, XAMPP, Laragon, Homebrew, macOS), nginx (Herd, Valet, Laragon, Homebrew) and Caddy; it only reads them, and only forwarding to this computer counts.

## [1.10.1] - 2026-12-25

### Added
- **Click a port to open it.** Each port on an app row is now its own chip; clicking `:5175` opens `http://localhost:5175` in your browser.
- **Ports total in the top bar.** A new `PORTS` figure next to CPU and RAM counts the distinct ports that online apps listen on; hover it for the list.

## [1.10.0] - 2026-12-25

### Added
- **Ports of running apps.** When an app listens on a TCP port (for example `npm run dev` on `:5175` or `php artisan serve` on `:8000`), the port now shows as a green chip next to its name in the list and as "listening on" in its detail panel. The ports of the whole process tree are shown, so a dev server started through `cmd` or `bash` is found too. Hover the chip for `localhost:port`. Windows and macOS.

## [1.9.14] - 2026-12-21

### Fixed
- **macOS: ampm2 quit right after it opened (1.9.12 and 1.9.13).** Removing the menu bar icon tooltip left it empty in a way macOS does not accept, and ampm2 stopped during startup. The tooltip is now an empty text, so there is still no tooltip and ampm2 opens normally.

## [1.9.13] - 2026-12-21

### Fixed
- **macOS: ampm2 quit on launch on some Macs after the last updates.** The likely cause is the window redraw added in 1.9.10, which resized the window by a pixel; it is removed. If ampm2 still quits, send the crash report (Report… in the dialog).
- **macOS: no more empty window left on top of other apps.** The yellow minimize button now minimizes to the Dock again, because hiding a minimized window could leave an empty window on screen. "Minimizing hides ampm2 to the menu bar" is now off by default and can be switched on in Settings. The red close button still hides to the menu bar.

## [1.9.12] - 2026-12-18

### Fixed
- **macOS: no more tooltip stuck on the screen.** The menu bar icon no longer has a tooltip, because macOS could leave it floating over other apps. The icon menu still lists your running processes.

## [1.9.11] - 2026-12-18

### Fixed
- **macOS: the menu bar icon tooltip no longer stays on the screen.** The tooltip ("ampm2 · 10 online · 19 stopped") could stay floating over other apps. ampm2 now rewrites it only when the text changes.

## [1.9.10] - 2026-12-18

### Fixed
- **macOS: the window no longer comes back empty after you minimize it.** With "Minimizing hides ampm2 to the menu bar" on, restoring the window could show an empty grey frame. ampm2 now waits for the minimize animation to finish before it hides, and redraws the window every time it is shown again.

## [1.9.9] - 2026-12-16

### Fixed
- **macOS: a right-click menu no longer stays on the screen.** If you switched to another app (Cmd+Tab, a click elsewhere) while a row or category menu was open, the menu could stay floating over that app. ampm2 now closes its open menu when it goes to the background or hides to the menu bar. The process row menu is built the same way as the Saved row and category menus.

## [1.9.8] - 2026-12-16

### Changed
- **macOS: a short row menu.** Right-click on a process shows Start, Stop, Restart and Logs, like the tray menu. Reload and Delete stay in the row buttons and the details pane.
- **macOS: the category menu is shorter.** Right-click on a category heading shows Start all and Stop all, without **Pause** and **Resume**, which did the same as them. (Windows keeps all four.)

## [1.9.7] - 2026-12-16

### Changed
- **macOS: a shorter row menu.** Right-click on a process shows only **Start** or **Stop** (whichever applies, like the row button) instead of both with one greyed out, and **Reload (zero-downtime)** only for cluster apps, where it differs from Restart.

## [1.9.6] - 2026-12-16

### Fixed
- **Memory no longer grows while the window is hidden**, in both apps. With the Logs tab open and the window closed to the menu bar or tray, or minimized, ampm2 kept every new log line of the selected app until the window came back: after hours with a busy app that could be gigabytes. It now keeps only the newest output, and marks the place in the log view where older output was skipped. Very long log lines are limited too, also while the view is open or paused.

## [1.9.5] - 2026-12-08

### Added
- **Start, stop, pause or resume a whole category**, in both apps: right-click a category heading in the Saved list or on the Processes page. The four act on every app of the category, also the ones the search or filter hides. pm2 has no pause of its own, so **Pause** stops the apps (pm2 keeps them) and **Resume** starts them, like **Stop all** and **Start all**. In the Saved list, Start all also starts the apps that are not in pm2 yet. Stop all and Pause ask first when *Confirm delete / stop all / flush* is on.

### Fixed
- **macOS: a new category is listed at the first right-click.** After a category was created, the Category menu of another app could still show the old list until it was opened a few more times. The row menu is now built anew at every right-click.

## [1.9.4] - 2026-12-03

### Added
- **Categories on the Processes page**, in both apps. Once some app has a category, the **Categories** button next to the status filters groups the processes under the Saved list's headings (same colours, counts and "running" figure; A–Z, *No category* last; the sort applies inside each group). Click a heading to collapse it: the Processes page remembers its own collapsed groups, apart from the Saved list. Turn the button off for the plain list; the choice is remembered. Search also matches the category.

### Changed
- **A cleaner summary in the header**, in both apps: the online / stopped / errored counts, CPU and RAM now sit in one rounded bar. Each status has its own tint and fades when its count is 0.

## [1.9.3] - 2026-12-03

### Added
- **Windows: your processes in the tray menu**, as in the macOS menu bar: each with its status, running ones first; point at one for Restart, Stop or Start, and Logs (opens the window on its logs). With more than 15, the last item opens the window.

## [1.9.2] - 2026-12-03

### Fixed
- **macOS:** the details pane could not be resized. Drag the gap between the list and the details pane, as on Windows (320–900 px, never more than the window leaves for the list); ampm2 remembers the width. When the list gets narrow, its row buttons and ID, then Uptime and Restarts, step aside (the right-click menu and the details pane still have them), the search box shrinks, and Start all / Restart all / Stop all move under the tabs.

## [1.9.1] - 2026-12-03

### Added
- **More in the Category menu** of a saved app (right-click ▸ **Category**, and the Category button on Windows): besides picking a category and **New category…**, it now has **Rename '…'…**, **Remove from '…'** (this app, or the selected apps) and **Delete category '…'** (every app in it moves to No category; the apps stay in the Saved list). The current category is checked.

### Fixed
- **Windows:** right-click ▸ **Category** on a saved app did not open its submenu. Menus with submenus now open them, with an arrow on the item.

## [1.9.0] - 2026-12-03

### Added
- **Categories in the Saved list**, in both apps. Put saved apps under headings such as Backend or Tools: right-click ▸ **Category**, or the **Category** button (Windows) or box (macOS) in the details pane; on Windows, **Category…** in the selection bar sets it for several apps at once. Each category is a collapsible group (A–Z, *No category* last) with a count; ampm2 remembers which groups are collapsed. Right-click a heading to rename (or merge) or remove a category. Each category gets its own colour (a square on its heading and a thin bar beside its apps), and a heading shows how many of its apps are running. Search also matches the category. Categories are kept in `categories.json` next to the Saved list, so exports stay plain ecosystem files.
- **Clear logs** in the Logs tab, in both apps. The trash button offers **Clear view** (the screen only) and **Clear log files…** (pm2 flush for that process, after a confirmation).
- **macOS: your processes in the menu bar menu**, with their status, running ones first. Each one has Restart, Stop or Start, and Logs.
- **macOS: Open ampm2 at login** in Settings. ampm2 then starts in the menu bar when you log in, without opening its window.
- **macOS: one-command install and update.** In Terminal: `curl -fsSL https://raw.githubusercontent.com/AliMehraei/ampm2/main/install-mac.sh | bash`. It picks the Apple Silicon or Intel build, verifies it against `SHA256SUMS.txt`, installs it into Applications and opens it, with no zip, no dragging and no "Apple could not verify…" prompt. `--uninstall` removes it.

## [1.8.1] - 2026-10-08

### Added
- **Clear buttons in text boxes**, in both apps. Every search box (Processes, Saved list, Help) and the single-line fields of New process show an **×** at their right end while they hold text; it clears the box and keeps the cursor there. The multi-line environment box and read-only fields have none.
- **Esc** now clears the Processes and Saved list search boxes on macOS too, as it already did on Windows.

### Fixed
- **macOS:** ampm2 could close when a search or filter hid the selected process. The details pane's CPU and memory charts were drawn with no data, which Avalonia does not survive; they now fall back to an empty chart.

## [1.8.0] - 2026-10-06

### Added
- **Saved list sorted by last run**, in both apps. ampm2 now remembers when each app was last seen running, and by default the Saved list shows apps running now first, then the most recently run, newest first. After a restart, the apps you ran last are at the top. Each row shows *running now*, *last run today 14:02* / *yesterday* / a date, or *not run yet* (hover for the date it was saved). A **Sort: Last run / A–Z** switch sits next to the list's buttons, and ampm2 remembers the choice.
- The run times are kept in `run-history.json` next to the Saved list, not in it, so exports stay plain ecosystem files. Only what ampm2 sees is recorded, so it fills in from this version on.

## [1.7.0] - 2026-10-05

### Added
- **Search and filters in the Saved list**, in both apps: a search box (name, script, working folder and arguments) and **All / In pm2 / Not in pm2** with counts, the same as in the Processes view. On Windows, Ctrl+F jumps to the Saved list's search box while that view is open, and Esc clears it. A filtered-out app is no longer selected, so bulk actions only touch what you can see; Start missing and Export all still act on the whole list.

## [1.6.1] - 2026-09-28

### Changed
- **Minimize to tray** (Windows) and **minimize to the menu bar** (macOS) are now on by default. Existing installations get the new default once, on the first start after updating; if you turn it off afterwards, it stays off.

## [1.6.0] - 2026-09-28

### Added
- **Minimize to tray** (Windows): Settings ▸ *Minimize button hides to the tray*. Minimizing removes ampm2 from the taskbar and keeps only the tray icon; clicking the tray icon brings the window back as it was, maximized or not. Off by default.
- **Minimize to the menu bar** (macOS): Settings ▸ *Minimizing hides ampm2 to the menu bar*, instead of sending the window to the Dock. Off by default.

## [1.5.0] - 2026-09-28

### Added
- **Update banner**, in both apps. When a newer release is out, a banner in the logo's colours appears at the top of the window with **What's new** and **Install and restart**, and shows the download progress while it installs. Close it to hide it until the next version.
- ampm2 checks for updates in the background, about 8 seconds after it starts and then every 12 hours. A failed background check stays silent.
- Settings ▸ **Check for updates and show a banner when one is out**, on by default. About can still check on demand.

## [1.4.0] - 2026-09-25

### Added
- **Updates in About**, in both apps. Opening About checks GitHub for a newer release; **Install … and restart** downloads it, checks it against the release's SHA256 checksums, installs it and reopens ampm2. Your pm2 processes keep running.
  - Windows: the new installer runs silently and reopens ampm2 when it is done. It asks for administrator permission first, unless ampm2 already runs as administrator.
  - macOS: the new ampm2.app is unpacked next to the current one and swapped in once ampm2 has closed.
  - A download that does not match its checksum, or a release without checksums, is refused.

### Changed
- The Windows installer, when run silently, no longer installs missing prerequisites, since its prerequisites page was never shown. `/RELAUNCH` makes it reopen ampm2 when it is done.

## [1.3.0] - 2026-09-25

### Added
- **Start all, Restart all and Stop all** as labelled buttons above the process list, next to Refresh, in both apps. Start all starts every stopped or errored process, and Stop all only touches running ones. Restart all and Stop all still ask first.
- A global error handler in the macOS app. An unexpected error now shows a message and is written to `~/Library/Application Support/ampm2/errors.log`, instead of closing the app.

### Changed
- **A visual refresh of both apps:**
  - A gradient primary button in the logo's colours, and quieter secondary buttons.
  - Header stat tiles, and status dots with a soft halo.
  - CPU and memory bars in every row.
  - A quick-facts row in the details pane (uptime, restarts, PID, mode), with process settings grouped into Process, Lifecycle, and Logs and versions.
  - Friendlier empty and status screens on macOS.
- On macOS, the header now runs under the title bar, next to the window buttons, like native Mac apps. Drag the header to move the window, or double-click it to zoom.
- The Start and Stop buttons are now one button that switches between the two, in the rows and in the details pane.

### Fixed
- **macOS:** clicking Stop could close the app. The Stop button disappeared from under the pointer while its tooltip was open, and a new Start button replaced it; the button now stays in place and only changes its icon and label, and tooltips close on click. A saved app's Start button likewise stays in place and is disabled while the app runs.
- **macOS:** background refreshes can no longer close the app when an unexpected error happens.

## [1.2.0] - 2026-09-25

### Added
- **Built-in help guide** in both apps: 16 topics on Windows and 15 on macOS, from getting started to troubleshooting, with search. Open it with F1 (Windows), ⌘? or F1 (macOS), the **?** button in the header, the ⋯ menu, the tray or menu bar icon, or ampm2 ▸ ampm2 Help on macOS.
- **Learn more links** that open the matching help topic: on the "pm2 runs as administrator" screen, the stray-daemon banner, the "daemon not running" screen and the empty Saved list.
- **docs/HELP.md**, the same guide for reading on GitHub, generated from the in-app content with `ampm2 --export-help` (macOS app).
- This changelog.

### Changed
- The version is 1.2.0 in both apps.

## [1.1.0] - 2026-09-25

### Added
- **macOS app** (Avalonia), for Apple Silicon and Intel, macOS 14 or newer. It has the same features as the Windows app, lives in the menu bar and the Dock, and adds ampm2 ▸ About ampm2 and Settings… to the app menu. It needs no .NET install, and it reads your login shell's PATH, so it finds node and pm2 installed with Homebrew, nvm, volta or n.
- **Shared core** used by both apps: pm2's protocol over Windows named pipes and Unix sockets, process-tree CPU and memory measured through native Windows calls or `ps`, the Saved list, and a self-test (`--selftest`).
- **Saved list**: ampm2's own copy of the process list.
  - Keeps itself in sync with pm2, and never drops apps pm2 has forgotten.
  - Starts missing apps, individually or all at once.
  - Imports ecosystem `.json` / `.config.js` files and pm2's `dump.pm2`, and exports `ecosystem.json`.
  - Lets you edit each app's definition.
  - After a reboot, the "daemon not running" screen offers **Start from Saved list**.
- **About section** in both apps: author, email, website, GitHub page, version, platform, runtime and license, plus **Copy details** for bug reports.
- **Windows installer**:
  - A license agreement page.
  - A Prerequisites page that offers to install the .NET 10 Desktop Runtime, Node.js and pm2.
  - Optional desktop shortcut and start at sign-in.
  - An uninstaller that also removes the no-prompt elevated-launch task.
- **macOS builds** from Windows (`build-mac.ps1`, ad-hoc signed zips) and on a Mac (`build-mac.sh`, a `.dmg`, optional Developer ID signing).
- **License**: PolyForm Noncommercial 1.0.0 with an additional permission for education. It is free for non-commercial use, and free for schools, universities, educational institutes and individual learners worldwide. Commercial use needs a license.
- **README** with screenshots, generated from demo services by `tools/screenshots.ps1`.
- Accessible names for icon-only buttons, for screen readers and VoiceOver.

### Changed
- An existing no-prompt elevated-launch task is used only if it launches the same copy of ampm2. The installer re-points a task left by the portable build.
- The version is 1.1.0 in both apps.

### Fixed
- Apps started through ampm2 no longer receive extra `FORCE_COLOR` and `NO_COLOR` environment variables.
- Saved definitions keep only an app's own environment variables. System, shell and terminal variables are dropped, including tokens exported in the terminal that started pm2.
- In the macOS app, process details no longer show through the Saved list view, and the view switcher works from the keyboard.

## [1.0.0] - 2026-09-25

First version, for Windows only. It was not published on GitHub.

### Added
- **Process list**: live status, CPU and memory for each app's whole process tree, uptime, restarts, and cluster and namespace badges, with search, filters and sorting.
- **Actions**: start, stop, restart, reload, delete and reset counters, from row buttons, the right-click menu, the details pane, or for several selected rows at once. Also restart all, stop all, save, resurrect, flush logs and kill the daemon.
- **Details pane**: CPU and memory sparklines and every process setting, plus live logs with history, stream filters, pause and copy.
- **New process** window for scripts and programs, npm scripts (run through Node.js, so they work on Windows) and ecosystem files. It covers environment variables, cluster instances, memory limit, restart delay, watch and timestamps.
- **pm2 running as administrator**: detects the elevated daemon and relaunches ampm2 elevated, optionally without a UAC prompt through a scheduled task.
- **Stray daemon cleanup**: finds the leftover pm2 daemons that non-admin pm2 commands leave behind, and ends them.
- **Tray icon** with a status badge and a menu, a single-instance window, and dark, light and system themes.
- **Installing Node.js and pm2** from inside the app (winget and npm).
- Talks to pm2's protocol directly: no `pm2 jlist` polling, software rendering by default, and no sampling while hidden.
- Destructive confirmations open with Cancel focused, and dialogs never steal focus from other apps.

[Unreleased]: https://github.com/AliMehraei/ampm2/compare/v1.8.1...HEAD
[1.8.1]: https://github.com/AliMehraei/ampm2/releases/tag/v1.8.1
[1.8.0]: https://github.com/AliMehraei/ampm2/releases/tag/v1.8.0
[1.7.0]: https://github.com/AliMehraei/ampm2/releases/tag/v1.7.0
[1.6.1]: https://github.com/AliMehraei/ampm2/releases/tag/v1.6.1
[1.6.0]: https://github.com/AliMehraei/ampm2/releases/tag/v1.6.0
[1.5.0]: https://github.com/AliMehraei/ampm2/releases/tag/v1.5.0
[1.4.0]: https://github.com/AliMehraei/ampm2/releases/tag/v1.4.0
[1.3.0]: https://github.com/AliMehraei/ampm2/releases/tag/v1.3.0
[1.2.0]: https://github.com/AliMehraei/ampm2/releases/tag/v1.2.0
[1.1.0]: https://github.com/AliMehraei/ampm2/releases/tag/v1.1.0
[1.0.0]: https://github.com/AliMehraei/ampm2/blob/main/CHANGELOG.md#100---2026-09-25
