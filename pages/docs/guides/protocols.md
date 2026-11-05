# Protocols

Many MUDs send more than text. They send data your client can use (your hit points, the room you are in), pictures and
clickable links, sounds, and compressed text. azMUD understands the common protocols and hands the data to your scripts.

Most of these are negotiated automatically when you connect. Switches for them are in **Preferences › Session ›
Emulation** (telnet options, per session with an All sessions default, from the next connection), **Preferences ›
Protocols › GMCP**, **Preferences › MXP** and **Preferences › MSP**.

| Protocol | What it gives you | azMUD |
|---|---|---|
| GMCP | JSON data from the MUD: vitals, room, chat channels | Supported; read with `%gmcp`, triggers and events |
| MXP | Colours, links, images, windows, status gauges | Supported; Pueblo in part |
| MSDP | Variables from the MUD | Supported; `onMSDP` event |
| MSSP | The MUD's status data | Supported; `onMSSP` event |
| MSP | Sounds and music | Supported |
| MCCP v1, v2 and v3 | Compressed text | Supported |
| NAWS, TTYPE, MTTS, MNES, CHARSET, EOR/GA | Window size, terminal type, character set, prompts | Supported |
| MCP 2.1 | Editing text in an editor window | The `simpleedit` package |
| ATCP | The old IRE protocol | Not supported; its data can be read with a telnet trigger |

## GMCP

GMCP (the Generic MUD Communication Protocol) sends messages such as `Char.Vitals {"hp":120,"maxhp":150}` outside the
text. It is on by default. **Preferences › Protocols › GMCP** has the switch ("GMCP Emulation").

### The handshake

When the MUD offers GMCP, azMUD accepts, sends `Core.Hello` with its name and version, then `Core.Supports.Set` with the
packages it understands: `Char`, `Char.Items`, `Char.Skills`, `Comm`, `Comm.Channel`, `Room`, `Group` and `Client.Media`.
The **Protocols › GMCP** page lets you add packages your MUD wants (`IRE.Composer 1`) or leave one out. From a script,
[[#SENDGMCP]] sends anything, for example:

```
#SENDGMCP Core.Supports.Add {IRE.Rift 1}
#SENDGMCP Char.Items.Inv
#SENDGMCP Char.Skills.Get {group=elemancy|name=firelash}
```

A GMCP trigger on `core.hello` with **Trigger on prompt** replaces the handshake: its script sends its own. A MUD-specific
request, such as asking for your inventory, goes in a trigger on `core.hello` without that option, which fires after the
handshake.

### Read GMCP in scripts

Every message is stored in a table you read as `%gmcp.package.message.key`. Names are not case sensitive, and a key that
does not exist is empty:

```
#SHOW %gmcp.Room.Info.name
#SHOW HP: %gmcp.Char.Vitals.hp of %gmcp.Char.Vitals.maxhp
hp = %gmcp.char.vitals.hp
```

See [[%gmcp]] for the full syntax. New messages are **merged** with what was stored: the keys sent replace the old values,
and keys left out stay. The table is empty after you connect. [[%gmcp_errors]] holds the raw text of a message that was
not valid JSON.

Objects become records, which you can walk with [[#FORALL]]:

```
#FORALL %gmcp.char.items.list.items {#SHOW %i.name}
```

### React to GMCP

There are three ways to run a script when a message arrives.

**An event.** `onGMCP` receives the package name and the JSON. `gmcp.<Package>` is an event for one package (the name
matches in any case). See [events](events.md).

```
#EVENT gmcp.Char.Vitals {hp = %gmcp.char.vitals.hp;maxhp = %gmcp.char.vitals.maxhp}
#EVENT onGMCP {#SHOW Got %1}
```

**A trigger.** In the [package editor](package-editor.md), set a trigger's type to **Gmcp**. The pattern is matched against
the package name, such as `Room.Info`. In the script, `%gmcp.module`, `%gmcp.package`, `%gmcp.message`, `%gmcp.data` (after
the merge) and `%gmcp.olddata` describe the message, and `%0` is the JSON as received. **Trigger on prompt** makes it fire
before azMUD itself handles the message.

```
#TRIGGER {^Room\.Info$} {#SHOW You are in %gmcp.room.info.name} "" "gmcp|regex"
```

**Gauges and status.** Gauges and status items can use `%gmcp...` expressions (see [windows and gauges](windows.md)).
On **Protocols › GMCP**, you can have azMUD draw a gauge for every `hp`/`maxhp`-style pair in `Char.Vitals`, or bind
gauges to any GMCP paths, one per line: `HP = char.vitals.hp / char.maxstats.maxhp`.

### Other things GMCP does

- **Chat to a window.** The option to route `Comm.Channel.Text` to a named window shows each message there; put
  `{channel}` in the window's name for one window per channel.
- **Media.** `Client.Media` messages play sounds and music through azMUD's sound system.
- **Room data for the mapper.** The **GMCP room data** tab tells the mapper which message holds your room (`Room.Info` by
  default). See the [mapper guide](../mapper/index.md).
- **The inspector.** The **GMCP** tab of the **Script Debugger** (**Tools › Script Debugger**) lists the packages received,
  their stored data, and what the server was told you support.

## MXP

MXP (the MUD eXtension Protocol) lets a MUD send markup: colours and styles, clickable links, images, and text for a
window. azMUD starts MXP when the MUD offers it, and shows what it understands. Text is never lost: a tag azMUD does not know
is shown as it was sent.

- **Links.** A `<send>` link runs its first command when clicked. A right-click shows all of its commands as a menu.
  Hovering shows the hint. `prompt` puts the command on the command line instead of sending it.
- **Images.** `<IMAGE>` shows an inline image, taken from the session's `images` folder or downloaded from the MUD's URL if
  **Allow Image downloads** is on (**Preferences › MXP › MXP/HTML Options**). An image map in a link sends the click's position.
- **Windows.** `<DEST>` text and `<FRAME>` frames become named windows (see [windows](windows.md)). `<RELOCATE>` asks before
  moving you to another server.
- **Status.** `<GAUGE>` and `<STAT>` add gauges and items to the status bar.
- **Variables.** `<VAR>`, `PUBLISH`ed entities and elements with `FLAG="set x"` are stored as variables.
- **Triggers.** A closed MXP element can fire a trigger of type **Mxp** (see [[#MXPTRIG]]). `%mxp` has the tag's
  attributes, and `%mud` the entities the MUD defined.

**Preferences › MXP** (MXP/HTML Options, MXP Elements, MXP Tags) has the switches: underlined links, commands in links,
downloading images, showing the tags for debugging, and what to do with the MUD's line tags (gag, colour, a window, or
off). The **MXP** tab of the Script Debugger lists the MUD's elements and entities, each with a check box to switch it off.

[[#MXP]] shows text as MXP, secure tags included. Pueblo, a similar markup, is switched on when the MUD announces it
(the Pueblo options are on **Preferences › Session › Emulation** and the MXP page), or with [[#PUEBLO]]; azMUD reads its links, images and colours, but not its HTML
layout.

## MSDP and MSSP

MSDP sends variables from the MUD as the game changes them, and MSSP sends the MUD's own description (name, players,
uptime). Their switches are in **Preferences › Session › Emulation**, and both are off by default. azMUD raises `onMSDP` with the variable's name
and its value as JSON, and `onMSSP` when the data arrives:

```
#EVENT onMSDP {#SHOW %1 is now %2}
```

## MSP and sounds

MSP sounds and music (`!!SOUND(...)` and `!!MUSIC(...)` in the text, or MXP `<SOUND>` and `<MUSIC>`) play through azMUD. Sound
files are looked for in the session's `sounds` folder, and downloaded if the preference allows. **Preferences › MSP** has
the switches: MSP on or off, echoing the MSP text, inline MSP, downloads and a default URL. **Options › MSP Sounds…** lists
the sounds the MUD has asked for, each with its file, a Play button, and switches to turn one sound or a class of sounds
off. Sounds you start from a script use [[#PLAY]], [[#BEEP]] and [[#MEDIA]].

## Compression and the connection

**MCCP** (versions 1, 2 and 3) compresses text from the MUD, and from you with version 3. It is switched in **Preferences › Session › Emulation** ("Compression (MCCP)"); **Tools › Statistics…** shows how many bytes it saved.

Besides these, azMUD handles **NAWS** (it tells the MUD your window size), **TTYPE** and **MTTS** (it reports itself as `AZMUD`,
then `XTERM-256COLOR`, then the MTTS capability flags), **MNES** (it answers `NEW-ENVIRON` requests with client name, version,
terminal type, MTTS and character set), **CHARSET** negotiation, and **EOR/GA** end-of-prompt marks. If you switch **Telnet
Options** off, azMUD does no negotiation at all and so none of these run.

**ATCP**, the old protocol of Iron Realms games, is not supported, because those games use GMCP. If a MUD still sends it,
a trigger with type **Telnet** and the option number as its parameter reads the data, and azMUD agrees to the option for
you:

```
#TRIGGER {Char.Name (%w)} {#VAR CharName %1} "" {telnet|param=200}
```

[[#SENDSB]] sends a raw telnet subnegotiation for protocols azMUD has no built-in support for.

## Seeing what is going on

The **Script Debugger** shows the raw data and telnet negotiation by name (`telnet: GMCP (201) on, done by the MUD`), so
you can see what the MUD and azMUD agreed. Passwords are never shown. [[#DEBUGFILE]] writes the same to files.
