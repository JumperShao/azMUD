---
summary: "Repeats commands as long as a condition is true."
syntax:
  - "#WHILE (condition) {commands}"
categories: [Loops]
related: ["#UNTIL", "#LOOP", "#REPEAT", "#FORALL", "#BREAK", "#CONTINUE", "#WAIT"]
---

`#WHILE` tests the condition before each round and runs the commands only if it is true. If it is false the first time, the
commands do not run at all; [[#UNTIL]] always runs them once.

## Parameters

| Parameter | Description |
|---|---|
| `(condition)` | An expression in parentheses. The loop goes on while it is true (not zero). |
| `{commands}` | The commands to repeat. |

## Details

- [[#BREAK]] leaves the loop; [[#CONTINUE]] goes straight to the next test.
- A loop that runs more than a million times stops with an error, which protects you from a condition that never
  becomes false.
- [[#WAIT]] in the commands pauses the script. MUD text and your other scripts are handled while it waits, so the
  condition can change.

## Examples

```
#VAR A 10
#WHILE (@A <> 0) {#SHOW @A;#ADD A -1}
```
Counts down from 10 to 1.

```
#WHILE (@hp < 50) {drink potion;#WAIT 2000}
```
Drinks a potion every two seconds until your hit points are 50 or more.
