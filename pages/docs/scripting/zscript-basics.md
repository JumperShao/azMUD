# zScript basics

zScript is the scripting language of cMUD and zMUD. A script is plain text that azMUD reads one statement at a time. This
page covers the shape of the language: what a statement is, how arguments are written, and which characters are special.

## Statements

A script is one or more **statements**. A statement ends at a `;` or at the end of a line.

```
kill orc;get all corpse
```

This is two statements. azMUD sends `kill orc` and then `get all corpse` to the MUD.

In a stored script (an alias, a trigger, a button) you can put each statement on its own line instead:

```
kill orc
get all corpse
#ECHO looted
```

On the command line, Shift+Enter starts a new line, which works like a `;`.

!!! note "Smileys"
    In text for the MUD, a `;` followed by punctuation, such as `;)`, is part of a smiley, so `say hi ;)` sends
    `say hi ;)` and does not split. A `;` followed by a letter, a space, a `#command` or a speedwalk still separates.
    Spaces around a `;` are dropped: `n ; e` sends `n` and `e`.

### What a statement can be

azMUD looks at the start of each statement to decide what it is. In this order:

1. **A command**, which starts with `#`: `#ECHO hello`.
2. **A speedwalk**, which starts with `.`: `.3n2e` walks three steps north and two east. See [[#WALK]] and the
   [Mapper](../mapper/index.md).
3. **An assignment**: `hp = 100` or `$count = 0`. See [Variables](variables.md).
4. **An alias**: if the first word is the name of an alias, the alias runs with the rest of the statement as its
   arguments.
5. **Anything else is sent to the MUD**, with variables and functions expanded.

That last rule is what makes the command line work as a MUD client: `kill orc` is not a command or an alias, so it goes to
the game. To send a word that is also the name of an alias, put `~` in front: `~kill orc`.

!!! note "Every statement starts with a command"
    A statement that is only a value is sent to the MUD as text. In `#FORALL @list {%i}` each item is sent as text. To
    run an item as a script, write `#FORALL @list {#EXEC %i}`.

Empty input sends a blank line to the MUD, as pressing Enter does in a telnet client.

A few forms only work on the command line, at the start of what you type, and not inside stored scripts: the window
prefix (`name:text` runs the text in another window), history recall (`!!`), map directions (`>enter`) and the line
quote (`` ` ``). They are in the table of [special characters](#the-special-characters) below.

## Commands

A command is a word that starts with the command character, `#`:

```
#ECHO Hello
#VAR gold 100
#LOOP 3 {north}
```

Command names are not case sensitive, and you can shorten them. `#VARIABLE`, `#VAR`, `#VA` and `#var` are the same command.
Each command has a shortest form (its **minimum abbreviation**): `#VA` for `#VARIABLE`, `#AL` for `#ALIAS`, `#TR` for
`#TRIGGER`. Any prefix of the name that is at least that long works. The minimum is shown on each command's reference page
and in the editor's hint line.

Use the full name in scripts you keep. `#ALIAS` is easier to read a year from now than `#AL`.

A number after the command character repeats a command:

```
#10 kill mound
```

This sends `kill mound` ten times, the same as `#REPEAT 10 {kill mound}`. See [[#REPEAT]].

### Unknown commands

A word that starts with `#` and is not a command is reported as an error (`Unknown command #FROBNICATE`) and is never sent to
the MUD. The same is true for commands that cannot work on this platform, such as [[#DDE]]. Either way azMUD tells you
once per command name and carries on with the script.

## Arguments

Most commands take arguments, separated by spaces. An argument can be written four ways.

| Form | Example | What it is |
|---|---|---|
| A bare word | `gold` | One word. Variables and functions in it are replaced by their values. |
| Braces | `{kill orc}` | Everything between the braces is one argument. Variables are replaced, but nothing is calculated. For a script argument, the braces hold the script, and it is read when it runs. |
| Quotes | `"kill orc"` | One argument, taken literally: **nothing** inside the quotes is replaced. The quotes are removed. |
| Parentheses | `(@hp < 50)` | An expression. It is calculated and the result is the argument. |

```
#VAR a 2
#VAR b @a+1
#VAR c {@a+1}
#VAR d "@a+1"
#VAR e (@a+1)
```

After these five lines, `@b` is `3`, `@c` is `2+1`, `@d` is the text `@a+1` and `@e` is `3`. A bare value is calculated when
it looks like an expression, so `b` and `e` are the same. Braces replace the variable but do not calculate. Quotes keep
everything as it is.

Braces nest, and a braced argument can run over many lines. This is how you write the body of a multi-line alias:

```
#ALIAS rest {
  sit
  sleep
}
```

When a command gets more words than it has arguments, the extra words are added to the last one. `#SHOW hello world` shows
`hello world`, and `#ECHO` and `#SAY` work the same way. Use braces when you want the words to be one argument:

```
#VAR people john mary joseph
#VAR people {john mary joseph}
```

The first line sets `@people` to `john`, with the default value `mary` in the class `joseph`. The second sets it to the
single value `john mary joseph`.

!!! tip "Quotes and %1"
    Do not put quotes around `%1`, `@var` or `$local` when you want their value. `#VAR message "%1"` stores the text
    `%1`. Write `#VAR message %1`. In azMUD (as in cMUD) a value such as `%1` is read when the script runs, so a word that holds
    a `;` or a `{` cannot change what the script does.

## Comments

Comments are for you. azMUD ignores them.

```
// This line is a comment
#ECHO one   // so is the end of this line
/* and so is
   this block */
#ECHO two
```

A `//` starts a comment at the start of a statement, or after code when spaces are on both sides of it. A `//` inside a
word is not a comment, so web addresses and class paths such as `#VAR //Pkg/Class/name value` are safe. A `/* ... */` block
comment must start a statement.

## Quoting special characters

The quote character `~` (tilde) makes the next character an ordinary one.

```
#ECHO ~@hp costs ~%1 ~; ~{free~} ~~
```

This shows `@hp costs %1 ; {free} ~`. Use it to send `@`, `%`, `;`, braces or `~` to the MUD as they are, and to stop a word
being read as an alias (`~kill`).

An `@name` that is not a variable is sent as it is in text for the MUD, so `say mail zugg@example.com` works as typed.
Inside a command's arguments, an unknown variable becomes empty text.

## The special characters

Some characters mean something to azMUD wherever they appear in a script.

| Character | Name | What it does |
|---|---|---|
| `#` | Command | Starts a command: `#ECHO hi` |
| `;` | Separator | Ends a statement |
| `@` | Variable | Reads a variable (`@hp`) or calls a function (`@name(1,2)`) |
| `%` | Parameter | Starts a function (`%len(x)`), a predefined variable (`%char`) or a parameter (`%1`) |
| `$` | Local | A local variable or named parameter: `$target`. Always `$`. |
| `.` | Movement | Starts a speedwalk or a path: `.3n2e`, `.shop` |
| `~` | Quote | Makes the next character plain |
| `!` | History | On the command line, repeats a command from the history: `!!` (the last one), `!3` (number 3), `!k` (the last one starting with `k`) |
| `:` | Focus | On the command line, a window prefix: `name:text` (runs in that window and switches to it), `:name:text` (runs there without switching), `::text` (back to this window) |
| `>` | Map direction | On the command line, sends moves the mapper cannot recognise and tells it they are moves: `>enter>e` |
| `&` | Database | `&Field` reads a field of the current database record. In a trigger pattern, `&var` captures into a variable. |
| `/` | Class | Separates class names in a path: `@combat/hp` |
| `` ` `` | Line quote | At the start of the command line, sends the whole line to the MUD as it is |

### Changing them

Some MUDs use these characters in their own text. In **Preferences > Scripting > Special Characters** you can change the
command, separator, variable, parameter, movement, quote, history, focus, map direction and line quote characters, and switch
each one off with its Enabled box. A switched-off character is plain text on the command line.

Scripts can change them too. [[#DEFAULT]] puts the standard characters back (keeping the old ones for [[#NODEF]] to
restore), and `#DEFAULT {xx$}` sets the third one to `$`.

!!! warning "Changes apply to the command line only"
    The characters you choose affect what you **type**. Aliases, triggers and every other stored script are always read
    with the standard characters, so a script written for one profile works in any other. Write stored scripts with `#`, `;`,
    `@` and `%`, whatever the command line uses.

Position 10 of [[#DEFAULT]] sets the class character of the command line (`@Class/name`). Stored scripts always use `/`.

## The smart command line

The **Smart command line** preference (on by default) lets you type MUD text freely. When what you type does not read as a
script, azMUD sends it to the MUD exactly as typed.

```
say {oops
```

That has an unclosed brace, which would be a syntax error in a script. Because the first word, `say`, is neither a command
nor an alias, azMUD sends the line to the MUD unchanged and shows no error.

The rules:

- If the line reads as a valid script, it runs as one.
- If it does not, and the first word is not a `#command` or an alias, it goes to the MUD as typed. Spaces and quotes are kept.
- If it does not read as a script and starts with a `#command` or the name of an alias, you get the syntax error. You meant
  it as a script.
- A `name:` prefix only counts when a window of that name is open (with the preference off, any `name:` is a prefix).

Turn the preference off (Preferences > User Interface > Command line) and every line is parsed as a script. Ctrl+K checks the
line in the command line without running it. See [Debugging](debugging.md).

## Turning parsing off

Sometimes you want to type text with `#`, `;` and `@` in it and have none of it read as script, for example pasting a chat
log. [[#VERBATIM]] switches parsing off, so everything you type is sent to the MUD as it is.

```
#VERBATIM 0
```

Parsing is off. The parse button at the right of the command line is struck out, and the empty command line says so.
Ctrl+R and Options > Parse switch it on and off too. Because everything you type now goes to the MUD, typing
`#VERBATIM 1` does not switch parsing back on: press Ctrl+R, or run `#VERBATIM 1` from a button or a key.

This setting only affects what you type. Scripts that run from triggers, aliases and buttons are unaffected.

A trigger can also have the **verbatim** option, which is a different thing: it matches the trigger's *pattern* literally,
with no wildcards. See [Trigger patterns](patterns.md).

If you only need to send one line as it is, start it with the line quote character:

```
`#this goes to the MUD, hash and all
```

## Names

Names of variables, functions, aliases and classes are not case sensitive. `@HP` and `@hp` are the same variable. A name is
made of letters, digits and `_`. It ends at the first other character, except that `.` continues a path into a record or list:
`@char.name` is the `name` key of the variable `char`.

## Where to go next

- [Expressions](expressions.md) explains `(...)`, operators and the difference between text and numbers.
- [Variables](variables.md) covers `@name`, `$local` and how a value is stored.
- [Control flow](control-flow.md) covers `#IF` and the loops.
