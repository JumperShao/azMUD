---
summary: "Runs one of several commands, chosen by number."
syntax:
  - "#CASE index {command1} [{command2}...]"
categories: [Conditionals]
related: ["#IF", "#SWITCH", "%random"]
---

`#CASE` picks a command block by its position. Index 1 runs the first block, 2 the second, and so on.

## Parameters

| Parameter | Description |
|---|---|
| `index` | An expression giving the number of the block to run, counting from 1. Only the whole part of a fraction counts: 2.7 is 2. |
| `command1`, `command2`, ... | The blocks to choose from. |

## Details

- A number past the last block wraps around to the first: with four blocks, 5 runs the first one. This makes
  [[%random]] work as the index.
- Zero and negative numbers wrap the same way: 0 runs the last block, -1 the one before it.
- With no blocks nothing runs.

## Examples

```
#CASE 2 {first command} {second command} {third command}
```
Sends `second command`.

```
#CASE @joincmd {join} {rescue}
```
An odd value of `@joincmd` sends `join`, an even value sends `rescue`.

```
#CASE %random {Hello} {Hi there} {Hiya} {Hi}
```
Greets with one of four phrases at random.

## Differences from cMUD

- cMUD leaves a negative index undefined. azMUD wraps it round, as it does a too-large index.
