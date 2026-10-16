---
summary: Returns the room number for the nth room of the map filter.
syntax:
  - "%mapvnum(n)"
categories: [Automapper]
related: ["%mapfilter", "%numrooms", "%roomvnum", "%roomkey", "%roomname"]
---

Scripts that visit every room use a number from 1 to [[%numrooms]]. `%mapvnum` turns it into the room number that the
other room functions, such as [[%roomname]], take.

## Parameters

| Parameter | Description |
|---|---|
| `n` | A position from 1 to `%numrooms`. A room's short name or name also works and gives that room's number. |

## Details

- Returns the room's number, or -1 when there is no such room or no map is open.
- The rooms are those of the current filter ([[%mapfilter]]), or the whole map without one, in order of room key.
- It is the same as [[%roomvnum]].

## Examples

```
#LOOP %numrooms {#SHOW %roomname(%mapvnum(%i))}
```
Shows the name of every room on the map.
