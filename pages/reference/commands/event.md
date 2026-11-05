---
summary: "Defines an event handler, a script that runs when azMUD or your own script raises an event."
syntax:
  - "#EVENT [name[(param, ...)] {commands} [class]]"
categories: [Triggers and events, Settings]
related: ["#RAISEEVENT", "#UNEVENT", "#ALIAS", "#TRIGGER", "#TIMER"]
---

An event handler runs its commands whenever the event it is named after is raised. azMUD raises events for
connecting, disconnecting, walking, ticks and more, and your own scripts can raise events with [[#RAISEEVENT]]. Events
replace the special aliases of zMUD, such as `atconnect`.

Several handlers can exist for the same event, in different classes or modules, and all of them run. `#EVENT` with no
arguments lists the handlers you have defined.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The event name. It is not case sensitive: `onConnect` and `OnConnect` are the same event. Follow it with a parameter list in parentheses to name the arguments, as with aliases: `OnKill($target)`. |
| `commands` | The script to run when the event is raised. |
| `class` | Optional. The class to put the handler in. Without it, the handler goes in the current class. |

## Details

- The arguments of the event arrive in `%1`, `%2` and so on, in `%-1` and `%params`, and in the named parameters you
  declared.
- Defining an event again with the same name in the same class replaces that handler's commands. The same name in
  another class makes a second handler.
- Handlers in a disabled class do not run.
- Remove a handler with [[#UNEVENT]].

Events that azMUD raises itself:

| Event | When it is raised, and its arguments |
|---|---|
| `onConnect` | The session connects. Arguments: the session name, the host name, and `1` for a reconnect or `0`. |
| `onDisconnect` | The session disconnects. Argument: the reason. |
| `onExit` | The session window closes. |
| `onLoad` | The session is first loaded. |
| `onRoomEnter` | The mapper moves into a room. Argument: the room. |
| `onRoomCreate` | The mapper creates a room. Argument: the room. |
| `onZoneEnter` | The mapper enters another zone. Arguments: the zone and the zone before it. |
| `onRoomWalk` | A walk reaches a room on its way. Argument: the room. |
| `onWalkEnd` | A walk arrives. Argument: the destination room. |
| `onWalkPause`, `onWalkResume`, `onWalkMaze` | A walk pauses in a Pause room, goes on, or stops at a maze. |
| `onTickWarning`, `onTick` | The tick timer is about to tick, or ticks. |
| `onGMCP` | A GMCP message arrives. Arguments: the package name and its JSON data. |
| `gmcp.Package` | A GMCP message of that package arrives, for example `gmcp.Char.Vitals`. Same arguments as `onGMCP`. |
| `onMSDP` | An MSDP variable changes. Arguments: the variable and its value as JSON. |
| `onMSSP` | The server sends its MSSP data. |

## Examples

```
#EVENT MyEvent {#SHOW MyEvent: %1}
#RAISEEVENT MyEvent "test"
```
Defines an event and raises it. Shows `MyEvent: test`.

```
#EVENT OnKill($target) {kill $target}
```
An event with a named parameter. `#RAISEEVENT OnKill orc` sends `kill orc`.

```
#EVENT onConnect {#ECHO Connected to %2}
```
Runs on every connect, with the host name as its second argument.

## Differences from cMUD

- azMUD raises the extra events `onZoneEnter`, `onWalkPause`, `onWalkResume`, `onWalkMaze`, `onGMCP`, `gmcp.Package`,
  `onMSDP` and `onMSSP`.
