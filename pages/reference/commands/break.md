---
summary: "Leaves the innermost loop and carries on after it."
syntax:
  - "#BREAK"
categories: [Loops, Control]
related: ["#CONTINUE", "#LOOP", "#WHILE", "#FORALL", "#ABORT"]
---

`#BREAK` ends the loop it is in and carries on with the command after the loop. Use it inside [[#LOOP]], [[#WHILE]],
[[#FORALL]] and the other loop commands.

## Details

- Only the innermost loop is left.
- It must be used inside a loop.

## Examples

```
#LOOP 10 {#IF (%i = 5) {#BREAK};#SHOW %i};#SHOW after
```
Shows 1, 2, 3, 4 and `after`.

## Differences from cMUD

- In zMUD `#BREAK` was a debugger breakpoint. Scripts imported from zMUD that used it that way will now leave a loop
  instead.
