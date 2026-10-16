---
summary: "Pauses the script until another thread has finished or has been suspended."
syntax:
  - "#WAITTHREAD thread [finish|suspend] [timeout]"
categories: [Control, Threads]
related: ["#THREAD", "#SUSPEND", "#WAIT", "#WAITFOR", "#WAITSIGNAL", "#STOP"]
---

`#WAITTHREAD` is for scripts that need another thread's work to be done first.

## Parameters

| Parameter | Description |
|---|---|
| `thread` | The name or number of the thread. |
| `finish` or `suspend` | Optional. `finish` (the default) waits until the thread ends. `suspend` waits until it is suspended or is itself waiting. |
| `timeout` | Optional. Milliseconds to wait. Without it the script waits for ever. If time runs out, the rest of the script is cancelled. |

## Details

- If the thread does not exist, or has ended already, the script does not wait.

## Examples

```
#THREAD walker {#WALK temple}
#WAITTHREAD walker
cast 'bless'
```
Starts a thread, waits until it has ended, then goes on.
