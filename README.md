# PowerFTP

A touch-friendly, dual-pane FTP / FTPS client for Windows, built as a native .NET Framework WinForms application.

PowerFTP keeps a local folder and a remote server folder in two panes. On wide landscape windows they sit left and right; on portrait or narrow windows they stack top and bottom. Saved site profiles, a transfer queue, touch-sized controls, Blue, dark, and light themes, and a small built-in FTP/FTPS server make it comfortable on desktops, touchscreen laptops, and portrait tablets.

![PowerFTP dark theme](docs/screenshots/main-dark.png)

| Light theme | Dark theme |
| --- | --- |
| ![PowerFTP light theme](docs/screenshots/main-light.png) | ![PowerFTP dark theme](docs/screenshots/main-dark.png) |

## Features

- **Dual panes** — local and remote file lists, side by side in landscape and stacked top/bottom in portrait, with path boxes, Up, Refresh, and quick navigation.
- **Name filter** — every pane has a **Filter by name** box with a case-insensitive substring match. The pane header shows matched/total counts, and select-all, reverse, rename, upload, download, and delete act only on rows visible while a filter is active. Clearing the box or navigating to another folder restores the full listing.
- **Resizable columns and scrolling** — drag column dividers to resize the file grid. When columns no longer fit, a horizontal scrollbar appears; Shift+wheel or the Left/Right arrow keys also scroll across the grid. The checkbox column stays pinned.
- **File Extension column** — both local and remote lists show a **File Extension** column that sorts like Name, Size, and Modified. On narrow windows the grid scrolls horizontally instead of hiding remote columns.
- **Remote permissions and owner** — the remote pane adds **Permission** and **Owner** columns parsed from Unix-style FTP listings, with dashes for DOS/IIS listings.
- **Portrait-ready layout** — resizing a window live switches between layouts; narrow headers collapse to two compact rows, the transfer rail turns into a horizontal bar between the panes, and its arrows switch between up/down (portrait) and right/left (landscape).
- **Pane layout / Explorer mode** — the **Panes** selector in the header switches between **Local** (remote pane and transfer rail hidden; double-click a local file to open it), **Both**, and **Remote** (local pane hidden). The choice is remembered.
- **Hidden files** — a remembered **Show hidden files** switch in Settings reveals local hidden items and remote dotfiles; hidden names and icons are drawn in a distinct purple so they are easy to recognize.
- **Serve mode** — built-in lightweight FTP/FTPS server for receiving files from another PC: tap **Serve** in the center transfer rail, choose the receive folder and protocol (FTPS is the default), enter a username, password, and port, then start the service. The button changes to **Serving** while active, and the window lists the address to connect to. When the server starts, a **Receiver ready** QR dialog opens automatically; scan it with PowerFTP mobile to create a receiver site and connect.
- **Touch-first controls** — large rows and buttons, 24 px check boxes, finger-sized custom scrollbars, large popup menus, and generous dialog buttons.
- **Saved site profiles** — store name, host, port, FTP or explicit FTPS, username, password, remote/local start folders, passive mode, and certificate-trust preference.
- **Encrypted passwords** — site and Serve passwords are encrypted with Windows DPAPI for the current Windows user before being written to disk.
- **Connection tester** — test a profile from the editor before saving it.
- **Blue, dark, and light themes** — choose Blue, Dark, or Light from the theme drop-down in Settings; the choice is remembered.
- **Settings and app zoom** — the gear button opens a Settings page with the theme selector, hidden-files switch, and an **App zoom** control (80%, 100%, 125%, or 150%); a new zoom level applies after PowerFTP restarts.
- **Transfers** — upload/download files, folders, and nested folder trees; up to two files transfer at once for faster batches; overwrite confirmation; live progress with percentages for files and finished/total file counts for folders; queue dialog; cancel the current transfer.
- **Explorer drag-and-drop** — drop files or folders from Windows Explorer onto the remote pane to upload them, or onto the local pane to copy them into the current local folder. Drop targets highlight, folders recurse, and existing items are confirmed before overwriting.
- **File management** — New folder, Rename, and recursive Delete for both local and remote panes; read-only local items are handled and failed items are reported without stopping the rest of the deletion.
- **Export and import sites** — portable JSON export via the header or the site manager; passwords are omitted unless explicitly included.
- **Touch check-box selection** — check any number of rows, or highlight a single row when nothing is checked.
- **Selection menu and folder tree** — long-press or right-click a file list for **Select all**, **Unselect**, **Reverse selection**, and **Tree**; hotkeys **Ctrl+A**, **Ctrl+U**, and **Ctrl+T**; the tree browses local drives and remote FTP folders lazily.
- **HiDPI and keyboard support** — the layout scales with the system DPI; Tab, arrow keys, Space, and Enter work throughout.
- **MSI installer** — branded setup wizard, per-user install without admin rights, Start Menu and Desktop shortcuts, upgrade handling, and clean uninstall.

More screenshots: [hidden files](docs/screenshots/hidden-files.png), [portrait layout](docs/screenshots/portrait-dark.png), [Explorer mode](docs/screenshots/explorer-mode.png), [Serve mode](docs/screenshots/serve-mode.png), [folder tree](docs/screenshots/folder-tree.png), [site manager](docs/screenshots/sites-manager.png), [site editor](docs/screenshots/site-editor.png), [queue](docs/screenshots/queue.png), [export options](docs/screenshots/export-options.png).

## Requirements

- Windows 10 or Windows 11 (x64 or ARM64 with x64 emulation).
- .NET Framework 4.8, which ships with current Windows 10/11 installations.
- Windows Installer 5 (included in Windows 10/11) to use the MSI.
- Write access to `%APPDATA%` for saved profiles and settings.

## Install

Run `dist\PowerFTP-Setup.msi` (or the versioned `dist\PowerFTP-<version>-x64.msi`) and follow the wizard.

- Installs for the current Windows user without administrator rights, under `%LOCALAPPDATA%\Programs\PowerFTP`.
- Creates a **PowerFTP** Start Menu shortcut and Desktop shortcut.
- Registers PowerFTP in **Settings → Apps** (Add or Remove Programs) for clean uninstall.
- Later MSI versions upgrade the previous version in place.
- Requires .NET Framework 4.8; the setup checks for it before installing.

![PowerFTP Setup wizard](docs/screenshots/installer.png)

You can also run `dist\PowerFTP.exe` directly without installing.

## Quick start

1. Start PowerFTP from the Start Menu/Desktop shortcut, or run `dist\PowerFTP.exe` directly.
2. Tap the site selector in the header (it says **Add a site** on a new installation) and choose **New site...**, or tap **Sites → New site**.
3. Fill in the server details. **Test connection** verifies the settings immediately.
4. Tap **Save site**, select it, and tap **Connect**.
5. In either pane, tap a row's check box to select it for transfer, or simply highlight a row. Tap **Upload** or **Download** in the center rail.
6. Double-tap a folder to open it. Double-tap a file to transfer it.
7. You can also drag files or folders from Windows Explorer: drop them on the remote pane to upload them, or on the local pane to copy them into the current local folder.
8. Choose **Local** in the **Panes** selector in the header to hide the remote pane and use the local pane as a single-pane file explorer; choose **Both** or **Remote** for the other layouts.
9. Long-press (or right-click) a file list for **Select all**, **Unselect**, **Reverse selection**, and **Tree**, or use **Ctrl+A**, **Ctrl+U**, and **Ctrl+T**.
10. Tap **Serve** in the center transfer rail (between **Upload** and **Download**) to run a lightweight FTP/FTPS server and receive files from another PC.

## Window layout

- **Side-by-side** when the window is wide (at least 1100 logical pixels) and not taller than it is wide.
- **Top/bottom (portrait)** when the window is narrower than that or taller than it is wide. The remote pane stays on top, the local pane below, and Upload/Download become two wide buttons between them. The arrows follow the layout: **Upload ↑** moves files from the local pane at the bottom to the remote pane at the top, and **Download ↓** moves them back down. In landscape the arrows point right for Upload and left for Download.
- On a portrait primary display, the starting window is automatically given a portrait shape instead of a wide one.
- If the window is too short to show both panes comfortably, the middle area gets an outer vertical scrollbar so each pane keeps its usable minimum height.

![PowerFTP portrait layout](docs/screenshots/portrait-dark.png)

## Pane layouts and Explorer mode

Use the **Panes** selector in the header to switch between **Both**, **Local**, and **Remote**. **Both** shows both panes and the transfer rail. **Local** hides the remote pane and transfer rail, expanding the local pane into a single-pane file manager. **Remote** hides the local pane and transfer rail, expanding the remote pane.

In **Local** mode:

- Double-click a file to open it with its default Windows application; folders open inside PowerFTP.
- New folder, Rename, Delete, Places, path entry, sorting, Up, and Refresh all work as before.
- Drop files or folders from Windows Explorer onto the local pane to copy them into the current folder.
- An active remote connection stays connected while its pane is hidden, and queued transfers keep running.
- Choosing **Connect** while in Local mode switches to Both automatically.
- The chosen pane layout is remembered on the next launch.

![PowerFTP Explorer mode](docs/screenshots/explorer-mode.png)

## Serve mode (built-in FTP/FTPS server)

Use **Serve** in the center transfer rail (between **Upload** and **Download**) to receive files from another computer on the same network. The Serve window is non-modal, so the rest of PowerFTP remains usable while the server runs.

1. Choose the **Receive into** folder, or use the local folder that was open when you opened Serve.
2. Enter a **Username**, **Password**, and **Port** (the default is 2121). Choose **Protocol**: **FTPS (TLS)** is selected by default for encrypted transfers; choose **FTP** only for older clients that cannot use TLS.
3. Choose **Start server**. The center button changes to **Serving**, and the status card shows whether the server is running FTPS or FTP and the address to use from the other PC, for example `ftp://192.168.1.20:2121`.
4. On the other PC, connect with the same host, port, username, and password, with passive mode enabled. For **FTPS (TLS)**, select FTPS as the protocol; if the other PC runs PowerFTP, enable **Trust invalid TLS certificate** for that site. For plain **FTP**, select FTP instead.
5. Upload files. They are written into the receive folder, and the Serve window shows the latest received file. The local pane reloads when the server stops.

When the server starts, a **Receiver ready** dialog opens automatically with a QR code. Choose one of this PC's LAN addresses if there is more than one, then scan the code with PowerFTP mobile. PowerFTP mobile creates a site named `Receiver #<date and time>` and connects automatically. Use **Show QR** to reopen the code while the server is running. The QR code contains the receiver username and password, so keep it private and use it only on a trusted local network.

![PowerFTP Serve window](docs/screenshots/serve-mode.png)

![PowerFTP receiver QR dialog](docs/screenshots/receiver-qr.png)

- **FTPS is the default** and uses explicit TLS (`AUTH TLS`). When FTPS is selected, the server refuses plaintext logins and requires an encrypted (`PROT P`) data channel. Choose **FTP** explicitly if you need an unencrypted connection.
- The FTPS listener uses a **self-signed certificate** generated on this PC and stored encrypted with Windows DPAPI for the current user. In PowerFTP, the other PC must enable **Trust invalid TLS certificate** for that site; other FTPS clients will show a certificate warning.
- The certificate is created with the normal Windows user certificate key store. If a locked-down PC blocks certificate creation, switch **Protocol** to **FTP**.
- Plain FTP is not encrypted. Use it only on a trusted local network; do not expose either protocol to the internet with router port forwarding.
- **Passive mode is required** and the server listens on IPv4. If the other PC uses active mode, turn passive mode on.
- The Serve button lives in the center transfer rail. Choose **Both** in the Panes selector if the rail is hidden before opening Serve.
- The server supports uploading, downloading, listing, folders, rename, and delete within the receive folder. Symbolic links and junctions inside that folder are not followed.
- Windows Firewall may ask for permission the first time. Allow PowerFTP on private networks. If another PC cannot connect, check that both PCs are on the same LAN, that the displayed address is reachable, and that the port is not blocked.
- The connection settings, including the selected protocol, are remembered. The Serve password is encrypted with Windows DPAPI. The server does not start automatically when PowerFTP launches.
- Closing the Serve window while the server is running asks before stopping it. Exiting PowerFTP stops the server, and connected clients are disconnected when the server stops.

## Using the file panes

- **Check boxes** are the primary multi-selection method. The header check box selects or clears all visible items in the current folder.
- If nothing is checked, actions use the **highlighted row**. This keeps the app usable with a single tap on a file.
- **New folder**, **Rename**, and **Delete** sit at the bottom of each pane and act on the checked items, or the highlighted item.
- Deleting folders deletes their contents recursively after a confirmation prompt. Read-only local files and folders are cleared when needed, and the built-in Serve listener also deletes read-only files and folders. Remote recursive deletion discovers hidden dot files through the server's MLSD listing and `LIST -a` when available, so folders containing server-hidden files can still be removed even when the server rejects `LIST -a`. While a remote deletion is running, the main window is locked and a wait window shows that deletion is in progress. If an item cannot be deleted (for example, another program holds it open or the remote server refuses the delete), PowerFTP continues with the rest of the selection and reports the paths that remain.
- The **Name**, **File Extension**, **Permission** (remote), **Owner** (remote), **Size**, and **Modified** column headers sort the list. Folders always stay above files.
- Drag a header divider to resize a column. If the columns exceed the pane width, scroll horizontally to reach the remaining columns. Extensions are shown without the leading dot, and folders show a dash for the extension. Permission and owner are remote-only and show a dash for DOS/IIS listings, which do not include that metadata. The local pane shows Name, File Extension, Size, and Modified; the remote pane adds Permission and Owner.
- Local paths can be typed directly; remote paths are absolute FTP paths such as `/public_html/`. Press Enter to navigate.
- Each pane has a **Filter by name** box with a case-insensitive substring match; the pane header shows matched/total counts. While filtering, selection and file actions apply only to visible rows. Clearing the box or navigating to another folder restores the full listing.
- In **Both** mode, double-clicking a local file queues it for upload. In **Local** mode, double-clicking a local file opens it with its default Windows application.
- Drag files or folders from Windows Explorer and drop them anywhere on the remote pane to upload them. The file list outlines in teal and shows **Drop to upload** while a valid drop is over the pane; folders upload recursively. If a dropped item already exists in the remote folder, you are asked before anything is overwritten. While disconnected, the pane does not accept drops.
- Drop files or folders from Windows Explorer onto the local pane to copy them into the current local folder. The list outlines and shows **Drop to copy**; the source items remain where they are. Folders copy recursively, including empty folders. Symbolic links and junctions are skipped. Copying a folder into itself, onto an incompatible existing item, or dropping two items with the same name is refused with a message. Existing local names ask before overwriting. Local drops work in dual-pane and Explorer modes.
- Use the **Show hidden files** switch in **Settings** to show or hide hidden entries in both panes. Remote dotfiles are requested with MLSD and the `LIST -a` fallback; locally, names beginning with a dot and items with the Windows Hidden or System attribute count as hidden. Hidden names and icons use a distinct purple color so they stand out from ordinary files.

![Hidden files shown in purple](docs/screenshots/hidden-files.png)

## Transfers and progress

Use **Upload** or **Download** in the center rail, double-click a file, or drop files onto the remote pane. Transfers run in a background queue with up to two files transferring at once, so you can keep browsing while they work and finish batches and folders faster. The **Queue** window shows running, queued, completed, and failed items with their paths and errors, and the cancel button stops the current transfer.

During a file transfer, the status bar shows the percentage before the transfer name, for example `67% · Uploading large-file.bin`, next to the progress bar. Because the percentage comes first, it stays visible even when a long file name is shortened. Folder transfers show overall file progress instead, for example `Downloading Design assets/ (7/24) - photo.png`, with the completed/total file count and a matching progress bar.

## Selection menu, hotkeys, and folder tree

Long-press (hold for about half a second) or right-click inside a file list to open a popup menu:

- **Select all** — check every visible item in that pane (**Ctrl+A**).
- **Unselect** — clear all visible checks and the highlighted row (**Ctrl+U**).
- **Reverse selection** — invert the current selection among visible rows. Checked items become unchecked and unchecked items become checked; when nothing is checked, the highlighted row counts as the selection. The highlight is cleared so the resulting checks are the whole selection.
- **Tree** — open a folder chooser for that pane (**Ctrl+T**).

The shortcuts use the active pane (the pane with focus, or the last pane you used). **Ctrl+A** inside a path or filter field still selects the field text. The **Tree** chooser starts from the local drives for the local pane and from `/` for the remote pane; it reveals the current folder and loads more folders as you expand them. Expand folders, select one, and choose **Select folder** (or press **Enter**) to open it in the pane. **Esc** or **Cancel** closes the chooser.

![Remote folder tree](docs/screenshots/folder-tree.png)

## Sites and password security

Saved data lives in:

- `%APPDATA%\PowerFTP\sites.json`
- `%APPDATA%\PowerFTP\settings.json`

Passwords are encrypted with Windows Data Protection API (DPAPI) under the current user, so another Windows account cannot decrypt them. Passwords are not stored in plain text on disk.

For portable/test data, set the environment variable `POWERFTP_DATA_DIR` before starting the app:

```powershell
$env:POWERFTP_DATA_DIR = 'D:\PowerFTP-data'
.\dist\PowerFTP.exe
```

## Exporting and importing site settings

Use **Export** in the header or **Sites → Export**. The export contains every saved site in a readable, portable JSON file.

- Passwords are **not** included by default. Imported profiles ask for the password on first connection.
- You may opt in to **Include passwords (plain text)**. The dialog shows a warning; the resulting file contains readable passwords and should be protected like any other credential file.
- Import with **Sites → Import**. Every imported site gets a new internal ID, duplicate names receive ` (2)`, ` (3)`, and so on, and entries without a host are skipped.

Export format:

```json
{
  "format": "PowerFTP-sites",
  "version": 1,
  "application": "PowerFTP",
  "exportedAt": "2026-12-14T11:24:31Z",
  "includePasswords": false,
  "siteCount": 1,
  "sites": [
    {
      "name": "Example server",
      "host": "ftp.example.com",
      "port": 21,
      "protocol": "ftp",
      "username": "deploy",
      "remotePath": "/public_html/",
      "localPath": "C:\\Projects\\site",
      "passiveMode": true,
      "trustInvalidCertificate": false
    }
  ]
}
```

When passwords are included, each site also has a `"password"` field.

## FTP and FTPS notes

- Supported protocols: **FTP** and **FTPS (explicit TLS, AUTH TLS)** for site connections and the built-in Serve listener. Implicit FTPS and SFTP are not supported.
- Directory listings support the common Unix `ls -l` and DOS/IIS listing formats.
- **Passive mode** is enabled by default and can be turned off per site.
- **Trust invalid TLS certificate** is opt-in per site for self-signed or private-CA FTPS servers.
- For Serve FTPS, enable **Trust invalid TLS certificate** on the site that connects to the built-in server's self-signed certificate.
- **Permission** and **Owner** come from Unix-style `LIST` output. DOS/IIS listings show dashes because they do not carry that metadata; the built-in Serve listener reports the Windows user running Serve as the owner. Permission values are display-only; PowerFTP does not change remote permissions.
- File and folder transfers overwrite existing targets after a confirmation prompt. Resume and directory synchronization are not implemented.
- Folders are uploaded and downloaded recursively; reparse-point folders are not followed during upload.

## Keyboard and touch tips

- Use **Tab** to move between controls; **Space** toggles a check box or a switch.
- In a file list, use **Up/Down/PageUp/PageDown/Home/End** to highlight items, **Space** to toggle a check, **Enter** to open or transfer, and **Ctrl+A** to check all. **Ctrl+U** clears checks and the highlighted row; **Ctrl+T** opens the folder tree.
- Long-press or right-click a file list for **Select all**, **Unselect**, **Reverse selection**, and **Tree**.
- In a folder tree, **Up/Down** moves the selection, **Right** expands or opens a folder, **Left** collapses or goes to the parent, and **Enter** selects the highlighted folder.
- In the Serve window, **Tab** moves between the folder, credentials, port, protocol, and buttons; **Left/Right** changes the protocol when it has focus; **Enter** in a field starts the server while it is stopped; **Esc** closes the window, asking first if the server is running.
- In popup menus, use **Up/Down** and **Enter**; **Esc** closes menus and dialogs.
- The custom vertical scrollbars have large arrow buttons and can be dragged with a finger.

## Build from source

The app uses the C# compiler that ships with the .NET Framework 4.x, so no Visual Studio installation is needed.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

A full build produces:

- `dist\PowerFTP.exe` and `dist\PowerFTP.exe.config`
- `dist\QRCoder.dll` and `dist\QRCoder-LICENSE.txt`
- `dist\PowerFTP-<version>-x64.msi` (versioned installer)
- `dist\PowerFTP-Setup.msi` (copy of the latest installer)

The WiX Toolset 3.x binaries needed for the MSI are bundled in `tools\wix`. The build generates `src\VersionInfo.cs`, compiles the app, builds the MSI with the same version, and then advances `version.json` for the next compile.

Run the parser/storage/export test suite with:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Test
```

### FTP integration test

The integration test uses the included local mock server. Run `build.ps1 -Test` once so `tests\_bin\CoreTests.exe` exists. The test needs a Python interpreter and a writable root folder containing `readme.txt` and an `incoming` directory:

```powershell
New-Item -ItemType Directory -Force tests\_ftp_root\incoming
[IO.File]::WriteAllText((Join-Path (Get-Location) 'tests\_ftp_root\readme.txt'), "hello from server`n")
[IO.File]::WriteAllText((Join-Path (Get-Location) 'tests\_ftp_root\incoming\existing.txt'), "existing`n")
python tools\mock_ftp_server.py --root tests\_ftp_root --port 2122 --user test --password secret
```

In a second terminal, after the server prints `READY`:

```powershell
.\tests\_bin\CoreTests.exe ftp 127.0.0.1 2122 test secret
```

The mock server is for testing only and is not a hardened FTP daemon.

## Versioning

PowerFTP starts at **0.6.0**. Every successful compile advances the last number, and the number rolls over every ten compiles:

`0.6.0 → 0.6.1 → 0.6.2 → … → 0.6.9 → 0.7.0 → 0.7.1 → …`

- `version.json` stores the version to use for the **next** build. Edit it to set a manual version before running `build.ps1`.
- The same version is embedded in `PowerFTP.exe` (file version), the MSI product version, and Add or Remove Programs.
- `version.json` advances only after both the application and the MSI have built successfully, so a failed compile does not consume a version number.
- The installer uses a fixed UpgradeCode and a new ProductCode per build, so installing a newer MSI replaces the older version.

## Project layout

| Path | Purpose |
| --- | --- |
| `dist\PowerFTP.exe` | Built application |
| `dist\PowerFTP-<version>-x64.msi` | Versioned MSI installer |
| `src\` | Application source (WinForms UI, FTP engine, storage, queue) |
| `lib\` | Bundled QRCoder runtime DLL and its MIT license |
| `installer\` | WiX source, license text and wizard artwork |
| `assets\` | Application icon and icon generator source |
| `tests\` | Core test harness |
| `tools\` | Mock FTP server, icon generator, installer art generator and bundled WiX binaries |
| `docs\screenshots\` | Screenshots used in this README |
| `version.json` | Version to use for the next build |
| `build.ps1` | One-command build, installer and test script |

## Third-party components

Receiver QR codes are generated with [QRCoder 1.4.3](https://github.com/codebude/QRCoder/) by Raffael Herrmann, licensed under the MIT License. The license text is in [lib\QRCoder-LICENSE.txt](lib/QRCoder-LICENSE.txt) and is installed as `QRCoder-LICENSE.txt`.

## Known limits

- Implicit FTPS, SFTP, resume, and folder synchronization are not implemented.
- Serve mode supports explicit FTPS with an automatically generated self-signed certificate only; custom server certificates and implicit FTPS are not supported.
- The MSI installs for the current user only; there is no all-users installation mode.
- The MSI is not code-signed, so Windows SmartScreen may show a warning when it is opened.
- Sites are stored per Windows user and are not synchronized between machines; use Export/Import to move them.
- The editor supports FTP and FTPS (explicit TLS) only.
