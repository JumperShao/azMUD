# Your first session

A **session** is a saved connection: a name, a host and port, and everything you set up for it (aliases, triggers, a map, a layout). Each session has its own settings folder, so your characters never share anything unless you want them to.

## Try the Demo World

azMUD creates a session called **Demo World** the first time it runs. It is a small made-up MUD built into the program, so it needs no network and no account. It is a safe place to try the command line, scrollback, find and the package editor.

1. In the sessions list, select **Demo World**.
2. Choose **Connect**, or double-click it.

!!! tip "Try the mapper and GMCP without a MUD"
    Start azMUD from a terminal with `--loopback`: `/Applications/azMUD.app/Contents/MacOS/azMUD --loopback` on macOS, `azMUD.exe --loopback` on Windows, `azmud --loopback` on Linux. It connects to a test MUD running inside azMUD that sends GMCP room data, with a matching map in its session folder (**Loopback Town**).

## Create a session for your MUD

1. Choose **File › New Connection…** (++cmd+n++ on macOS, ++ctrl+n++ on Windows and Linux). This opens the sessions list. **Sessions** on the toolbar does the same.
2. Choose **New**.
3. Fill in the details on the right:

    | Field | What to enter |
    |---|---|
    | **Name** | Whatever you want to call it. azMUD names the session's folder after it. |
    | **Host** | The MUD's address, for example `mud.example.com`. |
    | **Port** | The MUD's telnet port. |
    | **Encoding** | Leave it as it is unless the MUD uses a different character set. |
    | **Character** | Your character's name (optional; see [Logging in](#logging-in)). |
    | **Password** | Your password (optional). |

4. Choose **Save**, then **Connect**.

![The sessions list with a session selected](../images/shots/sessions.png){ .shot }

*Open Session: the session list on the left, the selected session's details on the right.*

The details are a draft. Nothing changes until you choose **Save**, and **Revert** throws your edits away. If you select another session, close the window or connect with unsaved edits, azMUD asks whether to save them.

![A session's connection settings](../images/shots/session-settings.png){ .shot }

*A session's connection settings: host, port, character and auto-login.*

Two small buttons beside the host help when a connection fails:

- **Lookup** lists the addresses the host name resolves to.
- **Ping** times a connection to the host and port, and closes it again straight away.

Both run only when you click them.

### Telnet and TLS

azMUD connects with plain telnet. If your MUD offers an encrypted port, enter that port and switch on "Connect with TLS (encrypted)" in **Preferences › Network › Connection** for the session. See [Preferences](preferences.md).

## Connecting

When you connect, the session opens in a new tab. The dot on the tab shows the connection state, and the status bar at the bottom says what is happening. A lightning bolt on the tab means a connection is being made.

If the MUD closes the connection or the network fails, azMUD keeps the tab so you can still read the output, and it starts reconnecting by itself. See [Disconnecting and reconnecting](#disconnecting-and-reconnecting).

**Open Offline**, next to Connect, opens the session without connecting. Your aliases, packages, map and scripts all load, which is useful for editing scripts or looking at a map away from the MUD.

## Logging in

The simplest way is to type your name and password at the MUD's prompts, as you would in any telnet client. azMUD can also do it for you.

### Auto-login

If **Character** and **Password** are filled in and **Log in automatically** is ticked, azMUD answers the MUD's name and password prompts for you when you connect. This is the same AutoLog class cMUD uses, so a session imported from cMUD keeps working.

You do not have to work out the prompts yourself:

- If you leave **Character** and **Password** blank, azMUD watches your next login, and from your second connection on it offers to remember it. Its message in the output says "azMUD saw you log in as ..." with a link to set it up now.
- **Detect My Next Login** in the session's details starts that watch on the very next connection.
- **Options › Set Up Auto-Login…** opens the same wizard at any time. There you check the prompt patterns, the character and the password, then choose **Create**, **Not now** or **Never for this session**.

Auto-login switches itself off after you have typed five command lines, so your password can never be sent into the game by accident. It is on again at the next connection.

### Passwords and the Keychain

When you tick the save-password box, the password goes into your system's credential store and never into azMUD's files:

- macOS: the login Keychain.
- Windows: the Credential Manager.
- Linux: the Secret Service (through `secret-tool`).

The box is labelled "Save the password in the" followed by the name of your system's store. If your system has no store, azMUD says passwords cannot be saved and keeps them only while it runs.

Passwords are read when a session connects, not when azMUD starts. Because of that, session folders and `.azMUD` backups are safe to share, and a password does not travel with them.

??? note "macOS: Keychain prompts after an update"
    The macOS Keychain asks before an app it does not recognise reads a saved item, and each build of an unsigned app counts as a new app. To avoid a prompt after every update, azMUD reaches the Keychain through Apple's `security` tool by default (**Preferences › Network › Connection**, "macOS: how azMUD reaches the saved passwords in the Keychain", set to `tool`). The trade-off is that any program running as you can read those items with the same tool. Once azMUD is signed with a Developer ID you can switch the setting to `app` to keep passwords to azMUD alone.

If you tick **Prompt for password**, azMUD asks for the password (Touch ID or your Mac's password on macOS, otherwise the session's own password) before the session can be opened or edited. Use it for a session you want to keep private on a shared computer.

## Disconnecting and reconnecting

| To | Do this |
|---|---|
| Disconnect | **File › Disconnect** (++cmd+shift+d++ on macOS, ++ctrl+shift+d++ on Windows and Linux), or **Disconnect** in the toolbar's **Sessions ▾** menu |
| Reconnect | **File › Reconnect** (++cmd+r++ on macOS, ++ctrl+shift+r++ on Windows and Linux), or **Reconnect** in the toolbar's **Sessions ▾** menu |
| Close the session | Click **×** on its tab, or **File › Close Window** (++cmd+w++ or ++ctrl+w++). This also disconnects. |

!!! note
    On Windows and Linux ++ctrl+r++ is cMUD's "toggle parsing" key, so Reconnect uses ++ctrl+shift+r++ there.

**Automatic reconnect** is on by default, as in cMUD. After the MUD closes the connection or the network drops, the output shows a countdown line, for example "Reconnecting in 10 s (try 1 of 20)", with **Cancel** and **Reconnect now** links. It makes up to 20 tries, the first ten 10 seconds apart and the rest 60 seconds apart, then gives up. A session that has reconnected by itself shows a yellow dot until its next disconnect.

It never reconnects after you choose Disconnect, and not when the last command you sent was a quit command (`quit`, `logout` or `logoff` unless you change the list). The timings, the number of tries and the quit commands are in **Preferences › Network › Connection**.

## Reopening your sessions

When you quit with sessions open, azMUD remembers them. To have them reopen at the next start, switch on **Preferences › User Interface › Window options**, "Reopen the sessions that were open when azMUD quit". Otherwise azMUD shows the sessions list at startup, as cMUD does. The window's position and size are always remembered.

**File › Open Recent** lists the sessions you connected to last, newest first.
