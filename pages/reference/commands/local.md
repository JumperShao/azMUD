---
summary: "Declares local variables that exist only in the current script."
syntax:
  - "#LOCAL $name [$name ...]"
categories: [Variables]
related: ["#VAR", "#NEWVAR", "#TEMPVAR", "#FUNCTION"]
---

A local variable is visible only in the block it is declared in and the blocks inside it. It disappears when the script
ends, so it cannot clash with a variable of the same name elsewhere.

You can also create one by assigning to it: `$total = 0`.

## Parameters

| Parameter | Description |
|---|---|
| `$name` | One or more variable names, separated by spaces or commas. They start out empty. |

## Details

- A local declared or first assigned inside a block, such as an `#IF` or loop block, is gone after that block.
  Declare it before the block if you need it afterwards.
- Assigning to a local that already exists, from the block it is declared in or a block inside it, changes that local.
- On the command line, local variables last only for that one line (the commands separated by `;`).
- The named parameters of aliases, events and functions are locals too.

## Examples

```
#LOCAL $temp1 $temp2
```
Declares two locals. `#LOCAL $temp1, $temp2` does the same.

```
#ALIAS count {#LOCAL $n;$n = 0;#LOOP 5 {$n = $n + %i};#SHOW $n}
```
Uses a local as a running total. Shows 15.

## Differences from cMUD

- azMUD also accepts the names without `$` and separated by commas.
