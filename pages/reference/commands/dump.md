---
summary: "Shows each argument as it is received, to check how a command line is split up."
syntax:
  - "#DUMP argument..."
categories: [Debugger]
related: ["#DEBUG", "#SHOW", "#EXPAND"]
---

`#DUMP` is a small tool for script writers. It prints its arguments, numbered, after variables and functions in them
have been expanded.

## Details

- Each argument is on a line of its own: `1: first`, `2: second`.
- Nothing is sent to the MUD.

## Examples

```
#DUMP hello {a b} @name "@name"
```
Shows the four arguments: the first `@name` replaced by its value, the quoted one as written (nothing expands inside double quotes).
