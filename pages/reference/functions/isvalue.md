---
summary: Returns the position of a value in a record.
syntax:
  - "%isvalue(record, value)"
categories: [Records]
related: ["%iskey", "%item", "%dbkey", "%dbvalues"]
---

`%isvalue` finds a value in a record (database variable). Use the position it returns with [[%dbkey]] to get the key
that holds it, or with [[%item]] to get the value.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record. |
| `value` | The value to look for. Case does not matter. |

## Details

- Returns the position of the first key whose value matches, counting from 1, or 0 when no value matches.

## Examples

```
#VAR dbvar {Name=Bob|Race=Dwarf}
#SHOW %dbkey(@dbvar, %isvalue(@dbvar, "Dwarf"))
```
Shows `Race`.
