---
summary: Converts a numeric string to a number, giving 0 when the text is not a plain number.
syntax:
  - "%number(string)"
categories: [Conversion, String]
related: ["%isnumber", "%int", "%float", "%hexnum"]
---

`%number` reads text as a number. Spaces around the text and a leading sign are allowed. Text that is not simply a
number gives 0.

## Parameters

| Parameter | Description |
|---|---|
| `string` | The text to convert. |

## Details

- Returns the number the text holds, or 0 when it is not a number. Decimals and exponents are read too:
  `%number("2.5")` is `2.5` and `%number("1e3")` is `1000`. An empty string gives 0.
- `%number(" +007")` is 7, but `%number(" 1+007")` is 0: the text is not simply numeric, and no calculation is done.
- To test first whether text is a number, use [[%isnumber]].

## Examples

```
#SHOW %number(" +007")
```
Shows `7`.

```
#SHOW %number("12 apples")
```
Shows `0`.
