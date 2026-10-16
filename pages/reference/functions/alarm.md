---
summary: Returns the time left before an alarm fires, and can change it.
syntax:
  - "%alarm(alarm [, milliseconds])"
categories: [Triggers, Time]
related: ["#ALARM", "%trigger", "%state"]
---

`%alarm` reports how long is left until an alarm (a timed trigger made with [[#ALARM]]) next fires. With a second
argument it also changes the time left.

## Parameters

| Parameter | Description |
|---|---|
| `alarm` | The alarm's ID (its name) or its time pattern, such as `+3` or `*4`. |
| `milliseconds` | Optional. The new time left, in milliseconds. |

## Details

- Returns the milliseconds left until the alarm fires.
- Returns -1 when there is no such alarm, or when the alarm is not running (for example, it is disabled).
- With `milliseconds`, the alarm fires after that long instead of at its usual time. This changes only the current
  wait: once the alarm has fired it goes back to its own pattern. To change the pattern for good, use [[#ALARM]].
- Alarms are found by name first, then by exact pattern text.

## Examples

```
#ALARM example {+3} {#ECHO Fired.}
#ALARM {+2} {#SHOW ID:%alarm(example) Pattern:%alarm("+3")}
```
Two seconds later, both calls show about 1000, the time left in milliseconds.

```
#ALARM adjust {*4} {#ECHO tick}
#CALL %alarm(adjust,1000)
```
Makes the alarm fire in one second instead of waiting for the next multiple of four.
