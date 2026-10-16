---
summary: Builds text from a format string with fields for numbers and strings.
syntax:
  - "%format(format, value [, value ...])"
  - "%format(decimals, number)"
categories: [String, Conversion]
related: ["%float", "%int", "%repeat", "%concat"]
---

`%format` fills fields in a format string with values. Use it to line text up in columns, to put commas into big
numbers and to round to a number of decimal places.

## Parameters

| Parameter | Description |
|---|---|
| `format` | Text with fields in it. Everything that is not a field is copied as it is. |
| `value` | One value for each field, in order. A missing value counts as empty (0 for a number). |
| `decimals` | In the two-argument form: how many decimal places to keep. |
| `number` | In the two-argument form: the number to round. |

## Fields

A field is `&w.dx` (`%w.dx` also works):

- `w` is the width. The value is padded with spaces on the left to this width. Put `-` first (`&-10s`) to pad on the
  right instead.
- `.d` is the number of decimal places, or for `s` the most characters to keep.
- `x` is the type:

| Type | Meaning |
|---|---|
| `d` | Whole number, no commas and no decimals unless `.d` is given. |
| `f` | Decimal number, 2 decimal places unless `.d` is given. |
| `n` | Number with a comma every three digits, 2 decimal places unless `.d` is given. |
| `m` | Money, written as `n`. |
| `e` | Scientific notation. |
| `g` | Decimal number in its shortest form. |
| `s` | String. |

## Details

- Returns the finished text.
- `%format(2, 1.23456)` is the two-argument form: it returns `1.23`.
- An `&` that is not followed by a valid field stays as it is.

## Examples

```
#SHOW %format("&10.0n", 123456)
```
Shows `123,456` with three spaces in front, to make ten characters.

```
#SHOW %format("&-12s&5.0d", @Name, @Level)
```
Shows the name padded to 12 characters on the right, then the level in 5.

```
#SHOW %format(2, 1.23456)
```
Shows `1.23`.

## Differences from cMUD

- A field with a bad type letter is copied as text; cMUD makes the whole result empty.
- The money type `m` has no currency sign.
