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
