---
summary: "Runs one set of commands if an expression is true, and optionally another set if it is false."
syntax:
  - "#IF (expression) {commands} [{else-commands}]"
  - "#IF (expression) {commands}"
  - "#ELSEIF (expression) {commands}"
  - "#ELSE {commands}"
categories: [Conditionals]
related: ["#SWITCH", "#CASE", "#WHILE", "#UNTIL", "#LOOP", "#ELSE", "#ELSEIF"]
---

`#IF` tests an expression. When it is true (not zero) the first block runs. When it is false, the optional second block
runs. The expression can use variables, operators and functions.

## Parameters

| Parameter | Description |
|---|---|
| `expression` | The test, in parentheses. Anything other than zero or empty is true. |
| `commands` | The commands to run when the expression is true. |
| `else-commands` | Optional. The commands to run when it is false. |

## Details

- To test several things in turn, follow the `#IF` with `#ELSEIF (expression) {commands}` and a final
  `#ELSE {commands}`, as the next statements (on following lines or after a `;`). The first test that is true runs, and
  the others are skipped. An `#ELSE` or `#ELSEIF` with no `#IF` before it is an error.
- `&&` and `AND` are logical and, `||` and `OR` are logical or. They stop as soon as the answer is known. A single `|` or
  `&` is not "or" and "and" as in zMUD.
- With `=~` (or `LIKE`), the parts of the pattern that matched are available as `%pat(1)`, `%pat(2)` and so on in the
  commands.
- For a choice between many values of one expression, [[#SWITCH]] is shorter.

## Examples

```
#IF (@autosplit) {split @gold}
```
Splits the gold if the variable `autosplit` is true.

```
#IF (@gold < 100000) {emote is poor} {emote is RICH!}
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

- `#ELSEIF` and `#ELSE` as statements of their own are aMUD's. In cMUD you nest another `#IF` in the false block.
