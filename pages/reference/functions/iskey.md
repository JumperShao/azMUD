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
| `record` | The record. |
| `key` | The key to look for. Case does not matter. |

## Details

- Returns the key's position in the record, counting from 1, or 0 when the record has no such key. Because 0 is false
  and any position is true, it works as a condition too.

## Examples

```
#IF (%iskey(@Char, "Level")) {#SHOW level %item(@Char, %iskey(@Char, "Level"))}
```
Shows the value of the `Level` key when the record has one.
