---
summary: Returns or sets how the mapper reads room text (full, brief or look).
syntax:
  - "%parsemode()"
  - "%parsemode(mode)"
categories: [Automapper]
related: ["%roommode", "%maplocked", "%mapfilter"]
---

The parse mode tells the mapper which kind of room display the MUD sends, so it knows how to read it. `%parsemode`
returns the current mode and can change it.

## Parameters

| Parameter | Description |
|---|---|
| `mode` | Optional. The new mode: 0 is Full, 1 is Brief and 2 is Look. A number outside 0 to 2 is brought into that range. Without it, the mode is only read. |

## Details

- Returns the mode in effect (after the change, when you give one), or 0 when there is no map.

## Examples

```
#SHOW %parsemode()
```
Shows the current mode.

```
#CALL %parsemode(1)
```
Sets Brief mode.
