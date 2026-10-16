---
summary: "Runs commands a number of times."
syntax:
  - "#REPEAT count {commands}"
  - "#count commands"
categories: [Loops]
related: ["#LOOP", "#WHILE", "#FORALL", "#UNTIL", "#BREAK", "#CONTINUE"]
---

`#REPEAT` runs a block of commands again and again. Inside the block, `%i` is the number of the repeat, counting from 1.

## Parameters

| Parameter | Description |
|---|---|
| `count` | How many times to run the commands. It can be an expression: `#REPEAT (@n * 2) {...}`. A comparison counts as 1 when true. Zero or less runs nothing. |
| `commands` | The commands to run each time. |

## Details

- When the count is a fixed number, `#10 kill mound` is the short form of `#REPEAT 10 {kill mound}`.
- [[#BREAK]] leaves the loop, and [[#CONTINUE]] goes straight to the next repeat.
- To protect against runaway scripts, a count above one million is refused with an error.
- Use [[#LOOP]] when you want to count between two numbers, [[#FORALL]] to go through a list.

## Examples

```
#REPEAT 10 {kill mound}
```
Sends `kill mound` ten times.

```
#REPEAT 3 {#SAY round %i}
```
Shows `round 1`, `round 2`, `round 3`.

```
#5 get coins
```
The short form: sends `get coins` five times.

## Differences from cMUD

None.
