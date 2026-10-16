---
summary: "Runs commands for each key and value pair of a record variable."
syntax:
  - "#LOOPDB record {commands}"
categories: [Loops, Records]
related: ["#FORALL", "#LOOP", "#ADDKEY", "#DELKEY", "%key", "%val"]
---

A record variable holds pairs of a key and a value. `#LOOPDB` goes through the pairs in their order. In the commands,
[[%key]] is the key and [[%val]] is the value.

## Parameters

| Parameter | Description |
|---|---|
| `record` | The record to go through. Pass the variable's value (`@db`), not just its name. An empty record runs nothing. |
| `commands` | The commands to run for each pair. |

## Details

- `%i` holds the value too, as `%val` does.
- [[#BREAK]] leaves the loop and [[#CONTINUE]] goes on to the next pair.

## Examples

```
#ADDKEY db Name Zugg
#ADDKEY db Race Dwarf
#LOOPDB @db {#SHOW %key "=" %val}
```
Shows `Name = Zugg` and then `Race = Dwarf`.
