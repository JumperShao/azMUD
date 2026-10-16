---
summary: Returns the number of keys in a database record or record variable.
syntax:
  - "%numkeys(record)"
categories: [Records, Lists]
related: ["%dbkeys", "%dbvalues", "%numitems", "%db"]
---

`%numkeys` counts the keys of a database record variable.

## Parameters

| Parameter | Description |
|---|---|
| `record` | A record variable, or the reference of a database record such as `"1sa"`. |

## Details

- Returns the number of keys. A record with no keys gives 0.
- [[%dbkeys]] lists the keys themselves.

## Examples

```
#SHOW %numkeys(@RecordVar)
```
Shows how many keys the variable `RecordVar` has.
