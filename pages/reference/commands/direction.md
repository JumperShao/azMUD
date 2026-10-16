---
summary: "Defines a speedwalk direction: its letter, its reverse, the commands it sends and its mapper direction."
syntax:
  - "#DIRECTION"
  - "#DIRECTION dirchar[revchar] commands [mapdir [class]]"
categories: [Settings, Speedwalking]
related: ["#UNDIR", "#WALK", "#BACKUP", "#MARK"]
---

A direction connects the letter you use in a speedwalk (`.2n3e`) to the commands the MUD needs (`north`), says which
direction is the opposite, and tells the automapper which way the exit points on the map. The mapper cannot work
without them.

## Parameters

| Parameter | Description |
|---|---|
| `dirchar[revchar]` | The speedwalk letter. A second letter after it is the letter of the opposite direction: `ns` is `n` with reverse `s`. |
| `commands` | The commands to send, as a list: `"n\|north"`. |
| `mapdir` | Optional. The mapper direction: `n`, `ne`, `e`, `se`, `s`, `sw`, `w`, `nw`, `u`, `d`, or `other`. `none` makes it no map direction. If left out, it comes from the first command when that is a direction name. |
| `class` | Optional. The class to create the direction in. |

## Details

- With no arguments, all directions are listed.
- Defining a letter that already exists changes that direction.
- Speedwalks and [[#BACKUP]] use the reverse letter to go back.

## Examples

```
#DIRECTION ns "n|north" n
```
Defines `n` with reverse `s`. Both `n` and `north` are sent, and the mapper takes it as north.

```
#DIRECTION pq "enter portal" other
```
A direction for an exit that is not a compass point.
