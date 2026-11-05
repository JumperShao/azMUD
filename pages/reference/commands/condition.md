---
summary: "Adds a state to a trigger, which makes it a multi-state trigger."
syntax:
  - "#CONDITION [id] {pattern} {commands} [options]"
categories: [Triggers and events]
related: ["#TRIGGER", "#ACTION", "#STATE", "#SET", "#ALARM"]
---

A multi-state trigger has several steps. Only one is active at a time, and when it fires the trigger moves on to the
next. After the last, it goes back to the first. `#CONDITION` adds the next step to a trigger you have already made.

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. The id or pattern of the trigger. Without it, the trigger created last is used. |
| `pattern` | What the step looks for. In parentheses it is an expression. It may be empty for steps that do not need text. |
| `commands` | The commands to run when the step fires. |
| `options` | Optional. A list such as `Skip\|Param=5`: a step type, `Param=n` where the type needs a number, and the ordinary trigger options (`case`, `regex`, `nocr`...). |

## Details

The new state goes on the end of the trigger's list. States are numbered from 0, share the trigger's id, and each has
its own options.

Step types and what `Param` means:

| Type | Behaviour | Param |
|---|---|---|
| `Skip` | Ignores that many lines, then fires on the next line that matches. | lines to skip |
| `Wait` | Ignores text for that long, then matches. An empty pattern fires as soon as the time is up. | milliseconds |
| `LoopPat` | Fires on each of the next matches, then moves on. | number of matches |
| `LoopLines` | Fires on any match in the next lines, then moves on. An empty pattern matches every line. | number of lines |
| `LoopExp` | The pattern is an expression, tested on every line. Fires while it is true, up to a limit. | most times to fire |
| `Dur` | Fires for each matching line that arrives within the time. | milliseconds |
| `Within` | Fires if the pattern arrives within that many lines. Otherwise the trigger goes back to the first state. | number of lines |
| `ReParse` | Tests the line that fired the previous state again; moves on either way. | none |
| `Manual` | Only moves on with [[#SET]]. | none |

Other keywords accepted: `Pattern`, `Exp` (expression), `Alarm`, `Input`, `MXP`, `Telnet` and `GMCP`.

An error is shown if there is no trigger to add to.

## Examples

```
#TRIGGER {Zugg} {#CW high,red}
#CONDITION {Hello} {#CW high,blue}
```
The first time `Zugg` appears it is coloured red; then the trigger waits for `Hello` and colours it blue.

```
#CONDITION {Hello} {#CW high,blue} {Skip|Param=5}
```
A step that ignores five lines and then fires on `Hello`.

```
#CONDITION {} {#ADDITEM Inv %line} {LoopLines|Param=5}
```
Adds each of the next five lines to the list `Inv`.

```
#CONDITION {Zugg} {#ADD NumZugg 1} "reparse"
```
Re-tests the same line for `Zugg` and counts it.

## Differences from cMUD

- cMUD's help hints at an optional state number to replace a given state. azMUD always adds the new state at the end.
