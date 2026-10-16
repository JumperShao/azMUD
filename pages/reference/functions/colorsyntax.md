---
summary: Converts the colours in text into the MUD's own colour codes.
syntax:
  - "%colorsyntax(text)"
categories: [Colour, String]
related: ["%ansi", "%stripansi", "%color", "%pref"]
---

`%colorsyntax` takes text that carries ANSI colours and writes the colours out as the colour codes that the MUD itself
uses. Use it when you want to copy or send text, such as a prompt or a line you showed, to a place that expects
those codes, for example `@r` on a MUD that uses `@` colour codes.

## Parameters

| Parameter | Description |
|---|---|
| `text` | The text, with its ANSI colour codes (for example made with [[%ansi]]). |

## Details

- Returns the text with the colour codes inserted wherever the colour changes, and the ANSI codes removed.
- The codes come from the profile's MUD colour codes. Individual codes and the way they are written can be changed
  with `%pref`: `colstxFore0` to `colstxFore15` and `colstxBack0` to `colstxBack7` hold the code for each colour,
  `colsyxFore` and `colsyxBack` the command around it (`F` and `B` stand for the code), `colsyxReset` what to write when
  the colour goes back to the default, and `colsyx256` the command for the 256-colour numbers.
- Without any settings, a foreground colour is written as the profile's colour-code character (`@` unless the profile
  says otherwise) followed by the colour's code from that table. Backgrounds are left out.
- Text without colour is returned as it is.

## Examples

```
#SHOW %colorsyntax(%concat(%ansi(red), "Red text"))
```
Shows the red text with the code for red in front of it. If the colour syntax writes ANSI red as `^FR`, you see `^FRRed text`.
