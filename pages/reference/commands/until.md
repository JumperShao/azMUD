---
summary: "Repeats commands until a condition becomes true; the commands always run at least once."
syntax:
  - "#UNTIL (condition) {commands}"
categories: [Loops]
related: ["#WHILE", "#LOOP", "#REPEAT", "#BREAK", "#CONTINUE", "#WAIT"]
---

`#UNTIL` runs the commands, then tests the condition, and starts again if the condition is not yet true. Because the test
comes after the commands, the commands run at least once. [[#WHILE]] tests first.

## Parameters

| Parameter | Description |
|---|---|
| `(condition)` | An expression in parentheses. The loop ends when it is true (not zero). |
| `{commands}` | The commands to repeat. |

## Details

- [[#BREAK]] leaves the loop; [[#CONTINUE]] goes straight to the test.
- A loop that runs more than a million times stops with an error, which protects you from a condition that never
  becomes true.

## Examples

```
#VAR A 10
#UNTIL (@A = 0) {#SHOW @A;#ADD A -1}
```
Counts down from 10 to 1.

## Differences from cMUD

- A whole number in the condition is true when it is not 0, however large: `(4294967296)` is true. cMUD 3.34 looks only at the low 32 bits, so there 4294967296 is false and 4294967297 true. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Conditions test only the low 32 bits of a whole number** (`CmudTruth32`) on, and in a package that runs as cMUD.
