---
summary: "Runs the commands of the first condition that is true, with an optional final else block."
syntax:
  - "#SWITCH (condition) {commands} [(condition) {commands} ...] [{else-commands}]"
  - "#SWITCH (value) (case) {commands} [(case) {commands} ...] [{else-commands}]"
categories: [Conditionals]
related: ["#IF", "#CASE", "#ELSE", "#ELSEIF"]
---

`#SWITCH` is a tidy way to write a chain of `#IF` / `#ELSEIF` tests. The conditions are tried in order, and only the
commands of the first one that is true run.

## Parameters

| Parameter | Description |
|---|---|
| `(condition)` | An expression in parentheses. |
| `{commands}` | The commands to run when the condition before them is true. |
| `{else-commands}` | Optional. A last block with no condition runs when nothing before it was true. `(1)` before a block works as an explicit else. |
| `(value)` | The value form: when the first parenthesised expression is followed by another one instead of a block, it is the value that every following `(case)` is compared with. |

## Details

- Once a condition is true the rest is skipped.
- The value form `(@a) (0) {...} ("x") {...}` means `(@a=0) {...} (@a="x") {...}`.
- The pairs can go on separate lines, indented under the `#SWITCH` line. The first pair goes on the `#SWITCH` line itself.

## Examples

```
#SWITCH (@a=1) {#SAY one} (@a < 0) {#SAY negative} (@a=10) {#SAY ten} {#SAY something else}
```
Says one thing depending on `@a`.

```
#SWITCH (@food) ("bread") {eat bread} ("apple") {eat apple} {#SAY nothing to eat}
```
Compares `@food` with each case in turn.

```
#SWITCH (@hp < 20) {flee}
  (@hp < 50) {drink potion}
  {kill rat}
```
The same test written over several lines.
