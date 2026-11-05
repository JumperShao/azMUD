# Sessions and characters

A session is one saved connection together with its settings. Most players keep one session per character. This page covers organising them, running several at once, and sharing packages between them.

## One session per character

Create a session for each character (see [Your first session](first-session.md)). Each one gets its own folder in the `sessions/` folder of your settings folder (`~/.azMUD/sessions/` on macOS; see [Where your settings live](installing.md#where-your-settings-live)), holding:

- its connection details, aliases, triggers, variables and other settings;
- its map;
- its logs, sounds, scripts and data files;
- its window layout and command history.

Because nothing is shared by default, you can change one character's settings without touching another's.

To start a new character from an existing one, select the session and choose **Duplicate**. The copy is a draft; give it a name and **Save** it.

!!! note
    A session's folder is named after the session. Characters that are not allowed in file names on any system are replaced with `_`, and a second session whose name gives the same folder gets `Name (2)`. If you rename a session while it is open, its folder moves after you close it.

## The sessions list

**File › Open Session…** (++cmd+o++ on macOS, ++ctrl+o++ on Windows and Linux) opens the sessions list. **Sessions** on the toolbar does the same, and its **▾** lists the saved sessions so you can open one directly.

| Button | What it does |
|---|---|
| **New** | Starts a new session (a draft until you save it) |
| **Duplicate** | Copies the selected session |
| **Delete** | Deletes the selected session after asking. Its maps, logs and data files are kept on disk. |
| **Import cMUD Sessions…** | Reads cMUD's session list. See [Coming from cMUD or zMUD](importing.md). |
| **New Folder** | Makes a folder to group sessions |
| **Show All** | Lists every session, whatever folder it is in |
| **Open Offline** | Opens the selected session without connecting |
| **Connect** | Opens the selected session in a new tab and connects |

Each session can have an **icon** (an image file, shown at 32 by 32; **Browse…** picks one) and **notes**, which appear under the list when the session is selected. Under the list, azMUD also shows when you last connected and your total time on the session.

### Folders

Folders keep a long list tidy, for example one per game.

- **New Folder** makes a folder in the one you are looking at.
- Drag a session onto a folder to put it in. Drag it onto **..** to take it out. Right-click a session and choose **Move to Folder** to do the same without dragging.
- Double-click a folder to open it. Right-click a folder to rename or delete it. Deleting a folder moves its sessions and folders up one level; it does not delete them.
- A new session goes into the folder you are looking at.

Folders exist only in azMUD's list. They do not change the session folders on disk.

## Several sessions at once

Connect as many sessions as you like. Each opens in its own tab, and you can work in one while the others keep running. A tab's dot gets brighter, and its caption bold, when it has text you have not read.

- **Switch** with ++ctrl+tab++ and ++ctrl+shift+tab++, or **Window › Next Window** and **Previous Window**.
- **Tear a tab off** into a window of its own by dragging it off the tab strip, double-clicking it, or choosing **Move to New Window**. That is useful with two monitors. **Merge into Main Window** brings it back.
- **Save the set.** **File › Save Session As…** saves your open tabs as one entry in the sessions list. Connecting it opens every member in its own tab, each with its own layout. A member that was disconnected at the time opens offline.

Sessions can also talk to each other from scripts. `name:command` sends a command to the session called *name*, [[#ALL]] sends one to every session, and [[#SESSION]] opens another. In the command line, typing a session's name followed by a colon and pressing ++tab++ switches to that session.

## Packages and sharing settings

A **package** is a bundle of settings (aliases, triggers, macros, variables and so on) that you can load into a session. cMUD and zMUD users will know them as `.pkg` files. The same package can be loaded into any number of sessions, which is the way to share one set of scripts between your characters.

azMUD keeps shared packages in its **package library**, the `packages/` folder of your settings folder. A session lists the packages it uses and loads them when it opens.

To work with packages, open the package editor (**Settings** on the toolbar, or **View › All Settings**). Its **Package** drop-down picks which package you are editing, and the **Packages ▾** button has:

| Command | What it does |
|---|---|
| **Load Package…** | Loads a package file into this session and adds it to the library |
| **New Package…** | Creates a package in the library and loads it |
| **Library ▾** | Lists the library, with a **Load** button for each package |
| ▲ and ▼ | Move the selected package in the session's package list. This is the load order. |
| **Unload** | Takes the package out of this session |
| **Export…** | Writes the selected class or package out as a cMUD `.pkg`, cMUD XML or azMUD `.json` file |

The same thing is available from a script: [[#LOAD]] loads a package, and [[#UNLOAD]] unloads one.

!!! warning "A shared package is shared"
    When you edit a setting that lives in a shared package, **Save** writes the change back to the package. The first time in a run, azMUD copies the old file beside it as a backup (`<name>_bak<ext>`). Every other session that uses the package gets the change the next time it loads the package. The package's tab and its settings say that it is shared. If you want a change for one character only, put the setting in that session's own settings instead of in the package.

Packages loaded into a session are not saved into the session's own settings. They are loaded again from the library each time.

## Protecting a session

If you share a computer, tick **Prompt for password** in a session's details. azMUD then asks for the password before the session can be opened, edited, duplicated or deleted. The session's details stay hidden in the list behind **Unlock…** until you enter it. See [Your first session](first-session.md#passwords-and-the-keychain).

## Backing up and moving sessions

A session folder is self-contained: the paths inside it are relative. To back a session up, or to move it to another computer, copy its folder from `sessions/` in your settings folder (`~/.azMUD/sessions/` on macOS, `%USERPROFILE%\.azMUD\sessions\` on Windows, `~/.local/share/azmud/sessions/` on Linux). Passwords are not in the folder, so enter them again on the new machine.

To back up everything, copy the whole settings folder (on Linux, the `azmud` folders under `~/.local/share` and `~/.config`).
