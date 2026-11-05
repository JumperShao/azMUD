---
summary: "Runs commands at a given time of day, every so often, or once after a delay."
syntax:
  - "#ALARM [id] {timepattern} {commands} [class]"
  - "#ALARM id {timepattern}"
categories: [Triggers and events]
related: ["#TRIGGER", "#SUSPEND", "#RESUME", "%alarm", "#WAIT"]
---

An alarm is a trigger that fires on time instead of on text from the MUD. Use it for repeating chores (save every
half hour), for something at a fixed hour, or for a delayed command (`+5` for in five seconds).

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. A name for the alarm. With the same id again, the alarm is changed instead of a new one made. |
| `timepattern` | When to fire: `hours:minutes:seconds`. See below. |
| `commands` | The commands to run. |
| `class` | Optional. The class to create the alarm in. The default is the current class. |

## Details

**The time pattern.** Hours and minutes are optional. A field that is missing counts as `*`.

- A plain number matches that value only: `30` fires at 30 seconds past every minute, and `10:30` at 10 minutes 30
  seconds past every hour.
- `*` matches any value.
- `*10` matches every multiple of 10 (10, 20, 30...).
- A leading `-` counts time since you connected instead of the clock: `-30:00` fires every 30 minutes of connect time.
  These alarms run only while you are connected.
- A leading `+` makes a one-time alarm. It runs once and deletes itself: `+5` is in five seconds, `+1:30` in a minute
  and a half. It cannot contain `*`.
- Seconds can have decimals. A repeating alarm cannot fire more often than every half second (`0.501` is the fastest).
  One-time alarms have no such limit.

**Other behaviour**

- `#ALARM id {timepattern}` with no commands changes the time pattern of the existing alarm with that id. The alarm
  must exist.
- Variables and functions in the pattern are expanded when the alarm is created. `#ALARM {+@wait} {...}` uses the value
  `@wait` has at that moment.
- Alarms can be paused and resumed with [[#SUSPEND]] and [[#RESUME]]. [[%alarm]] reads or changes an alarm.
- With no arguments, `#ALARM` lists the alarms.
- `#TRIGGER {pattern} {commands} {alarm}` is another way to make the same thing.

## Examples

```
#ALARM {-30:00} {save}
```
Sends `save` every 30 minutes of connect time.

```
#ALARM {3:00:00} {gossip "Why aren't you sleeping?"}
```
Fires at 3 am by your computer's clock.

```
#ALARM {+5} {save}
```
Sends `save` once, five seconds from now.

```
#ALARM example {*5} {#ECHO example}
#ALARM example {+3}
```
The first line makes an alarm that fires every 5 seconds; the second changes it to a one-time alarm in 3 seconds.

## Differences from cMUD

- cMUD shows the time pattern unexpanded and expands it internally. azMUD expands variables in the pattern once, when the
  alarm is created, and stores the result. To change the time later, use [[%alarm]] or `#ALARM id {timepattern}`.
