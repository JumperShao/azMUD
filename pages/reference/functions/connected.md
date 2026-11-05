---
summary: Tells whether the session is connected to the MUD.
syntax:
  - "%connected"
categories: [Sessions, Misc]
related: ["#CONNECT", "#DISCONNECT", "%ctime"]
---

`%connected` is 1 while the session has a connection to the MUD, and 0 when it does not.

## Details

- Returns 1 or 0.
- It looks at the session the script runs in.

## Examples

```
#IF (%connected) {look} {#SHOW Not connected}
```
Sends `look` only when there is a connection.

## Differences from cMUD

- `%connected` is azMUD's own function; cMUD has no function for it.
