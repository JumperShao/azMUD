---
summary: "Skips the rest of the loop body and starts the next pass."
syntax:
  - "#CONTINUE"
categories: [Loops, Control]
related: ["#BREAK", "#LOOP", "#WHILE", "#FORALL"]
---

`#CONTINUE` ends the current pass of a loop early. The loop goes straight on to the next pass. It works in
[[#LOOP]], [[#REPEAT]], [[#FORALL]], [[#LOOPDB]], [[#WHILE]] and [[#UNTIL]].

## Details

- Only the innermost loop is affected. A `#CONTINUE` inside an `#IF` in the loop works too.
- In [[#WHILE]] and [[#UNTIL]], the condition is tested next as usual.
- Outside a loop, `#CONTINUE` ends the rest of the script, as [[#EXIT]] does.

## Examples

```
#LOOP 10 {#IF (%i = 5) {#CONTINUE};#SHOW %i};#SHOW after
```
Shows 1 to 4, 6 to 10, and `after`. Five is skipped.
