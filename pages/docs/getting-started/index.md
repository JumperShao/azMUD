# Getting started

azMUD is a MUD client for macOS, Windows and Linux. It is the successor to cMUD and zMUD: it reads their packages, session folders and maps, and it runs their zScript scripts as they are. It also has Lua built in, so you can script in either language.

## Who it is for

- **cMUD and zMUD players** who want their aliases, triggers, macros, buttons and maps on a Mac or a Linux machine, or on a current version of Windows, without rewriting anything.
- **New MUD players** who want a client with a mapper, a package editor with wizards, split scrollback and a real command line from the first day.
- **Script writers** who want zScript's depth together with Lua and a debugger.

azMUD speaks telnet with the protocols MUDs use: MCCP compression, GMCP, MXP, MSP, NAWS, terminal type and the rest, negotiated with the MUD without any setup. MSDP and MSSP are there too (switch them on in **Preferences › Session › Emulation**), and TLS for MUDs with an encrypted port.

## What is in this section

<div class="grid cards" markdown>

- **[Installing](installing.md)**

    Download azMUD, install it on macOS, Windows or Linux, and find out where your settings live.

- **[Your first session](first-session.md)**

    Create a session, connect, log in, and try the in-process loopback world.

- **[The main window](interface.md)**

    A tour of the menus, tabs, output, command line and docking panes.

- **[Sessions and characters](sessions.md)**

    Folders, several sessions at once, and sharing packages between characters.

- **[Preferences](preferences.md)**

    Fonts, colours, scripting, networking and logging, for all sessions or for one.

- **[Coming from cMUD or zMUD](importing.md)**

    Bring packages, sessions, settings and maps across, and what to expect.

- **[FAQ and troubleshooting](faq.md)**

    Connection problems, the mapper not following you, crash reports and how to report a bug.

</div>

## Where to go next

Once you are connected, these sections cover the rest:

- [Guides](../guides/index.md) for everyday tasks.
- [Mapper](../mapper/index.md) for drawing and walking maps.
- [Scripting](../scripting/index.md) for aliases, triggers and the zScript and Lua languages.
- [Tutorials](../tutorials/index.md) for step-by-step walkthroughs.
- [Reference](../reference/index.md) for every command and function.

![The main window with a session connected and the map docked on the right](../images/shots/main-window.png){ .shot }

*The main window: coloured output, the command line, and the map docked on the right.*
