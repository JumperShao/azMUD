---
summary: "Runs one set of commands if an expression is true, and optionally another set if it is false."
syntax:
  - "#IF (expression) {commands} [{else-commands}]"
categories: [Conditionals]
related: ["#ELSEIF", "#ELSE", "#SWITCH", "#CASE", "#WHILE", "%if"]
---

`#IF` tests an expression. When it is true the first block runs. When it is false, the optional second block runs. The
expression can use variables, operators and functions.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | The test, usually in parentheses. Zero, an empty value and the text `0` are false; anything else is true. |
| `commands` | The commands to run when the expression is true. |
| `else-commands` | Optional. The commands to run when it is false. Without them, nothing runs when it is false. |

## Details

- To test several things in turn, follow the `#IF` with [[#ELSEIF]] `(expression) {commands}` and a final
  [[#ELSE]] `{commands}` as the very next statements (on the following lines, or after a `;`). The first test that is
  true runs and the rest are skipped. An `#IF` that has its own `{else-commands}` cannot take an `#ELSEIF` or `#ELSE`.
- `&&` and `AND` are logical and, `||` and `OR` are logical or. They stop as soon as the answer is known. A single `|`
  or `&` is not or and and, as it was in zMUD, unless you turn on the zMUD compatibility preference (see
  [zMUD compatibility mode](../../scripting/expressions.md#zmud-compatibility-mode)).
- With `=~` (or `LIKE`), the parts of the pattern in parentheses are available in the commands as `%pat(1)`,
  `%pat(2)` and so on.
- `#ABORT` in one of the blocks ends only that block; the script goes on after the `#IF`.
- For a choice between many values of one expression, [[#SWITCH]] is shorter. In an expression, use [[%if]].

## Examples

```
#IF (@autosplit) {split @gold}
```
Splits the gold if the variable `autosplit` is true.

```
#IF (@gold < 100000) {emote is poor} {emote is RICH}
```
Sends one of two emotes.

```
#IF (%line =~ "You receive (%d) coins") {split %pat(1)}
```
In a trigger: splits the number of coins that the line mentions.

```
#IF (@x = 1) {#SHOW one}
#ELSEIF (@x = 2) {#SHOW two}
#ELSE {#SHOW other}
```
Chooses between three outcomes.

## Differences from cMUD

- [[#ELSEIF]] and [[#ELSE]] are azMUD's own. In cMUD you nest another `#IF` in the false block, or use [[#SWITCH]].
- A whole number in the condition is true when it is not 0, however large: `(4294967296)` is true. cMUD 3.34 looks only at the low 32 bits, so there 4294967296 is false and 4294967297 true. azMUD does the same with the [cMUD compatibility switch](../../scripting/expressions.md#cmud-compatibility-switches) **Conditions test only the low 32 bits of a whole number** (`CmudTruth32`) on, and in a package that runs as cMUD.
