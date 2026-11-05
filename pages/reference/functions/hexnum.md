---
summary: Converts a hexadecimal string to a number.
syntax:
  - "%hexnum(hex)"
categories: [Conversion, Math]
related: ["%hexstr", "%hexcolor"]
---

`%hexnum` reads hexadecimal text and returns its value.

## Parameters

| Parameter | Description |
|---|---|
| `hex` | Hex digits. A leading `$`, `#` or `0x` is allowed. |

## Details

- Returns the whole number. Text that is not valid hex gives 0.

## Examples

```
#SHOW %hexnum("FF")
```
Shows `255`.

## Differences from cMUD

- Text that is not hex gives 0: `%hexnum(12g)` and `%hexnum(g)` are 0. cMUD 3.34 counts each character that is not a hex digit as -1 and keeps the low 32 bits, so `%hexnum(12g)` is 287 and `%hexnum(g)` 4294967295; it also allows no prefix. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **String functions' edge cases** (`CmudStringQuirks`) on, and in a package that runs as cMUD.
