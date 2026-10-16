---
summary: Returns the name of a thread, and can rename it.
syntax:
  - "%threadname([thread [, new-name]])"
categories: [Control, Misc]
related: ["%threadid", "#THREAD", "#STOP"]
---

`%threadname` reads the name of a thread, and can give it a new one. Names are what [[%threadid]] and thread commands such
as `#STOP` look threads up by.

## Parameters

| Parameter | Description |
|---|---|
| `thread` | Optional. The thread's name or ID number. Without it, the current thread is used. |
| `new-name` | Optional. The new name for the thread. |

## Details

- Returns the thread's name **before** the call. When you give a `new-name`, the function still returns the old
  name, not the new one.
- Returns an empty string when there is no such thread, or the thread has no name.

## Examples

```
#SHOW %threadname()
```
Shows the name of the running thread.

```
#CALL %threadname(, Healer)
```
Names the running thread `Healer`.

## Differences from cMUD

- None.
