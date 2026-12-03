# Events

An event handler is a script that runs when something happens: you connect, you enter a room, a walk ends, a GMCP message
arrives. azMUD raises these events for you, and your own scripts can raise events of their own to tell other scripts that
something happened. Events replace zMUD's special aliases such as `atconnect`.

Several handlers can listen to the same event, in different classes or packages, and all of them run.

## Make an event handler

In the [package editor](package-editor.md), choose **New ▾ › Event handler**. Type the **Event** name (the hint shows
`onConnect, onRoomEnter, gmcp.Char.Vitals…`), optionally an ID and the parameter names, and write the script.

![An onRoomEnter event with its parameters](../images/shots/editor-event.png){ .shot }

*An event handler for `onRoomEnter`.*

From a script, use [[#EVENT]]:

```
#EVENT onConnect {#ECHO Connected to %2}
#EVENT OnKill($target) {#SAY You killed $target}
```

Event names are not case sensitive. Defining a handler again with the same name in the same class replaces its commands; the same name in another class
makes a second handler.
[[#UNEVENT]] removes a handler, and `#EVENT` with no arguments lists them.

## Arguments

An event's arguments arrive as `%1`, `%2` and so on, `%-1` and `%params` for all of them, and as named parameters if you
declared them in the **Params** box or after the name: `OnKill($target)`.

## Events azMUD raises

| Event | When it is raised, and its arguments |
|---|---|
| `onLoad` | The session is first loaded. |
| `onConnect` | The session connects. Arguments: the session name, the host name, and `1` for a reconnect or `0`. |
| `onDisconnect` | The session disconnects. Argument: the reason. |
| `onExit` | The session window closes. |
| `onRoomEnter` | The mapper moves into a room, after the room's own scripts. Argument: the room. |
| `onRoomCreate` | The mapper creates a room. Argument: the room. |
| `onZoneEnter` | The mapper enters another zone. Arguments: the zone and the zone before it. |
| `onRoomWalk` | A walk reaches a room on its way. Argument: the room. |
| `onWalkEnd` | A walk arrives. Argument: the destination room. |
| `onWalkMaze` | A walk stops at a maze. |
| `onWalkPause` | A walk pauses in a room marked *Pause when speedwalking*. |
| `onWalkResume` | A paused walk goes on. |
| `onTickWarning` | The tick timer is about to tick (5 seconds before, by default). |
| `onTick` | The tick timer ticks. |
| `onGMCP` | A GMCP message arrives. Arguments: the package name and its JSON data. |
| `gmcp.<Package>` | The same message, as an event named after the package: `gmcp.Char.Vitals`. |
| `onMSDP` | An MSDP variable changes. Arguments: the variable and its value as JSON. |
| `onMSSP` | The server sends its MSSP data. |
| `onGA` | The server sends a Telnet **GA** (Go Ahead) command: the prompt is complete. No arguments. IAC EOR does not raise it. |

The room argument of the mapper events is the room's key (or its number, depending on the map's room mode). The mapper
events are described in the [mapper guide](../mapper/index.md). `onGMCP`, `gmcp.<Package>`, `onMSDP`, `onMSSP`,
`onGA`, `onZoneEnter` and the three `onWalk…` events beyond `onWalkEnd` are azMUD's own additions: cMUD does not have them.

!!! note "Maze and pause walks"
    A walk that stops at a maze or pauses in a Pause room waits for you. It continues with [[#STEP]] (or
    `%walkactive(1)`), which raises `onWalkResume`. [[#STOP]] makes the mapper forget the walk.

## Examples

Start your usual classes and say hello every time you connect:

```
#EVENT onConnect {#CLASS Automapper 1;#CLASS combat 1;#SHOW Welcome back}
```

Warn yourself before the tick:

```
#TIMER 1
#EVENT onTickWarning {#SAY Tick in 5 seconds}
```

Use a room to do something on arrival:

```
#EVENT onRoomEnter {#IF (%1 = 1234) {buy bread}}
```

Do something when a walk arrives:

```
#EVENT onWalkEnd {#SHOW Arrived;look}
```

Keep a health variable up to date from GMCP (see [protocols](protocols.md)):

```
#EVENT gmcp.Char.Vitals {#VAR hp %gmcp.char.vitals.hp}
```

## Your own events

[[#RAISEEVENT]] fires an event by name. Anything after the name goes to the handlers as arguments. Use it to separate
what happened from what to do about it:

```
#EVENT OnLowHealth {cast 'heal'} healing
#EVENT OnLowHealth {#SAY Health is low} alerts
#TRIGGER {^<(%d)hp} {#IF (%1 < 100) {#RAISEEVENT OnLowHealth %1}} "" "prompt"
```

The two handlers are in different classes (`healing` and `alerts`), so both run when the prompt trigger raises
`OnLowHealth`, and a third
package can add its own later without changing the trigger. An event with no handler does nothing.

An event with named parameters:

```
#EVENT OnKill($target) {kill $target}
#RAISEEVENT OnKill orc
```

## Tips

- An event that raises itself, directly or through others, stops at a nesting limit and shows an error rather than
  looping for ever.
- The **Script Debugger** (**Tools › Script Debugger**) shows scripts as they start and end, so you can see a handler run.
