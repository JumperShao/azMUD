---
summary: Converts a list or record to JSON text, or JSON text to a list or record.
syntax:
  - "%json(variable)"
  - "%json(text)"
categories: [Conversion, Records, Lists]
related: ["%list", "%expanddb", "%expandlist"]
---

`%json` goes both ways. Given a list or record, it returns JSON text. Given JSON text, it builds the list or record
that the text describes.

## Parameters

| Parameter | Description |
|---|---|
| `variable` | A variable (`@Char`) holding a list or record. |
| `text` | JSON text, an object `{...}` or an array `[...]`. |

## Details

- A record becomes a JSON object, a list a JSON array. Numbers stay numbers and everything else is a quoted string.
- JSON text that starts with `{` or `[` and is valid becomes a record or a list. Objects are nested as records,
  arrays as lists.
- Anything else is returned as a JSON string. A plain string that contains `|` is not a list until you convert it
  with [[%list]], so `%json(@s)` of it gives a JSON string.
- When you write JSON literally in a script, double the quotes: `%json("{""Level"":20}")`.

## Examples

```
#VAR Char {Level=20|Name=Zugg}
#SHOW %json(@Char)
```
Shows `{"Level":20,"Name":"Zugg"}`.

```
#VAR db %json("{""Level"":20,""Name"":""Zugg""}")
#SHOW @db.Name
```
Builds a record from JSON text and shows `Zugg`.

```
#VAR s "a|b|c"
#VAR list %list(@s)
#SHOW %json(@list)
```
Shows `["a","b","c"]`.
