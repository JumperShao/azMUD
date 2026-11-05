# Scripting

azMUD has two scripting languages and an assistant that writes scripts for you.

- **zScript** is the language of cMUD and zMUD. It is the language of aliases, triggers and everything you type on the
  command line, and scripts you bring from cMUD run unchanged.
- **Lua** (version 5.4) is a general-purpose language. Use it when a job needs real data structures, functions or
  callbacks. It can do everything zScript can through the `azmud` and `zs` objects.
- **Claude** is an AI assistant built into azMUD. You describe what you want and it writes, tests and proposes settings
  for you. See [The Claude assistant](assistant.md).

This section teaches the languages. The [Guides](../guides/index.md) cover the editors and windows where you use them,
and the [Reference](../reference/index.md) has one page for every command and function.

## A first script

Type this on the command line, then press Enter:

```
#ECHO Hello from azMUD
```

`#ECHO` is a command (it starts with `#`) and shows its text in the output window. Nothing goes to the MUD.

Now give it a name so you can run it again:

```
#ALIAS hi {#ECHO Hello, %1}
```

Type `hi Zugg` and azMUD shows `Hello, Zugg`. An alias is a script with a name. `%1` is the first word you typed after
the name.

Finally, run a script when the MUD sends a certain line:

```
#TRIGGER {^You are hungry} {eat bread}
```

Every time a line starting with `You are hungry` arrives, azMUD sends `eat bread` to the MUD. The text inside the
braces after the pattern is the trigger's script. Anything in a script that is not a command is sent to the MUD.

## Where scripts live

A script is just text. It runs when something happens, and what happens depends on the kind of setting that holds it.

| Setting | The script runs when |
|---|---|
| Alias | you type its name on the command line, or another script calls it. See [[#ALIAS]]. |
| Trigger | a line from the MUD matches its pattern, or its expression becomes true. See [[#TRIGGER]]. |
| Alarm | a time comes. See [[#ALARM]]. |
| Event handler | azMUD or a script raises the event. See [[#EVENT]] and [[#RAISEEVENT]]. |
| Function | an expression calls it: `@name(arguments)`. See [[#FUNCTION]]. |
| Macro (key) | you press the key. See [[#KEY]]. |
| Button | you click it. See [[#BUTTON]]. |
| Menu item | you choose it. See [[#MENU]]. |
| Class | the class is switched on or off (its OnEnable and OnDisable scripts). |

You create these settings in the package editor (see [Guides](../guides/index.md)) or from a script with the commands
above. Both ways make the same settings. A script can create other settings, so an alias can define triggers, and so on.

The same language runs in all of them. The only difference is what the script receives: an alias gets the words you
typed in `%1`, `%2`..., a trigger gets the parts of the line it matched, and an event gets its own arguments.

## The command line is a script

Whatever you type on the command line is a zScript script. That is why this works:

```
kill orc;get all corpse;#ECHO done
```

The `;` separates three statements. The first two are not commands, so azMUD sends them to the MUD. The third is a command
and runs inside azMUD. You can test any script by typing it, and try out an expression with [[#EVALUATE]]:

```
#EVALUATE 3*(4+1)
```

This shows `15`. Write the expression without spaces, or put it in parentheses (`#EVALUATE (3 * (4 + 1))`): spaces
separate a command's arguments.

The command line is also smart. If what you type does not look like a script, azMUD sends it to the MUD as typed instead
of showing a syntax error. The details are in [zScript basics](zscript-basics.md#the-smart-command-line).

## zScript or Lua

Pick the language that suits the job. You can mix them freely, and a single session can have both.

| Choose zScript when | Choose Lua when |
|---|---|
| the script is short: send a command, set a variable, colour a line | the script needs loops over data, tables, or string handling beyond what `%functions` give you |
| you import scripts from cMUD or zMUD, or share them with people who use it | you want functions with local variables and early returns |
| you want the shortest path from idea to working trigger | you want to create triggers, timers or events with a function as the action |
| the editor's hints and the command reference should explain every word | you want JSON, GMCP tables or the map as Lua values |

Each setting in the package editor has a **Language** box. Choose Lua there and the whole script is Lua. A `#LUA` command
runs a piece of Lua from inside a zScript script, and Lua can run zScript with `azmud.zscript`. See [Lua scripting](lua.md).

## What to read next

<div class="grid cards" markdown>

- **[zScript basics](zscript-basics.md)**

    Commands, separators, braces, quotes, comments and the special characters.

- **[Expressions](expressions.md)**

    Arithmetic, comparison, logic, text, pattern matching and `%eval`.

- **[Variables](variables.md)**

    `@variables`, `$locals`, string lists, records and arrays.

- **[Control flow](control-flow.md)**

    `#IF`, `#SWITCH`, `#LOOP`, `#FORALL`, `#WHILE` and how to leave them.

- **[Functions](functions.md)**

    Calling `%functions`, and writing your own with `#FUNCTION`.

- **[Threads and timing](threads.md)**

    `#WAIT`, `#WAITFOR`, `#THREAD`, signals and what blocks.

- **[Trigger patterns](patterns.md)**

    Wildcards, captures, alternatives and regular expressions.

- **[Lua scripting](lua.md)**

    The `azmud` API, the `zs` object, and mixing Lua with zScript.

- **[Debugging](debugging.md)**

    The debugger, error messages, syntax checking and editor hints.

- **[The Claude assistant](assistant.md)**

    Let Claude write and test settings for you, and what it can see.

- **[Coming from cMUD or zMUD](migrating-scripts.md)**

    What is different, and what to check in an imported script.

</div>

If you are new to scripting, read the pages in order: basics, expressions, variables, control flow. The
[Tutorials](../tutorials/index.md) build complete scripts step by step, and [Getting started](../getting-started/index.md)
covers installing azMUD and connecting to a MUD.

The predefined variables (`%char`, `%line`, `%time` and the rest) are listed in
[Predefined variables](../reference/variables.md).
