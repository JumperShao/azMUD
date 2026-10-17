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
| `record` | A record: a variable that holds one (`@MyChar`), a literal record in quotes, or the number of a record of the open database such as `1sa`. |

## Details

- Returns the number of keys. A record with no keys, or a value that is not a record, gives 0.
- [[%dbkeys]] lists the keys themselves.

## Examples

```
#SHOW %numkeys(@RecordVar)
```
Shows how many keys the variable `RecordVar` has.

```
#SHOW %numkeys("a=1|b=2")
```
Shows `2`.

```
#SHOW %numkeys(1sa)
```
Shows the number of keys of database record `1sa`.
