---
summary: Returns a record with one key removed.
syntax:
  - "%delkey(record, key)"
categories: [Records]
related: ["%addkey", "%iskey", "%numkeys", "%dbkeys", "%isvalue"]
---

`%delkey` returns a copy of a record (a database variable) without the key you name. The original is not changed, so
assign the result back: `#VAR Char %delkey(@Char, Level)`.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record to take the key out of. |
| `key` | The key to remove. Key names are not case-sensitive. |

## Details

- Returns the new record. A key the record does not have leaves it as it was.
- It never edits a variable in place.

## Examples

```
#VAR Char {Name=Zugg|Class=Warrior|Level=27}
#VAR Char %delkey(@Char, Level)
#SHOW @Char
```
Shows the record without its `Level` key: `Name=Zugg|Class=Warrior`.
