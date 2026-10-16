---
summary: "Sets or clears a named signal that threads can wait for."
syntax:
  - "#SIGNAL"
  - "#SIGNAL name [value]"
categories: [Threads]
related: ["#WAITSIGNAL", "#THREAD", "#SECTION", "#WAIT"]
---

Signals let threads wait for each other. One thread waits with [[#WAITSIGNAL]]; another sets the signal with `#SIGNAL`
and the waiting thread carries on.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The signal. It is created the first time it is used. |
| `value` | Optional. `0` clears the signal. Missing or any other value sets it. |

## Details

- Setting a signal wakes every thread waiting for it.
- With no arguments, the current signals are listed with `1` for set and `0` for clear.

## Examples

```
#SIGNAL ready
```
Sets the signal `ready`.

```
#SIGNAL ready 0
```
Clears it again.

## Differences from cMUD

None.
