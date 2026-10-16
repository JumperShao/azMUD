---
summary: "Pauses the script until another script raises a signal with #SIGNAL."
syntax:
  - "#WAITSIGNAL signal [timeout [{match-commands} [{timeout-commands}]]]"
categories: [Control, Threads]
related: ["#SIGNAL", "#WAITFOR", "#WAIT", "#WAITTHREAD", "#THREAD"]
---

Signals let threads tell each other that something has happened. One script waits with `#WAITSIGNAL`, another sets the signal
with [[#SIGNAL]], and the first carries on.

## Parameters

| Parameter | Description |
|---|---|
| `signal` | The name of the signal. |
| `timeout` | Optional. Milliseconds to wait. Without it the script waits for ever. |
| `match-commands` | Optional. Commands to run when the signal arrives. |
| `timeout-commands` | Optional. Commands to run on timeout. Without them the rest of the script is cancelled. |

## Details

- If the signal is already set when `#WAITSIGNAL` runs, the script does not wait.
- All scripts that wait for the same signal are released when it is set.

## Examples

```
#THREAD healer {#WAITSIGNAL hurt;cast heal}
#SIGNAL hurt
```
The thread waits until `#SIGNAL hurt`, then casts a heal.
