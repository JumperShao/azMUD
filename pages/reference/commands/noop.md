---
summary: "Does nothing, though the arguments are still expanded."
syntax:
  - "#NOOP [text]"
categories: [Control]
related: ["#CALL", "#IF"]
---

`#NOOP` is a command that does nothing. Use it as an empty branch where a command is required.

## Parameters

| Parameter | Description |
|---|---|
| `text` | Optional. Expanded as usual (variables, functions) and then thrown away. |

## Details

- Because the arguments are expanded, `#NOOP` can run a function and discard its result. [[#CALL]] is the usual command
  for that and is easier to read.

## Examples

```
#IF (@hp < 10) {flee} {#NOOP}
```
Flees when hit points are low, and does nothing otherwise.

## Differences from cMUD

None.
