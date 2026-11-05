---
summary: "Locks azMUD until you enter a password."
syntax:
  - "#AFK [password]"
categories: [Session, User interface]
related: ["#ALL", "#DISCONNECT"]
---

`#AFK` covers the window with a lock screen. The MUD connection and your triggers keep running. Nothing can be done in
azMUD until the password is entered.

## Parameters

| Parameter | Description |
|---|---|
| `password` | Optional. The password that unlocks azMUD. If you leave it out, a box asks you to type one first. An empty answer does nothing. |

## Details

- The command waits until the lock is released. If you close the password box, the running script is stopped.
- It needs azMUD's window. It does nothing when no window is available.

## Examples

```
#AFK
```
Asks for a password, then locks.

```
#AFK test
```
Locks at once. Typing `test` unlocks.
