---
summary: Turns a record into text, with a separator between the pairs and between each key and value.
syntax:
  - "%expanddb(record [, pair-separator [, value-separator]])"
categories: [Records]
related: ["%expandlist", "%dbkeys", "%dbvalues", "%dbitems", "%json"]
---

`%expanddb` writes out a record (database variable) as text, so you can show it or send it.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record. |
| `pair-separator` | Optional. Placed between one key/value pair and the next. Default `\|`. |
| `value-separator` | Optional. Placed between a key and its value. Default `=`. |

## Details

- Returns the text. An empty record gives an empty string.

## Examples

```
#SHOW %expanddb(@Char, ", ")
```
Shows `Name=Zugg, Class=Warrior, Level=27`.

```
#SHOW %expanddb(@Char, %crlf, ": ")
```
Shows one `Key: value` per line.
