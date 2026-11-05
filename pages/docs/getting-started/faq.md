# FAQ and troubleshooting

## Connecting

### azMUD will not connect

Check these in order:

1. **The details.** Open the sessions list, select the session, and check the **Host** and **Port**.
2. **Lookup and Ping.** Beside the host are two buttons. **Lookup** shows the addresses the name resolves to, and **Ping** times a connection to the host and port. When either fails, the answer says why. A refused connection usually means the wrong port, or a MUD that is down. A timeout points at a firewall or at the network.
3. **TLS.** If the MUD's encrypted port is the one you are using, switch on "Connect with TLS (encrypted)" in **Preferences › Network › Connection**. If it is a plain port, leave it off. Mixing them up shows as a connection that opens and then closes, or as unreadable text.
4. **A proxy.** If you are behind a proxy, set it up in **Preferences › Network › Proxy server** (SOCKS4, SOCKS5 or a telnet proxy).
5. **Slow servers.** The connect timeout is 30 seconds by default. Change it in **Preferences › Network › Connection**.

### The text is garbled, or accents look wrong

Change **Encoding** in the session's details. Most MUDs use UTF-8; some older ones use Latin-1.

### azMUD keeps reconnecting, or does not reconnect

Automatic reconnect is on by default, up to 20 tries. It never starts after **Disconnect**, and not when your last command was a quit command (`quit`, `logout` or `logoff` by default). To switch it off, untick **Auto reconnect** in **Preferences › Network › Connection**. See [Your first session](first-session.md#disconnecting-and-reconnecting).

### Auto-login typed my password into the game

It should not: auto-login switches itself off after you have typed five command lines. If a MUD's prompts are unusual, open **Options › Set Up Auto-Login…** and check the prompt patterns it will answer. If your password reached the MUD as a command, change it and tell the project.

### macOS says azMUD cannot be opened, or asks about the Keychain

Unsigned builds are blocked by Gatekeeper at first. See [Installing](installing.md#macos). The Keychain asks when it does not recognise the app reading a saved password; the default setting avoids this. See [Passwords and the Keychain](first-session.md#passwords-and-the-keychain).

## Using azMUD

### The mapper does not follow me

Work through these:

1. **Is there a map?** The session needs a map file. Check **Map file** in the session's details, or use **Tools › Map › Open Map…** or **New Map…**.
2. **Is the map showing, and in the right mode?** **Tools › AutoMapper** shows the map panel. The mapper's mode (in the map panel's **File** menu) must be **Follow**, or **Map** to draw as you go, not **Off**.
3. **Does azMUD know where you are?** Many MUDs send room data over GMCP, and azMUD uses it. For a MUD that does not, azMUD reads the room's name, description and exits from the text. Use the mapper's configuration wizard (**New Configuration…** or **Reconfigure…** in the map panel's **Config** menu) to mark the room name in a sample of the MUD's output.
4. **Is it the right map?** The map has to hold the room you are standing in. If you are somewhere new, switch to **Map** mode to add it.

If you cannot change the map by hand, switch on **Edit map** (**Tools › Map › Map Edit Mode**). Changes to rooms, exits and zones need it; scripts cannot change a locked map either, except to switch portals on and off. See the [Mapper](../mapper/index.md) section.

### A script behaves differently from cMUD

Most scripts run unchanged, but a few things can differ.

- **Run the checker.** **Tools › Check Scripts…** parses every script and pattern in the session and its packages, and lists errors and zMUD-only constructs, with line and column. Double-click an entry to jump to it.
- **Check the special characters.** If a package changed `#`, `;` or `@`, look at **Preferences › Scripting › Special Characters** for the session.
- **Check parsing.** **Options › Parse** (++ctrl+r++) turns parsing off. With it off, nothing you type is a command. A "No parse" badge shows when it is off.
- **Check the load order.** Packages load in the order of the session's package list. Settings of the same name in two packages are resolved by that order. Change it with ▲ and ▼ in the package editor's **Packages ▾** menu.
- **Smart command line.** A typed line that does not parse and does not start with a command or an alias goes to the MUD as typed, as cMUD 3 does. If you would rather see the error, switch off the smart command line in **Preferences › User Interface › Command line**.
- **zMUD scripts.** zMUD syntax differs from cMUD's in places. Use the conversion offered by **File › Import from zMUD or cMUD…** and read its Compatibility Report. See [Coming from cMUD or zMUD](importing.md).
- **The debugger.** **Tools › Script Debugger** shows what a script does as it runs.

If it still differs, [report it](#how-do-i-report-a-bug) with the script. These differences are bugs, and we want to know about them.

### The keys do not do what cMUD's did

On macOS the shortcuts use ++cmd++ where Windows and Linux use ++ctrl++. On Windows and Linux, ++ctrl+r++ and ++ctrl+k++ belong to the command line (parsing, and a syntax check), so Reconnect is ++ctrl+shift+r++ and Empty Scrollback is ++ctrl+j++. Macros you define come before azMUD's own shortcuts: while a macro uses a key, the menu shortcut on that key is switched off ("Macros override menu shortcuts" in **Preferences › User Interface › Command line**, on by default).

### My panes have gone missing, or the window is a mess

Choose **Layout › Reset Layout**. It puts the open panes back where they belong. Anything you have closed can be opened again from **Layout › Panels**.

### How do I log a session?

- **File › Log** switches the default log on and off.
- **File › New Log…** starts a log in a file you choose, and **Append Log…** adds to an existing one. **Close Log** ends it.
- The file's extension chooses the format: plain text, ANSI colours, or HTML.
- **File › Save Buffer…** writes what is in the scrollback right now.
- **File › View Log…** opens a log in colour in its own window, with Find.

What goes into a log, such as commands, colours and timestamps, is set in **Preferences › Session › Logging**.

### How do I get a clean start?

Quit azMUD, and rename your settings folder (`~/.azMUD` on macOS, `%USERPROFILE%\.azMUD` on Windows; on Linux, the `azmud` folders under `~/.local/share` and `~/.config`) to something else, for example `.azMUD-old`. azMUD makes a fresh one. Copy session folders back from the old one when you want them. To reset only the program's preferences, rename `azMUD.json` inside it.

## Logs and crash reports

### Where are the logs and crash reports?

Crash and error logs are in the `crash` folder: `~/.azMUD/crash` on macOS, `%USERPROFILE%\.azMUD\crash` on Windows, `~/.local/state/azmud/crash` on Linux. azMUD keeps the 20 newest.

| File | What it is |
|---|---|
| `crash-<time>.log` | An unhandled exception that ended azMUD: the error with its stack, the version, the operating system and the memory use |
| `errors-<time>.log` | Errors that did not end azMUD. The active tab shows a red line with the log's path. |

If azMUD ends in a way that leaves no log (it was killed, ran out of memory, or crashed in native code), the next launch tells you that it "did not shut down normally", and what it knows: when it was last seen running, and how much memory it was using.

Session logs (the ones you start yourself) are in the session's `logs` folder, inside `sessions/<session>/`.

## Reporting a problem

### How do I report a bug?

Open an issue on the project's GitHub page, at [github.com/peter-dolkens/azMUD](https://github.com/peter-dolkens/azMUD). The more of this you include, the faster it can be fixed:

- **What you did, what you expected, and what happened.** The shortest steps that show the problem are best.
- **Your version and system.** The version is in the About box (it looks like `0.2.6 (1a2b3c4)`, the version and the commit): **azMUD › About azMUD** on macOS, **Help › About azMUD** on Windows and Linux. Say which operating system you use.
- **The crash log**, if there is one. Attach the newest file from the `crash` folder.
- **A script or trigger that misbehaves**, as text, with a line or two of the MUD output that it ran on.
- **For an import problem**, the Compatibility Report from the import (**Copy** or **Save…** in its window), and, if you can share it, the file you imported.

!!! warning "Keep private things out of reports"
    Passwords are never in the files azMUD writes, but a log or a script may contain your character's name or other private text. Read what you attach before you post it.

### Is there a way to ask for a feature?

Yes: open an issue the same way. Say what you do in cMUD or zMUD, or what you want to do, and what is missing.
