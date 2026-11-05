---
summary: Returns one of two values, depending on a condition.
syntax:
  - "%if(condition, true-value [, false-value])"
categories: [Conditionals]
related: ["#IF", "%case", "%switch"]
---

`%if` is the function form of [[#IF]]. It chooses between two values inside a larger expression or command, where a
whole `#IF` command would not fit.

## Parameters

| Parameter | Description |
|---|---|
| `condition` | An expression. 0, an empty value and the words `false`, `no` and `off` are false; anything else is true. |
| `true-value` | Optional. The result when the condition is true. Without it, the result is empty. |
| `false-value` | Optional. The result when it is false. Without it, the result is empty. |

## Details

- Returns the chosen value. Only the chosen value is evaluated, so the other may hold something that you do not
  want to run, such as a function with side effects.
- The values are expressions too. A bare word is returned as it is, but the words `true`, `yes` and `on` give `1`,
  and `false`, `no` and `off` give `0`: `%if(1, yes, no)` is `1`. Put such a word in quotes to get the word itself:
  `%if(1, "yes", "no")` is `yes`.
- To use a value with commas in it, put it in quotes: `%if(@a, "blue,bold", green)`.
- The words `false`, `no` and `off` count as false only when you write them in the condition. A variable that holds the
  text `false` is not empty, so it counts as true.

## Examples

```
#ALIAS ccc {cast %if("%1"="darker", sanct, fireball) %1}
```
Casts `sanct` when the first word is `darker`, otherwise `fireball`.

```
#LOOP 4 {#SHOW %if(%mod(%i,2)=0, even, odd)}
```
Shows `odd`, `even`, `odd`, `even`.

## Differences from cMUD

- A whole number in the condition is true when it is not 0, however large: `(4294967296)` is true. cMUD 3.34 looks only at the low 32 bits, so there 4294967296 is false and 4294967297 true. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Conditions test only the low 32 bits of a whole number** (`CmudTruth32`) on, and in a package that runs as cMUD.
