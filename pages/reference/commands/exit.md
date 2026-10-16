---
summary: "Stops the current script and returns to the script that called it."
syntax:
  - "#EXIT"
categories: [Control]
related: ["#ABORT", "#BREAK", "#RETURN", "#CONTINUE"]
---

`#EXIT` ends the script it runs in, whatever loops or `#IF` blocks it is inside. The script that called it carries on
after the call. It is the usual way to stop an alias, trigger or function early.

## Details

- It ends one script level. To end the callers too, use [[#ABORT]] `all`.
- A command line typed or sent as one line is one script, so `#EXIT` ends the rest of that line.
- In a [[#FUNCTION]], `#EXIT` ends the function, which returns the value [[#RESULT]] set (or an empty value).
- In a loop, [[#BREAK]] leaves only the loop.

## Examples

```
#LOOP 10 {#IF (%i = 5) {#EXIT};#SHOW %i};#SHOW after
```
Shows 1 to 4. `after` is not shown, because the whole command line is one script.

```
#ALIAS example {#LOOP 10 {#IF (%i = 5) {#EXIT};#SHOW %i}}
example;#SHOW after
```
Shows 1 to 4, then `after`: `#EXIT` ended only the alias.
