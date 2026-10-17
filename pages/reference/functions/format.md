---
summary: Builds text from a format string with fields for numbers and strings.
syntax:
  - "%format(format, value [, value ...])"
  - "%format(decimals, number)"
categories: [String, Conversion]
related: ["%float", "%int", "%round", "%repeat", "%concat"]
---

`%format` fills fields in a format string with values. Use it to line text up in columns, to put commas into big
numbers and to show a number with a fixed number of decimal places.

## Parameters

| Parameter | Description |
|---|---|
| `format` | Text with fields in it. Everything that is not a field is copied as it is. |
| `value` | One value for each field, in order. A missing value counts as empty, or 0 for a number field. Extra values are ignored. |
| `decimals` | In the two-argument form: how many decimal places to show, from 0 to 20. |
| `number` | In the two-argument form: the number to show. |

## Fields

A field is `&w.dx` (`%w.dx` also works):

- `w` is the width. The value is padded with spaces on the left to this width. Put `-` first (`&-10s`) to pad on the
  right instead. A value longer than the width is not cut.
- `.d` is the number of decimal places. For `d` it is the least number of digits, filled with leading zeros; for `s`
  it is the most characters to keep.
- `x` is the type, in upper or lower case:

| Type | Meaning |
|---|---|
| `d` | Whole number. Decimals are cut off. `&5.3d` of 7 is `  007`. |
| `f` | Decimal number, 2 decimal places unless `.d` is given. |
| `n` | Number with a comma every three digits, 2 decimal places unless `.d` is given. |
| `m` | Money, written as `n`. |
| `e` | Scientific notation, 15 decimal places unless `.d` is given: `&e` of 1234.5 is `1.234500000000000E+003`. |
| `g` | Number in its shortest form, up to 15 significant digits. |
| `s` | String. |

## Details

- Returns the finished text.
- Values that are not numbers count as 0 in number fields.
- `%format(2, 1.23456)` is the two-argument form: a whole number first and a number second. It returns `1.23`, and
  pads with zeros: `%format(2, 5)` is `5.00`.
- An `&` or `%` that is not followed by a valid field stays as it is: `%format("&q")` is `&q`.
- A field with a letter that is not a format type (such as `&5x`) makes the whole result empty, as in cMUD.

## Examples

```
#SHOW %format("&10.0n", 123456)
```
Shows `123,456` with three spaces in front, to make ten characters.

```
#SHOW %format("&-12s&5d|", Zugg, 27)
```
Shows `Zugg           27|`: the name padded to 12 characters on the right, then the number in 5.

```
#SHOW %format("&3.0f &s", 123, coins)
```
Shows `123 coins`.

```
#SHOW %format(2, 1.23456)
```
Shows `1.23`.

## Differences from cMUD

- The money type `m` has no currency sign.
