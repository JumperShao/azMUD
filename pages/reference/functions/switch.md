---
summary: Returns the value that follows the first true condition in a list of condition and value pairs.
syntax:
  - "%switch(condition, value [, condition, value ...])"
categories: [Conditionals, Control]
related: ["%if", "%case", "#SWITCH", "#IF"]
---

`%switch` is a function form of an if / else-if chain. It tests the conditions one after another and returns the value
beside the first one that is true. Put `1` as the last condition to give a value for "none of the above".

## Parameters

| Parameter | Description |
|---|---|
| `condition` | An expression to test. |
| `value` | What to return when the condition before it is true. |

Repeat the pair as often as needed.

## Details

- Conditions are tested in order, and testing stops at the first true one. Later conditions and values are not evaluated.
- When no condition is true, the result is an empty string.

## Examples

```
a = 10
#SHOW %switch(@a=1, "a is one", @a<0, "a is negative", @a=10, "a is ten", @a>=10, "a is ge ten")
```
Shows `a is ten`: the third condition is the first true one.

```
#SHOW %switch(@hp < 20, "critical", @hp < 60, "hurt", 1, "fine")
```
Shows a word for your condition, with `fine` for everything else.

## Differences from cMUD

- A whole number in the condition is true when it is not 0, however large: `(4294967296)` is true. cMUD 3.34 looks only at the low 32 bits, so there 4294967296 is false and 4294967297 true. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Conditions test only the low 32 bits of a whole number** (`CmudTruth32`) on, and in a package that runs as cMUD.
