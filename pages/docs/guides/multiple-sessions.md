# Several characters at once

You can have as many sessions open as you like, for example a fighter and a healer on the same MUD, or characters on
different MUDs. Each session has its own output, command line, settings, map and button bars, so what you do in one does
not touch the others unless you tell it to.

## Open more than one session

**File › Open Session…** shows your list of sessions. Connecting from it opens the session in a new tab (the empty welcome
tab is used for the first one). From a script or an alias, use [[#SESSION]]:

```
#SESSION Fighter
#SESSION jitter.rahul.net 6666
#ALIAS alts {#SESSION Fighter;#SESSION Healer}
```

A name matches a saved session by its name or its character. With a host and port, a new session opens without a saved
profile. A saved session that asks for a password still does.

**Open Offline** in the sessions list opens a session without connecting. **File › Save Session As…** saves the open tabs
as one entry in the list: connecting it opens each member in its own tab, with its own layout.

![The session list with a session selected](../images/shots/sessions.png){ .shot }

*The sessions list: select a session and connect, or open it offline.*

## Switch between sessions

- Click a tab. Each tab shows a dot for the connection, the session's window name, and an icon.
- ++ctrl+tab++ and ++ctrl+shift+tab++ move to the next and previous tab. **Window › Next Window** and **Previous Window**
  do the same, and **Window** lists the sessions by number.
- Type the session's name and a colon, and press ++tab++: `tank:` focuses the session called `tank` and clears the line.

The menus act on the active tab. Every tab keeps its own scroll position and command line text.

**Activity.** A tab's dot is brighter and its name bold while the MUD has sent text you have not seen. It is red when the
connection is gone and yellow after an automatic reconnect. On macOS the Dock icon's badge counts the sessions with new
text.

**Closing.** The tab's × closes the session and disconnects it. If the session's package editor has unsaved changes, azMUD
asks first. A session the MUD disconnected keeps its tab, so you can read the output and reconnect with **File ›
Reconnect**.

## Give each session a name

A session's window name is how other sessions find it. It starts as the session's name, and [[#NAME]] changes it:

```
#NAME tank
```

The tab then shows `tank (Fighter)`: the window name and the profile.

## Send commands to another session

Put the window name and a colon in front of a command, the **focus character** (`:`):

```
tank:rescue healer
healer:cast 'heal' tank
```

The session called `tank` runs the commands as though you had typed them there, with its own aliases and triggers. The
same colon form works from scripts, and [[#EXECWIN]] takes a window name that can come from a variable, with a list of
commands:

```
#EXECWIN tank {rescue healer;say rescued}
```

The window name can also be one of this session's named windows (see [windows](windows.md)). The focus character is on the
**Preferences › Scripting › Special Characters** page, where it can be changed or switched off. With the
**Smart command line** option on, `name:` sends to a window only while one of that name is open, so ordinary text with a
colon is not swallowed.

## Send a command to every session

[[#ALL]] runs commands in every open session, this one included:

```
#ALL {quit}
#ALIAS camp {#ALL {sleep}}
```

If azMUD cannot reach the other sessions, for example when a script runs without a window, the commands run in the current
session only.

## A group that follows its leader

A common setup is one session leading and the others copying its moves. Let the leader send fixed commands to everyone,
or give the follower sessions a trigger that reacts to what the leader says.

```
#ALIAS gn {#ALL {north}}
```

`gn` sends `north` in every session. The commands in `#ALL`'s braces are passed on as written and run in each session,
so `%1` and `@variables` in them are read in each session, not in the one that sent them.

For a follower that obeys a message, in the follower's session:

```
#TRIGGER {^Tank tells you, 'go (*)'} {#EXECUTE %1}
```

[[#EXECUTE]] runs the captured text as a command line, so `go north` makes the follower walk north.

Keep the follower triggers in a class, and switch it off in the leader's session with the class check box.

## Settings and sessions

Each session loads its own settings and packages. A package is shared: a change saved in one session reaches the others
when they load the package again. Sessions that use the same map file share the map, and it is saved when the last session
using it closes.

## Separate windows

A session tab can be torn off into a window of its own: drag the tab away from the strip, double-click it, or choose **Move
to New Window** from its right-click menu or the **Window** menu. Drag it back onto the tab strip, or choose **Merge into
Main Window**, to return it. A torn-off session keeps its layout, panels and menus. That helps when you want the healer on
one screen and the fighter on another.

## Start the same way every time

By default azMUD shows the sessions list when it starts. **Preferences › User Interface › Window options** has "Reopen the
sessions that were open when azMUD quit" (`RestoreSessions`), off by default: with it on, azMUD opens the tabs that were open when you quit, connected ones connected and the rest offline.
