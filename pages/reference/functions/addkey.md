---
summary: Returns a record with a key and value added or changed.
syntax:
  - "%addkey(record, key, value [, key, value ...])"
  - "%addkey(record, {key=value|...})"
categories: [Records, Lists]
related: ["#ADDKEY", "%delkey", "%db", "%dbkeys", "%iskey", "%numkeys"]
---

`%addkey` returns a copy of a record (a database variable of `key=value` pairs) with a key set to a value. If the key
is already in the record its value is replaced; otherwise the pair is added at the end. The variable that holds the
record is not changed: assign the result back to keep it. [[#ADDKEY]] changes the variable directly.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record: a variable (`@MyChar`) or a literal record. An empty value starts a new record. |
| `key` | The key to set. Keys are not case sensitive. |
| `value` | The value for the key. |

## Details

- You can give more than one `key, value` pair: `%addkey(@rec, Name, Zugg, Race, Dwarf)`.
- With only two arguments, the second is itself a record, and all of its pairs are added to the first.
- A key that is already there keeps its place in the record; only its value changes.
- Returns the new record.

## Examples

```
#VAR MyChar %addkey(@MyChar, Level, 10)
#SHOW %db(@MyChar, Level)
```
Sets `Level` in `@MyChar`, then shows `10`.

```
#SHOW %addkey("Name=Zugg", Level, 20)
```
Shows `Name=Zugg|Level=20`.

```
#VAR rec %addkey("", Name, Zugg, Race, Dwarf)
```
Builds a new record with two keys.
