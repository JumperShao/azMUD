---
summary: "Stops the current block of commands, or with `all` the whole script and its callers, and drops the rest of the command line."
syntax:
  - "#ABORT [all]"
categories: [Control]
related: ["#EXIT", "#BREAK", "#IF", "#LOOP"]
---

`#ABORT` ends the command block it is in. Commands after it in the same block are dropped. When the block is the
command line itself, the rest of the line is dropped; when it is an `#IF` block or another block in braces, the script
carries on with whatever follows that block. When it is the commands of a loop, the loop ends.

With `all` (or any value that is not zero), the current script stops, and so do the scripts that called it: an
`#ABORT all` in an alias also stops the rest of the command line that used the alias. To leave only the current script
and go back to its caller, use [[#EXIT]].

## Parameters

| Parameter | Description |
|---|---|
| `all` | Optional. The word `all`, or an expression that is not zero, stops the whole script and its callers. Without it, or with `0`, only the current block ends. |

## Details

- At the top level of an alias, trigger or other setting, `#ABORT` ends that setting's script; the script that called
  it carries on.
- In the commands of [[#LOOP]], [[#WHILE]], [[#FORALL]], [[#REPEAT]], `#nnn` and the other loop commands, `#ABORT`
  ends the whole loop, and the script goes on after it, as with [[#BREAK]]. In an `#IF` inside the loop's commands it
  ends only that `#IF` block, so the loop goes on. To skip just the rest of one pass, use [[#CONTINUE]].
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

```
#LOOP 10 {#SHOW %i;#ABORT};#SHOW after
```
Shows `1` and `after`: `#ABORT` ends the `#LOOP` block.
