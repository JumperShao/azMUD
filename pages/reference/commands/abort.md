---
summary: "Stops the current block of commands, or with `all` the whole script, and drops the rest of the command line."
syntax:
  - "#ABORT [all]"
categories: [Control]
related: ["#EXIT", "#BREAK", "#IF", "#LOOP"]
---

`#ABORT` ends the command block it is in. Commands after it on the same line are dropped, and so is the rest of the
enclosing `#IF` or `#LOOP` block. Execution carries on with whatever follows that block.

With `all` (or any non-zero value), every running script is stopped, not only the current block. For new scripts, use
[[#EXIT]] to leave a script instead of `#ABORT all`.

## Parameters

| Parameter | Description |
|---|---|
| `all` | Optional. The word `all`, or an expression that is not zero, stops the whole script instead of only the current block. |

## Details

- Inside a loop, `#ABORT` ends the loop, like [[#BREAK]].
- `#ABORT` does not undo commands already sent.

## Examples

```
get all corpse;#ABORT;split
```
Sends `get all corpse`. `split` is never sent.

```
#IF (@Name="Zugg") {Command 1;#ABORT;Command 2};Command 3
```
`Command 2` never runs. `Command 3` always runs, because `#ABORT` only ends the `#IF` block.

```
#IF (@Name="Zugg") {Command 1;#ABORT all;Command 2};Command 3
```
If the name matches, `Command 2` and `Command 3` are both skipped.
