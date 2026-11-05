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

## Differences from cMUD

- A whole number in the condition is true when it is not 0, however large: `(4294967296)` is true. cMUD 3.34 looks only at the low 32 bits, so there 4294967296 is false and 4294967297 true. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Conditions test only the low 32 bits of a whole number** (`CmudTruth32`) on, and in a package that runs as cMUD.
