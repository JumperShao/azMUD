# Aliases

An alias is a name you type on the command line that runs other commands. Define `kk` as `kill %1;kick %1`, type
`kk orc`, and azMUD sends `kill orc` and `kick orc`.

## Make an alias

In the [package editor](package-editor.md), choose **New ▾ › Alias**, type the **Name** and write the commands in the
**Script Text** tab. Separate commands with `;`. Save with **Save changes** (++cmd+s++ on macOS, ++ctrl+s++ elsewhere).

![An alias in the package editor](../images/shots/editor-alias.png){ .shot }

*The alias `eb`: its name, parameters and options above, its commands below.*

From the command line, or from any script, use [[#ALIAS]]:

```
#ALIAS fs {fill waterskin statue}
#ALIAS kk {kill %1;kick %1}
```

`#ALIAS` with only a name shows that alias, and with no arguments it lists them all. Defining a name again changes the
alias. Remove one with [[#UNALIAS]], or delete it in the editor.

!!! tip "Quick way"
    **Actions › Make Alias…** turns the text on your command line into an alias, and **Record Alias** records the
    commands you type next.

Aliases are checked before anything is sent to the MUD, so an alias hides a MUD command of the same name. Pick names the
MUD does not use.

## Arguments

The words you type after the alias name are its arguments.

| You write | It means |
|---|---|
| `%1` to `%99` | The first word, the second, and so on. |
| `%-1` | Everything after the alias name. |
| `%-2` | Everything from the second word on, and so on. |

With the input `kk orc fast`: `%1` is `orc`, `%2` is `fast`, `%-1` is `orc fast` and `%-2` is `fast`.

As in cMUD, `%-1` is made from the words as `%1`, `%2`... see them, joined with one space: quotes around a word are
removed and runs of spaces become one. A word in quotes is one argument (`zt "hello there"`), and a word that starts
with `(` is worked out (`kk (@count+1)` passes the number). Turn off the alias's **Parse arguments** option to get the
rest of the line exactly as you typed it.

Unused arguments are **not** added to the end of the commands. If the alias is `tell zugg` and you type `tt hello`,
nothing but `tell zugg` is sent. Write `%-1` where the rest of the line should go:

```
#ALIAS zt {tell zugg %-1}
```

Typing `zt hello there` sends `tell zugg hello there`. (Aliases imported from zMUD keep zMUD's **Auto append** option,
which does add the unused arguments; it is a check box in the alias's options.)

### Named parameters

Give the words names so the script reads better. Put the names after the alias name with no space before the bracket:

```
#ALIAS kk($target) {kill $target;kick $target}
```

In the editor, type `$target, $n` in the **Params** box. A parameter starts with `$`, and you use it like a variable.
Named parameters are local variables of the alias (see [variables](variables.md)).

## Variables in an alias

Variables are read when the alias runs, not when you define it. If `@weapon` holds `sword`, then

```
#ALIAS wp {wield @weapon}
```

sends `wield sword` today and `wield axe` after you change `@weapon`. Use `@name` for a variable and `%function()` for a
function, anywhere in the commands.

## Examples

A healer's alias for casting on a target, with a default when none is typed:

```
#ALIAS h($who) {
  #IF ($who = "") {cast 'heal' self} {cast 'heal' $who}
}
```

A fighter's alias that sets a variable the other scripts use:

```
#ALIAS tar {target = %1;#SHOW Target is now @target}
#ALIAS kt {kill @target}
```

An alias that makes aliases, one per spell:

```
#ALIAS make($spell) {#ALIAS $spell($target) {cast $spell $target}}
```

Then `make fireball` creates `fireball`, and `fireball orc` sends `cast fireball orc`.

An alias that starts the same job in several sessions (see [several characters](multiple-sessions.md)):

```
#ALIAS camp {#ALL {rest}}
```

## Options

| Option | What it does |
|---|---|
| **Language** | zScript, or Lua if you want to write the alias in Lua. |
| **Name is a regular expression** | The name is a pattern, so one alias can answer to several inputs. |
| **Auto append** | Adds unused arguments to the end of the commands, as zMUD did. |
| **Priority** | In the options panel, as for every kind of setting. |

An alias goes in a class like any setting. Put it in a class and switch the class off to turn the alias off.

## When an alias does not run

- Check that it, and the class it is in, are enabled in the tree.
- Check that parsing is on. **Options › Parse** (++ctrl+r++) switches parsing off, and then every line goes to the MUD as
  typed. The command line shows a "No parse" badge while it is off.
- Run **Editor › Check syntax** on the alias; a script with an error does not run.
