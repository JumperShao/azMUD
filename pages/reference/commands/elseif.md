---
summary: "Tests another condition when the #IF before it did not match."
syntax:
  - "#ELSEIF (condition) {commands}"
categories: [Conditionals]
related: ["#IF", "#ELSE", "#SWITCH", "#CASE"]
---

`#ELSEIF` adds a further test to an [[#IF]]. Put it as the statement straight after the `#IF` (or after another
`#ELSEIF`), on the next line or after a `;`. It runs its commands if no earlier test was true and its own condition is.

## Parameters

| Parameter | Description |
|---|---|
| `condition` | An expression, usually in parentheses. |
| `commands` | The commands to run when it is true. |

## Details

- It must follow an `#IF` in the same script or block, with nothing in between. `#ELSEIF` on its own, after an
  [[#ELSE]], or after an `#IF` that already has its own second command block, is reported as an error and does
  nothing. So is an `#ELSEIF` without its command block.
- The tests are made in order and stop at the first true one.
- Finish the chain with [[#ELSE]] if you want a default branch.

## Examples

```
#IF (@x = 1) {#SHOW one}
#ELSEIF (@x = 2) {#SHOW two}
#ELSE {#SHOW other}
```
Shows `one`, `two` or `other`.

## Differences from cMUD

- `#ELSEIF` is azMUD's own. In cMUD, nest `#IF` or use [[#SWITCH]].
- A whole number in the condition is true when it is not 0, however large: `(4294967296)` is true. cMUD 3.34 looks only at the low 32 bits, so there 4294967296 is false and 4294967297 true. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Conditions test only the low 32 bits of a whole number** (`CmudTruth32`) on, and in a package that runs as cMUD.
