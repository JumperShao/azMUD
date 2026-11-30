---
summary: "Defines a shortcut name that runs a list of commands, with arguments."
syntax:
  - "#ALIAS [name {commands} [class]]"
  - "#ALIAS name"
  - "#ALIAS name($param,...) {commands}"
categories: [Settings]
related: ["#UNALIAS", "#CLASS", "#TRIGGER", "#VARIABLE", "%param", "%params"]
---

An alias is a name you type on the command line that runs other commands. Define `kk` as `kill %1;kick %1`, type
`kk orc`, and both commands are sent with `orc` in place of `%1`.

## Parameters

| Parameter | Description |
|---|---|
| `name` | The alias name. Add a parameter list directly after it, with no space, for named parameters: `kk($target)`. |
| `commands` | The commands to run, separated by `;`. |
| `class` | Optional. The class to create the alias in, created if it is missing. Nested classes are written `"tells\|darker"`. The default is the current class. |

## Details

- With no arguments, `#ALIAS` lists every alias. With only a name, it shows that alias.
- Defining a name that exists changes that alias.
- **Arguments.** `%1` to `%99` are the words you typed after the alias name. `%-1` is all of them, `%-2` everything
  from the second word on, and so on. With the input `kk orc fast`, `%1` is `orc`, `%2` is `fast`, `%-1` is
  `orc fast` and `%-2` is `fast`. `%param(n)` and `%params(n)` give the same values.
  - `%-1` is built from the words as `%1`, `%2`... see them, joined with single spaces: quotes around a word are
    removed and runs of spaces become one (`zt "hello  there"` gives `hello  there`, `zt hello   there` gives
    `hello there`). Turn off the alias's Parse arguments option to get the line exactly as typed.
  - A word in quotes is one argument, without the quotes. A word in braces is expanded. A word that starts with `(` is
    worked out: `kk (@count+1)` passes the number.
- **Named parameters.** `#ALIAS kk($target) {kill $target;kick $target}` gives the words names, which start with `$`
  and are separated by commas. Write no space between the name and `(`.
- **Unused arguments are not added to the end of the commands.** Use `%-1` where the rest of the line should go.
  An alias with the *Auto Append* option (set on aliases imported from zMUD) does add them.
- Variables in the commands are read when the alias runs, not when it is defined: `#ALIAS fs {fill @container statue}`
  uses whatever `@container` holds then.
- An alias can define other aliases: `#ALIAS make($spell) {#ALIAS $spell($target) {cast $spell $target}}`, then
  `make heal` creates the alias `heal`.
- Inside the commands of a setting that an alias creates, `%1` is the new setting's own argument and `%%1` is the
  creating alias's: `#ALIAS make {#ALIAS %1 {cast %%1 %1}}` then `make heal` creates `heal` as `cast heal %1`. This is
  the reverse of zMUD; Preferences › Scripting › "zMUD compatibility: %1 and %%1 in settings made by scripts" brings
  zMUD's meaning back.
- [[#UNALIAS]] removes an alias.

## Examples

```
#ALIAS fs {fill waterskin statue}
```
Typing `fs` sends `fill waterskin statue`.

```
#ALIAS kk {kill %1;kick %1}
```
`kk orc` sends `kill orc` and `kick orc`.

```
#ALIAS zt {tell zugg %-1} "tells"
```
`zt hello there` sends `tell zugg hello there`. The alias is created in the class `tells`.

```
#ALIAS kk($target) {kill $target;kick $target}
```
The same as above, with a named parameter.

## Differences from cMUD

- Aliases imported from zMUD `.MUD` files keep zMUD's Auto Append behaviour.
- zMUD's special aliases (`atconnect`, `atexit`) are gone, as in cMUD. Use the events `onConnect` and similar;
  importing a zMUD file turns the special aliases into those events.
- `%%1` works as in cMUD (one parameter level up), which reverses zMUD's meaning; see Details.
