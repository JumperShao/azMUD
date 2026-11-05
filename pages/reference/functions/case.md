---
summary: Returns the nth of a list of strings.
syntax:
  - "%case(n, string1, string2, ...)"
categories: [Conditionals]
related: ["%if", "%switch", "%random", "%item"]
---

`%case` picks one of several strings by number: `n` of 1 gives the first, 2 the second, and so on. It is a short way to
turn a number into a word.

## Parameters

| Parameter | Description |
|---|---|
| `n` | Which string to return. |
| `string1`, `string2`, ... | The strings, as many as you want. |

## Details

- Returns the chosen string.
- Returns an empty string when `n` is 0, negative, or larger than the number of strings.
- Only the string that is chosen is worked out, so the others can hold expressions that you do not want to run.

## Examples

```
#SHOW %case(%random(1,4),"Hi","Hello","Hiya","Hail")
```
Shows one of four greetings at random.

```
#SHOW %case(2,"one","two","three")
```
Shows `two`.

## Differences from cMUD

- zMUD took up to 8 strings; azMUD, like cMUD, has no limit.
