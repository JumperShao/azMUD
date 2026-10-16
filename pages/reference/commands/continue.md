---
summary: "Skips the rest of the loop body and starts the next pass."
syntax:
  - "#CONTINUE"
categories: [Loops, Control]
related: ["#BREAK", "#LOOP", "#WHILE", "#FORALL"]
---

`#CONTINUE` ends the current pass of a loop early. The loop goes straight on to the next pass.

## Details

- It must be used inside a loop.
- Only the innermost loop is affected.

## Examples

```
#LOOP 10 {#IF (%i = 5) {#CONTINUE};#SHOW %i};#SHOW after
```
Shows 1 to 4, 6 to 10, and `after`. Five is skipped.
