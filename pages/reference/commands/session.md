---
summary: "Opens a new session, from a saved session or from a host and port."
syntax:
  - "#SESSION name"
  - "#SESSION host port"
categories: [Session]
related: ["#CONNECT", "#DISCONNECT", "#ALL", "#NAME", "#EXECWIN"]
---

`#SESSION` opens another session next to the current one. Use it in an alias to start your
characters, or to open a connection without a saved session.

## Parameters

| Parameter | Description |
|---|---|
| `name` | A saved session: its name, or the name of its character. It is opened with its own settings, and its password if it has one saved. |
| `host` | With a port: the address (name or IP) of the MUD. |
| `port` | The port to connect to. |

## Details

- With one argument, `name` must be a session you have saved. If none has that name, an error is shown.
- With two arguments a new session is made for that host and port, without a saved profile of its own.
- A saved session that asks for a password when it opens still does, so a script cannot get past that.
- `#SES host port 1` (any third argument) connects the current window instead of opening a new one. A session ID with a third argument still opens a new window.
- Where the user interface cannot open a session, `#SESSION host port` connects the current session instead.

## Examples

```
#SESSION Zugg
```
Opens the saved session called `Zugg` (or the one whose character is Zugg).

```
#SESSION jitter.rahul.net 6666
```
Opens a session to that address and port.

```
#ALIAS alts {#SESSION Fighter;#SESSION Healer}
```
An alias that opens two saved sessions.

## Differences from cMUD

- In cMUD a third argument opens the session in the current window. In azMUD that works with a host and port; a session ID with a third argument still opens a new window.
