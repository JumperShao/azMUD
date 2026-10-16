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
| `condition` | An expression. 0, an empty value and `false` are false; anything else is true. |
| `true-value` | The result when the condition is true. |
| `false-value` | Optional. The result when it is false. Without it, the result is empty. |

## Details

- Returns the chosen value. Only the chosen value is evaluated, so the other may hold something that you do not
  want to run, such as a function with side effects.
- To use a value with commas in it, put it in quotes: `%if(@a, "blue,bold", green)`.

## Examples

```
#ALIAS ccc {cast %if("%1"="darker", sanct, fireball) %1}
```
Casts `sanct` when the first word is `darker`, otherwise `fireball`.

```
#LOOP 4 {#SHOW %if(%mod(%i,2)=0, even, odd)}
```
Shows `odd`, `even`, `odd`, `even`.
