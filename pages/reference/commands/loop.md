---
summary: "Runs commands a number of times, with the loop number in %i."
syntax:
  - "#LOOP count {commands}"
  - "#LOOP first,last {commands}"
categories: [Loops]
related: ["#FORALL", "#REPEAT", "#WHILE", "#UNTIL", "#BREAK", "#CONTINUE", "%i"]
---

`#LOOP` runs its commands once for each number in a range. The current number is in `%i`.

## Parameters

| Parameter | Description |
|---|---|
| `count` | A single number N runs the loop for 1 to N. A negative number counts down from -1: `-3` gives -1, -2, -3. `0` runs nothing. |
| `first,last` | A range. If `first` is larger than `last`, the loop counts down: `5,1` gives 5, 4, 3, 2, 1. |
| `commands` | The commands to run each time. |

## Details

- The numbers can be variables or expressions: `#LOOP @num {...}`.
- When text follows `%i`, write `%{i}` so that the name is not read as something longer. `%i.corpse` would be taken as a
  database field.
- `%repeatnum` is the same as `%i`. In a loop inside another loop, `%i` is the inner counter and `%j` the next one out.
- [[#BREAK]] leaves the loop. [[#CONTINUE]] goes to the next number.
- A loop that would run more than a million times is stopped with an error.

## Examples

```
#LOOP 3 {north}
```
Sends `north` three times.

```
#LOOP 1,4 {get coins %{i}.corpse}
```
Sends `get coins 1.corpse` to `get coins 4.corpse`.

```
#LOOP @num {eat bread}
```
Eats as many times as the variable says.

```
#LOOP 5,1 {#SHOW %i}
```
Counts down from 5 to 1.
