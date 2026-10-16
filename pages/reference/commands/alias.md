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
- **Arguments.** `%1` to `%99` are the words you typed after the alias name. `%-1` is all the text after the name,
  `%-2` everything from the second word on, and so on. With the input `kk orc fast`, `%1` is `orc`, `%2` is `fast`,
  `%-1` is `orc fast` and `%-2` is `fast`. `%param(n)` and `%params(n)` give the same values.
- **Named parameters.** `#ALIAS kk($target) {kill $target;kick $target}` gives the words names, which start with `$`
  and are separated by commas. Write no space between the name and `(`.
- **Unused arguments are not added to the end of the commands.** Use `%-1` where the rest of the line should go.
  An alias with the *Auto Append* option (set on aliases imported from zMUD) does add them.
- Variables in the commands are read when the alias runs, not when it is defined: `#ALIAS fs {fill @container statue}`
  uses whatever `@container` holds then.
- An alias can define other aliases: `#ALIAS make($spell) {#ALIAS $spell($target) {cast $spell $target}}`, then
  `make heal` creates the alias `heal`.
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
- zMUD's `%%1` nested parameters and its special aliases (`atconnect`, `atexit`) are gone, as in cMUD. Use the events
  `onConnect` and similar; importing a zMUD file turns the special aliases into those events.
