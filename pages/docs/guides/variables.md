# Variables

A variable holds a value your scripts use again later: your hit points, a target's name, a list of friends. You set a
variable with [[#VARIABLE]] (or just `name = value`) and read it with `@` in front of its name.

```
#VAR target orc
kill @target
hp = 120
#IF (@hp < 50) {quaff potion}
```

For the rules of the language (expressions, quoting, functions), see [Scripting](../scripting/index.md). This guide is
about creating and managing variables. The variables azMUD sets for you (`%line`, `%time`, `%gmcp` and so on) are
on the [predefined variables](../reference/variables.md) page.

## Make a variable

In the [package editor](package-editor.md), choose **New ▾ › Variable**, give it a **Name** and a **Type**, and type the
**Value**.

![A string list variable in the package editor](../images/shots/editor-variable.png){ .shot }

*A string list in the table editor: one numbered row per item.*

From a script, `#VARIABLE name value` creates it, or changes it if it exists:

| You write | Stored |
|---|---|
| `#VAR b @a+1` | The result: 3 when `@a` is 2. A bare value is calculated. |
| `#VAR b (@a+1)` | The same. |
| `#VAR b {@a+1}` | The text `2+1`: variables are replaced, nothing is calculated. |
| `#VAR b "@a+1"` | The literal text `@a+1`. |
| `#VAR friends {Bob\|Alice\|Zugg}` | A list of three items. |

A bare word is text: `#VAR autoloot on` stores `on`.

A variable lives in a class. `combat/hp` is the variable `hp` in the class `combat`, `./hp` is in the current class and
`/hp` is at the top level. Without a class, [[#VARIABLE]] changes the variable wherever it already is.

## Types

The **Type** box lists the type of the value. Most of the time **Auto** is right: it is a string that acts as a number or
a list depending on how you use it.

| Type | What it holds |
|---|---|
| **Auto** | cMUD's auto-type: a string that behaves as a number or a list when it is used as one. As in cMUD, a value that looks like an expression is worked out each time it is read (`5-3` reads as 2, `@hp+1` as one more than `@hp`), and other text with `@` or `%` in it is expanded. Use **String** for text that must stay as it is. |
| **String** | Text, used exactly as written. |
| **Integer** | A whole number. |
| **Float** | A number with a decimal point. |
| **StringList** | Items separated by `\|`: `Bob\|Alice\|Zugg`. |
| **Record** | A database variable: keys and values, like `hp=120\|mana=80`. Read a key as `@char.hp`. |
| **Expression** | azMUD's own: an expression worked out each time the variable is read. |
| **Json** | JSON text, such as data from the MUD. |
| **ExpandedString** | cMUD's "String (expanded)": `@variables`, `%functions` and parameters in the value are worked out each time it is read. |

[[%vartype]] reads or changes a variable's type from a script.

**Lists and records in the editor.** For a StringList or a Record, the editor shows a table: a numbered row per item for a
list, a key and a value per row for a record. **+** inserts a row before the one you are in, **−** deletes it, the arrows
move it, and the blank last row adds to the end. **Edit as text** shows the raw text instead. Use [[#ADDITEM]],
[[#DELITEM]] and [[#FORALL]] from scripts.

## Default values and saving

- **Default** sets the value the variable goes back to with [[#RESET]] or when settings load.
- Tick **Use default (reset on load, don't save the value)** for a variable that should start fresh every session, such as
  a counter. azMUD does not save its value.
- Tick **Sorted** to keep a list in order.
- **Not saved**, in the options panel, keeps the whole setting out of the saved file.

Variables are saved with your session. A script that changes a variable does not need you to save anything: azMUD saves the
session in the background a couple of seconds after the last change. Variables in a loaded package are written back to
the package only when you save the package in the editor.

If you are watching a variable in the editor while a prompt trigger updates it, the **Value** box follows the live value.

## Local variables

A name that starts with `$` is a **local** variable. It exists only while the script that made it runs, and it cannot
clash with a variable of the same name elsewhere.

```
#ALIAS count {#LOCAL $n;$n = 0;#LOOP 5 {$n = $n + %i};#SHOW $n}
```

[[#LOCAL]] declares locals, and assigning to a `$name` also creates one. The named parameters of aliases, events and
functions are locals too:

```
#ALIAS kk($target) {kill $target}
```

On the command line, locals last for that one line.

## Variables in patterns and text

- In a trigger pattern, `@name` is replaced by the value before matching, and `&name` stores a match straight into a
  variable: see [triggers](triggers.md).
- Text sent to the MUD expands `@variables` that exist, even inside words. An `@name` that is not a variable is sent as it
  is, so `say someone@example.com` sends exactly that. Write `~@` for a literal `@`.
- A variable can be shown on the [status bar or in a gauge](windows.md) and updates there when it changes.

## Functions from variables

A **Function** setting is called as `@name(args)` and returns its result with `#RETURN` (zScript) or `return` (Lua).
From a script, [[#VARFUNC]] defines a function that is an expression: `#VARFUNC MySum($a,$b) {$a+$b}`.

## Removing and listing

`#VARIABLE` with no arguments lists every variable, and `#VARIABLE name` shows one (lists and records appear as JSON).
[[#UNVAR]] deletes a variable. [[#TEMPVAR]] makes a global variable that lives only in memory and is never saved.
