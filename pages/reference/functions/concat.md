---
summary: Joins strings into one.
syntax:
  - "%concat(string1, string2, ...)"
categories: [String]
related: ["%left", "%right", "%insert", "%replace", "%list"]
---

`%concat` puts any number of strings end to end.

## Parameters

| Parameter | Description |
|---|---|
| `string1`, `string2`, ... | The strings to join. There is no limit on how many. |

## Details

- Returns the joined string, with nothing added between the parts. No arguments gives an empty string.
- The result is a plain string. Building a list with `%concat("{","a","|","b","}")` gives a string that looks like a
  list but is not one; convert it with [[%list]] if you need a list.
- Do not use it to build a database record.

## Examples

```
#SHOW %concat("00",@str)
```
With `@str` set to `5678`, shows `005678`.

```
#SHOW %concat(@first, " ", @last)
```
Joins two variables with a space.

## Differences from cMUD

- The result is always text: `%concat("00",5678)` is `005678`. cMUD 3.34 turns a result made of digits into a number, so it gives 5678. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **String functions' edge cases** (`CmudStringQuirks`) on, and in a package that runs as cMUD.
