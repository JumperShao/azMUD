---
summary: Returns the ID number of the current thread, or of a thread you name.
syntax:
  - "%threadid([name])"
categories: [Control, Misc]
related: ["%threadname", "#THREAD", "#WAIT", "#STOP", "%section"]
---

Scripts run in threads. A new thread starts for [[#THREAD]], and for script that uses `#WAIT`, `#WAITFOR` or
`#WAITSIGNAL` and has to wait. Each thread has an ID number and can have a name. `%threadid` gives you the ID.

## Parameters

| Parameter | Description |
|---|---|
| `name` | Optional. A thread's name or number. Without it, the current thread's ID is returned. |

## Details

- Without an argument, returns the ID of the thread that runs the script, or `0` when it is not in a thread.
- With a name, returns that thread's ID, or an empty value when no thread has that name.

## Examples

```
#SHOW %threadid()
```
Shows the ID of the running thread.

```
#IF (%null(%threadid(Healer))) {#THREAD Healer {...}}
```
Starts the `Healer` thread only if it is not already running.

## Differences from cMUD

- None.
