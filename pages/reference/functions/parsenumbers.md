---
summary: Returns a list of all the numbers found in a string.
syntax:
  - "%parsenumbers(string)"
categories: [String, Extraction, Lists]
related: ["%number", "%isnumber", "%word", "%numitems"]
---

`%parsenumbers` picks every number out of a string, ignoring the text around them. It is handy for reading a prompt
or status line.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to search. |

## Details

- Returns a list of the numbers in the order they appear, separated by `|`. A string with no numbers gives an empty list.
- A number is digits with an optional minus sign in front and an optional decimal part (`-12`, `3.5`).

## Examples

```
#SHOW %parsenumbers("100/200hp 300/400mana")
```
Shows `100|200|300|400`.

```
#VAR hp %item(%parsenumbers(%1), 1)
```
Keeps the first number found in the first parameter.
