---
summary: Tests whether a record has a key and returns the key's position.
syntax:
  - "%iskey(record, key)"
categories: [Records]
related: ["%isvalue", "%delkey", "%addkey", "%dbkey", "%numkeys"]
---

`%iskey` asks whether a record (database variable) holds a key.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record: a variable or literal record, or the number of a database record such as `1sa`. |
| `key` | The key to look for. Case does not matter. |

## Details

- Returns the key's position in the record, counting from 1, or 0 when the record has no such key or `record` is not a
  record. Because 0 is false and any position is true, it works as a condition too.
- [[%isvalue]] does the same for a value.

## Examples

```
#IF (%iskey(@Char, "Level")) {#SHOW level %item(@Char, %iskey(@Char, "Level"))}
```
Shows the value of the `Level` key when the record has one.

```
#SHOW %iskey("Name=Zugg|Level=20", level)
```
Shows `2`.

## Differences from cMUD

- The number is the key's place in the table, in the order the keys were added: `%iskey("Name=Zugg|Level=20",level)` is 2. cMUD 3.34 keeps a table's keys in its internal hash order and gives that place instead (1 here); both are 0 for a missing key. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Tables keep their keys in hash order** (`CmudTableOrder`) on, and in a package that runs as cMUD.
