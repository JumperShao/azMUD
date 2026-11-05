# Coming from cMUD or zMUD

azMUD is built so that you can bring your cMUD and zMUD settings over and carry on. Importing is meant to be lossless: what azMUD reads, it keeps, including the parts it does not understand yet, so that exporting writes it back to cMUD unchanged.

!!! note "Breaking changes"
    [Breaking changes](../scripting/breaking-changes.md) lists every change that can make an existing script behave differently, release by release, and the few places where azMUD differs from cMUD on purpose.

!!! tip "Import is a copy"
    Importing never changes your cMUD files. Settings are read from them, and maps are copied into the session's folder by default. Your cMUD installation keeps working as it did.

## What you can import

| What | How |
|---|---|
| A cMUD package (`.pkg`) | **File › Import from zMUD or cMUD…** |
| A cMUD session folder | **File › Import from zMUD or cMUD…**, and choose the folder |
| cMUD's XML export, or a zScript text export | **File › Import from zMUD or cMUD…** |
| A zMUD settings file (`.MUD`) | **File › Import from zMUD or cMUD…** |
| cMUD's list of sessions (`sessions.db`) | **Import cMUD Sessions…** in the sessions list |
| A cMUD map (`.dbm`) | Opens directly. See [Maps](#maps). |
| A cMUD window layout | **File › Import cMUD Layout…** |
| PuTTY sessions | **File › Import from PuTTY…** (telnet and raw sessions only) |

An import goes into the active session, or into a new one if you have none open.

## Importing packages and settings

1. Open the session you want the settings in, or create a new one.
2. Choose **File › Import from zMUD or cMUD…** and pick the file or folder.
3. If azMUD has something to tell you about the import, it shows a report, which you can **Copy** or **Save…**.

The imported aliases, triggers, macros, variables, paths, buttons, events, classes and the rest appear in the package editor, in the same classes you had.

A cMUD 3 package (`.pkg`) is read exactly, down to the columns azMUD has no use for. The oldest cMUD packages, from the 1.x and 2.x betas, cannot be read; open and save them once in cMUD 3 first.

### Importing your sessions

![The sessions list, with Import cMUD Sessions… at the bottom](../images/shots/sessions.png){ .shot }

*The sessions list. **Import cMUD Sessions…** reads cMUD's `sessions.db`.*

In the sessions list, choose **Import cMUD Sessions…** and pick cMUD's `sessions.db`. azMUD reads each session's name, host, port and character, brings over its last-connected time and total time, and puts saved passwords in your system's credential store. A session whose name is already in your list is skipped.

If you have a copy of cMUD's data folder from another machine, put `sessions.db` and the session folders next to each other and azMUD will find the folders.

cMUD's folders for organising the list are not imported; make them again with **New Folder**. An imported session folder's description becomes the session's notes.

### Importing a single session folder

Choose the session's folder in **File › Import from zMUD or cMUD…**. azMUD reads the package in it, finds its map, and takes the host and port from the session's settings, or from a `sessions.db` in the folder or the one above it. If it finds neither, it warns you that the connection details are missing, and you can type them into the session.

## From zMUD

zMUD's `.MUD` files are converted the way cMUD converts them: `|` class paths nest, aliases get Auto Append, zMUD's special aliases (`atconnect`, `atdisconnect` and the like) become events, and scripts are rewritten into cMUD's syntax where the two differ.

When you import a text export, azMUD checks whether it looks like zMUD's and asks whether to convert it, naming what it found. After a conversion, a **Compatibility Report** lists what was converted and what needs your attention: constructs that cannot be converted automatically are reported, not changed.

You can run the same check at any time on a session and its packages with **Tools › Check Scripts…**. It lists syntax errors and zMUD-only constructs with their line and column, and double-clicking an entry opens the setting in the package editor at the problem.

!!! note
    cMUD's wizard that lists the characters in a zMUD installation is not there. Import each `.MUD` file on its own. zMUD's `DEFAULT.MUD` is not merged in, so import it as well if you used it.

## Maps

cMUD `.dbm` maps open directly and are saved back in cMUD's own format, so the same map can be used in both programs.

- **Tools › Map › Import Map…** asks whether to **Copy into Session** (the default) or **Use Original File**. A copy keeps your cMUD file safe: azMUD works on the copy in the session's folder.
- **Tools › Map › Open Map…** uses the file you pick in place. Use it when several sessions share one map on purpose.
- Importing a session folder copies its map the same way.

Map settings that cMUD keeps in the map's `.ini` file are read and written too. See the [Mapper](../mapper/index.md) section for everything the map can do.

## Exporting back to cMUD

**File › Export Settings…** writes the session's own settings, its loaded packages, or both (tick the parts you want), as a cMUD 3 package (`.pkg`) or as cMUD XML. A package you imported and did not change is written back row for row, so you can go back to cMUD at any time.

## What carries over

- **Scripts**: zScript runs as written, and Lua runs alongside it, including cMUD's `zs` Lua API.
- **Settings**: aliases, triggers (including multi-state triggers and the GMCP, expression and command-line types), macros, variables of every type, paths, directions, buttons and gauges, events, functions, classes, menus, tab words, status items and location markers.
- **Maps**: rooms, exits, zones, room types, portals and the map's preferences.
- **Protocols**: telnet with MCCP, GMCP, MSDP, MSSP, MXP, MSP, NAWS, terminal type, TLS and more.
- **Sessions**: names, hosts, ports, characters, passwords, notes, icons and play time.

## Known differences

azMUD follows cMUD closely, but it is not a clone. These are the differences most likely to matter. For every cMUD
feature azMUD does not have, see [What azMUD leaves out](not-in-azmud.md).

- **Menus and toolbars cannot be customised.** The layout follows cMUD's, but you cannot drag items between menus or toolbars. `#MENU` items go on the output's right-click menu and on a Scripts menu instead.
- **There is no database window.** cMUD's database window, with its grid and form editing, is not in azMUD yet.
- **No community package library.** cMUD's online library, run by Zuggsoft, is not part of azMUD. The Library button on the toolbar is disabled. Load packages from files instead.
- **No update check.** azMUD does not ask for new versions. See [Installing](installing.md#updating).
- **Preferences without a feature behind them are left out.** For example the GSL (Simutronics) tabs, SSH and the backup options are not shown. See [Preferences](preferences.md).
- **Lua differences.** In the Lua API, `windows[...]` works only for the session's own window, and `module()` and `setfenv(0, ...)` are not available.
- **Keys on Windows and Linux.** Reconnect is ++ctrl+shift+r++, because ++ctrl+r++ toggles parsing as in cMUD. On macOS, ++cmd++ takes the place of ++ctrl++ for the menu shortcuts, and some cMUD ++ctrl++ quick-create keys are menu commands instead (for example **Actions › Make Alias…** and **Actions › Make Trigger…**), because plain ++ctrl++ letters are left free for macros.
- **Room types and link kinds are edited in azMUD.** cMUD made them in zMapper; azMUD has **Edit › Room Types…** and **Edit › Link Kinds…** in the map panel's own menu.

The complete, row-by-row comparison is kept with the azMUD source, in `docs/status/cmud-features-gap.md`.

If a script behaves differently from how it did in cMUD, see the [FAQ](faq.md#a-script-behaves-differently-from-cmud).
