---
summary: "Connects the session to its MUD again, dropping the connection first if it is open."
syntax:
  - "#CONNECT"
categories: [Session]
related: ["#DISCONNECT", "#CHARACTER", "#SESSION"]
---

`#CONNECT` reconnects the current session to the host and port set in its settings. If you are connected, the
connection is closed and opened again.

## Examples

```
#CONNECT
```
Reconnects.

```
#TRIGGER {^Connection closed} {#ALARM {+10} {#CONNECT}}
```
Reconnects ten seconds after the MUD drops the connection.
