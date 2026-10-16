---
summary: "Pauses the script for a number of milliseconds, while everything else carries on."
syntax:
  - "#WAIT [milliseconds]"
categories: [Control, Threads]
related: ["#WAITFOR", "#WAITSIGNAL", "#WAITTHREAD", "#ALARM", "#THREAD", "#SECTION", "#LOOP"]
---

`#WAIT` makes the rest of the script wait. It is the simple way to space out commands: attack, wait two seconds, attack
again.

## Parameters

| Parameter | Description |
|---|---|
| `milliseconds` | How long to wait; 1000 is one second. Without a value the script only gives way for an instant. |

## Details

- A script that waits runs as its own thread. The MUD's text and your other triggers and aliases keep working during the wait,
  and the rest of the script runs in parallel with them.
- Because other scripts run meanwhile, two scripts that wait and then change the same variable can finish in either order.
  Protect shared state with [[#SECTION]], or use [[#ALARM]], which has no such problem.
- A trigger with the `notrig` option keeps other triggers off only until its script first waits. During and after the
  wait, other triggers fire as usual.
- [[#STOP]] stops a waiting thread, and [[#SUSPEND]] pauses it.

## Examples

```
#WAIT 2000;kill citizen
```
Waits two seconds, then attacks.

```
#LOOP 10 {kill %{i}.bear;#WAIT 5000}
```
Attacks ten bears, five seconds apart.

## Differences from cMUD

- In cMUD, a trigger without *Trigger on Trigger* (`notrig`) that waits keeps the other triggers off for the whole wait.
  In aMUD they are off only until the wait starts.
