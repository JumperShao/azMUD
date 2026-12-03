# Debugging

When a script does not do what you expect, azMUD gives you four things to look at: the **debugger window**, the **messages**
scripts report, the **syntax check**, and the **hints** in the script editor. This page goes through them in the order you
will want them.

## Catch mistakes while you type

The script editor in the package editor helps before a script ever runs.

- **Highlighting.** Commands, `@variables`, `%functions`, operators, strings and comments each have their own colour. A wrong
  colour is often the first sign of a missing quote or brace. You can change the colours in Preferences > Styles > Syntax
  Editor.
- **Completion.** Typing `#` and a letter lists the commands, `%` the functions and predefined variables, `@` your variables
  with their values and `$` the locals of the script. Ctrl+Space opens the list anywhere. Enter or Tab inserts the choice.
- **The hint line.** Under the script, a line shows the syntax of the function whose parentheses hold the caret. Outside a
  function it shows the syntax of the command of the current statement, and which argument the caret is in. Hint lines are
  how you learn that `#WAITFOR` takes a timeout, or what order `%copy` wants its arguments in.
- **Error underlines.** A script that does not parse is underlined, and the status bar shows the first problem.
- **Brackets.** The bracket at the caret and its partner are highlighted, red when it has none. Multi-line `{...}` blocks fold.
- **F1** opens the reference page of the command or function under the caret. **F12**, or Ctrl-click (Cmd-click on a
  Mac) on a name, opens the setting it refers to: a variable, a function, an alias, an event or a class. Hovering a name shows
  its current value.

![The package editor with the hint line](../images/shots/script-editor-hints.png){ .shot }

*The script editor: highlighting, and the hint line under the script.*

## Check the syntax

Check syntax (Ctrl+K, Cmd+K on a Mac) parses the script without running it. The status bar shows the first problem and the caret
goes to it. On the command line, Ctrl+K checks what you have typed so far in the same way.

To check **everything**, choose Tools > Check Scripts. It parses every script and pattern in the session and its packages:
aliases, triggers and their states, buttons, events, functions, macros, alarms and menu items. Lua goes through the Lua
compiler, and trigger patterns through the pattern compiler. The report lists errors and warnings with line and column. Double-click
one to open the setting with the caret on the problem. Use **Check Again** after fixing, and **Show warnings** to include the
less serious ones. Copy and Save keep the report.

The same report points out zMUD syntax that cMUD and azMUD do not accept. See
[Coming from cMUD or zMUD](migrating-scripts.md).

### Errors and warnings

An **error** is a syntax mistake. The rest of the script still runs where it can. A **warning** is something that looks wrong
but runs.

| Message | What it means |
|---|---|
| `Missing closing brace '}'` | A `{` was never closed. |
| `Unknown command #FROBNICATE` | There is no such command. It is never sent to the MUD. |
| `Unknown function %nosuch` | There is no such function. |
| `#ELSE without a matching #IF` | `#ELSE` or `#ELSEIF` has no `#IF` before it. |
| `Empty expression` | `( )` with nothing in it. |
| `'@name = value' is not valid in cMUD (write 'name = value')` | You assigned with an `@`. azMUD runs it anyway. |
| `Division by zero` | An expression divided by zero. The script stops. |
| `Script nesting too deep` | Something calls itself, or braces nest absurdly. Calls stop at 200 levels. |
| a command `is not supported on this platform` | Windows-only commands such as `#DDE`. The script carries on. |

Lua errors name the setting, its class and the line, for example
`Lua error in alias "heal" (Magic) line 2: attempt to call a nil value (global 'sned')`.

!!! tip "The smart command line hides some errors"
    If what you type does not parse and starts with a word that is not a command or an alias, azMUD sends it to the MUD as typed
    instead of showing an error. If a script you typed seems to do nothing, start it with `#` or run Ctrl+K on it.

## The script debugger

The debugger shows what scripts are doing as they run. Open it with [[#DEBUG]], or Window > Script Debugger. It has a window of
its own and can dock at the bottom of the session.

![The script debugger showing a trace](../images/shots/debugger.png){ .shot }

*The script debugger with a trace of a trigger firing.*

The **Show** list on the left chooses what is recorded. Tick what you need:

| Category | Shows |
|---|---|
| Session text | the text of the session |
| Debug messages | what scripts write with `#DEBUG` |
| Watches | the values of `#WATCH` expressions as they change |
| Errors | script errors |
| Thread start, end and resume | every script that starts (`command line started`, `trigger "x" started`, `thread 3 "worker" started`), ends, is stopped, suspended or waiting in `#WAIT`, and resumes |
| Triggers | which triggers matched, with their `%1`... captures |
| Line changes | `"original" -> "new"`, and gags |
| ANSI codes | the colour codes of each line, as colour triggers see them |
| Raw input and output | the bytes sent and received, with telnet commands named |
| Text sent | what azMUD sent to the MUD |
| Variable changes | `@hp: 100 -> 95`, and other settings that change |
| Compiles | when a script is parsed |

Debug messages, watches and errors are always recorded. The other categories are recorded while debugging is on, which it is
once the window has been shown. Passwords never appear in the debugger.

**Double-click a Triggers entry** to open that trigger in the Package Editor: its node is selected, the Script tab is shown,
and the jump goes into the editor's Back/Forward history. Other kinds of entries do nothing when double-clicked.

Under the Show list is a **class tree**. Untick a class to hide the messages of everything in it, which helps when one noisy
package buries the rest. **Refresh** reads the classes again. The search box above the messages shows only the entries that
contain its text, and tells you how many matched. **Add Separator** puts a bar in the list, and one is added for each command
you type. **Clear** empties it, and **Save** writes the entries on show to a file. The debugger keeps the last 5000 entries.

Two tabs go beyond scripts. The **GMCP** tab lists the packages the MUD sent, the data stored for the selected one and what
the client told the MUD it supports. The **MXP** tab shows the elements and entities the MUD defined.

### Writing to the debugger

[[#DEBUG]] writes a message to the debugger, and `#DEBUG -` adds a separator. Put them in a script to see which branch ran:

```
#IF (@hp < 50) {#DEBUG low hp branch;cast heal} {#DEBUG normal branch}
```

This writes one message or the other to the debugger and does not show anything in the output window.

`#DEBUG 0` turns recording off, and `#DEBUG 1` on again.

### Watching values

[[#WATCH]] adds an expression to the watch list. The debugger shows its value and updates it when the value changes:

```
#WATCH @hp
#WATCH @hp / @maxhp * 100
#UNWATCH @hp
```

The first two add expressions to the list, and [[#UNWATCH]] removes one. `#WATCH` with no argument lists what you watch.

### Seeing what the MUD sent

[[#DEBUGFILE]] writes the raw data received and sent to files. Open the Raw input and output category in the debugger first:
it is often enough. Telnet negotiation is shown by name, for example `telnet: GMCP (201) on, done by the MUD`.

## Debugging by hand

Sometimes the quickest check is to print.

```
#ECHO hp is [@hp] and target is [@target]
```

The brackets show an empty variable as `[]`. When a script misbehaves, the cause is usually one of these:

- **The trigger did not match.** Add `#ECHO matched` as the first command. If it never shows, test the pattern in the editor's
  Test tab. See [Trigger patterns](patterns.md).
- **The trigger is off.** Its class may be disabled. `#TRIGGER` on its own lists your triggers.
- **A variable has a different value than you think.** `#VAR name` shows it. [[%defined]]`(name)` tells you whether it exists
  at all, and [[%null]]`(@name)` whether it is empty.
- **A quoted `%1`.** `"%1"` is the text `%1`. See [zScript basics](zscript-basics.md#arguments).
- **Case.** Text comparisons with `=` ignore case, so `@name = "zugg"` is true for `Zugg`.
- **Integer division.** `5 / 2` is 2. See [Expressions](expressions.md#numbers-and-text).
- **A timeout cancelled the script.** A `#WAITFOR` with a timeout and no timeout block ends the script when time runs out.
  See [Threads and timing](threads.md).
- **Another trigger got there first.** A trigger with the `stop` option ends testing for lower-priority ones.

!!! tip "Let Claude look"
    The [Claude assistant](assistant.md) can read your settings and variables, check a script with azMUD's own parser, run it in a
    sandbox against lines you give it, and tell you what it sent and showed. Describe what is wrong and what you expected.

## Stopping a script

Esc stops every running script, including threads and waits. If a script loops for ever, it is stopped by the loop limit of a
million rounds, and a script that runs for a long time without waiting gives way to the rest of azMUD every 50
milliseconds, so Esc always works. `#STOP name` ends one thread. See [Threads and timing](threads.md).
