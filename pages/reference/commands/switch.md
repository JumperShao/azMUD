---
summary: "Runs the commands of the first condition that is true, with an optional final else block."
syntax:
  - "#SWITCH (condition) {commands} [(condition) {commands} ...] [{else-commands}]"
  - "#SWITCH (value) (case) {commands} [(case) {commands} ...] [{else-commands}]"
categories: [Conditionals]
related: ["#IF", "#ELSEIF", "#ELSE", "#CASE"]
---

`#SWITCH` is a tidy way to write a chain of `#IF` tests. The conditions are tried in order, and only the commands of the
first one that is true run.

## Parameters

| Parameter | Description |
|---|---|
| `(condition)` | An expression in parentheses. |
| `{commands}` | The commands to run when the condition (or case) before them is true. |
| `{else-commands}` | Optional. A last block with no condition before it runs when nothing before it was true. Without it, nothing runs when no condition is true. |
| `(value)` | The value form: when the first expression in parentheses is followed by another one instead of a block, it is the value that every following `(case)` is compared with. |
| `(case)` | In the value form, a value to compare with `(value)`. |

## Details

- Once a condition is true the rest is skipped.
- The value form `(@a) (0) {...} ("x") {...}` means `(@a=0) {...} (@a="x") {...}`. The comparison is the one `=`
  makes: numbers as numbers, text without regard to case.
- In the condition form, `(1) {...}` as the last pair works as an explicit else. In the value form it would compare the
  value with 1, so use a block on its own there.
- The pairs can go on separate lines, indented under the `#SWITCH` line. The first pair goes on the `#SWITCH` line
  itself.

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
Three choices written over several lines.

## Differences from cMUD

- A whole number in the condition is true when it is not 0, however large: `(4294967296)` is true. cMUD 3.34 looks only at the low 32 bits, so there 4294967296 is false and 4294967297 true. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Conditions test only the low 32 bits of a whole number** (`CmudTruth32`) on, and in a package that runs as cMUD.
- With a value to match (`#SWITCH (@food) ("bread") {...}`), text matches ignoring case, as `=` does. cMUD 3.34 compares text case-sensitively, although its help says comparisons ignore case. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Text comparisons see case** (`CmudCaseCompare`) on, and in a package that runs as cMUD.
