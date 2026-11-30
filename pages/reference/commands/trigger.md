---
summary: "Defines a trigger: commands that run when text matching a pattern arrives from the MUD."
syntax:
  - "#TRIGGER"
  - "#TRIGGER [id] {pattern} {commands} [class] [options]"
  - "#TRIGGER [id] (expression) {commands} [class] [options]"
categories: [Triggers and events]
related: ["#TEMP", "#CONDITION", "#STATE", "#SET", "#REGEX", "#ONINPUT", "#MXPTRIG", "#UNTRIGGER", "#T+", "#T-", "#ALARM", "#WAITFOR", "#GAG", "#SUBSTITUTE", "#COLOR", "#CLASS"]
---

A trigger watches the text the MUD sends you and runs commands when a line matches its pattern. Triggers are how you
automate a game: drink when you are thirsty, colour your friends' names, count your kills, speedwalk when a mob arrives.
`#TRIGGER` creates one from a script; the same trigger can be made in the trigger editor, and aliases, loops and other
scripts can all define them. `#ACTION` is another name for the same command.

With no arguments, `#TRIGGER` lists the triggers you have.

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. A short name for the trigger, written without braces (quotes are fine). Without one, other commands refer to the trigger by its pattern. An id lets several triggers share a pattern, and is how [[#T+]], [[#T-]], [[#CONDITION]], [[#STATE]], [[#SET]] and [[#UNTRIGGER]] refer to it. |
| `pattern` | The text to look for, in braces. It uses the pattern syntax below, unless the `regex` option is set. `@variable` is replaced by its value before matching. A pattern in parentheses instead of braces is an expression trigger (see below). |
| `commands` | The commands to run when the pattern matches, in braces. |
| `class` | Optional. The class to put the trigger in, created if it does not exist. The default is the current class (see [[#CLASS]]). Use `""` to skip it when you need `options`. |
| `options` | Optional. Words separated by `\|`, spaces or commas, in one quoted argument or as several arguments. See the table below. |

Defining a trigger with the same id (or, without an id, the same pattern) again replaces the first one.

## Options

| Option | Meaning |
|---|---|
| `nocr` | Do not test at the end of each line. |
| `prompt` | Also test text that arrives without an end of line, such as a prompt. The trigger still tests complete lines unless you add `nocr`. When a prompt it has already tested is then ended by a newline with no new text, it is not tested again. |
| `case` | The pattern is case sensitive. |
| `verbatim` | The pattern is matched literally, with no wildcards. |
| `notrig` | While this trigger's script runs, including any time it waits ([[#WAIT]]), other triggers cannot fire. (The opposite of "Trigger on Trigger" in the editor.) |
| `color` or `ansi` | The pattern contains ANSI colour sequences. `%e` stands for the escape character. |
| `disable` | The trigger starts disabled. |
| `stop` | Triggers of lower priority are not tested after this one fires. |
| `pri=n` or `priority=n` | The priority. Triggers with smaller numbers are tested first. |
| `regex` | The pattern is a regular expression. |
| `repeat` | Fire for every match in the line, not only the first. |
| `temp` | Delete the trigger after it fires once (see [[#TEMP]]). |
| `line=colour` | The colour the line starts in must match. |
| a type word | The type of the trigger's first state, for example `alarm`, `telnet\|param=200`, `gmcp`, `mxp`, `loopexp`. See Trigger types. |

## Pattern syntax

| Pattern | Matches |
|---|---|
| `*` | Any text, including none. |
| `?` | Any single character. |
| `%d` | Digits. |
| `%n` | A number, with an optional sign. |
| `%w` | Letters (a word). |
| `%a` | Letters and digits. |
| `%s` | White space. |
| `%x` | Characters that are not white space. `%y` is the same but may also match nothing, so it matches at the start or end of the line. |
| `%p` | Punctuation and symbols. `%q` is the same but may also match nothing. |
| `%t` | A direction command. |
| `%e` | The escape character. |
| `[abc]`, `[a-z]` | One or more characters from the list or range. `[^abc]` is any characters except those. |
| `^`, `$` | The start and the end of the line. `$` alone matches a blank line. |
| `(pattern)` | Captures what it matches as `%1`, `%2` and so on. `($name:pattern)` also gives the capture to the commands as the local variable `$name`. |
| `~` | Takes the next character literally, so `~?` matches a question mark and `~~` a tilde. |
| `{a\|b\|c}` | Any one of the alternatives. Wildcards do not work inside. |
| `@list` | Any item of a string list variable, or any key of a record. |
| `{^text}` | Does not match `text`. |
| `&nn` | Exactly `nn` characters. |
| `&name` | Stores what `*` matches in the variable `name`. Another wildcard goes after the `&`, as in `&%dGold`. Use braces to end the name: `&%d{Gold}gp`. Records and database fields can be targets: `&char.Gold`. |
| `%/regex/%` | A regular expression inside the pattern. |
| `%1` to `%99` | TinTin style: any text (at least one character), captured as that number. `{%1 follows you}` sets `%1` to the name. A lone `%3` gives empty `%1` and `%2`. |
| `${name}` | The value of a local variable of the script that creates the trigger, written into the pattern once. `$name` without braces works the same when that local exists; otherwise `$` is the end of the line. |
| `%%function()` | The text the function returns, matched literally: `%%eval(@n+1) apples` matches `6 apples` when `@n` is 5. |

In the commands, `%1` to `%99` are the captured parts (`&` captures count too), `%t1` to `%t99` are the captures from
any state of a multi-state trigger, and `%line` is the whole line. Write `%1` without quotes around it.

When an alias or another script creates the trigger, as in cMUD:

- `%1` in the pattern stays a wildcard, and `%1` in the commands is the trigger's own capture.
- `%%1` in the commands is the creating alias's `%1`, and `$local` values are put in as the trigger is created:
  `#ALIAS hunt {$who=%1;#TEMP {^${who} arrives} {kill %%1}}` makes `hunt orc` create a trigger on `^orc arrives`
  that sends `kill orc`.
- Preferences › Scripting › "zMUD compatibility: %1 and %%1 in settings made by scripts" brings back zMUD's way, where
  the alias's `%1` is put in everywhere: `#ALIAS hunt {#TEMP {%1 arrives} {kill %1}}`.

## Trigger types

A trigger normally has the type Pattern. The type word in `options` chooses another one for the first state, and
[[#CONDITION]] adds more states:

| Type word | The trigger fires for |
|---|---|
| `pattern` | A line from the MUD that matches (the default). |
| `exp`, `expression` | A pattern written in parentheses: `#TRIGGER (@a=1) {...}` fires when a variable change makes the expression true. It fires again only after the expression has been false. |
| `alarm` | A time, like [[#ALARM]]. The "pattern" is the time. |
| `input`, `commandinput`, `oninput` | A command you type. See [[#ONINPUT]]. |
| `mxp` | An MXP tag. See [[#MXPTRIG]]. |
| `telnet`, `gmcp` | A telnet option or GMCP message. `param=n` gives the option number. |
| `skip`, `wait`, `duration`, `manual`, `looppat`, `looplines`, `loopexp`, `within`, `reparse` | Later states of a multi-state trigger: skip lines, wait, last for a time, wait for manual advance, loop over lines or repeat while an expression holds, stay in effect a number of lines, or test the line again. |

## Examples

```
#TRIGGER {chats} {#COLOR red}
```
Colours any line that contains `chats` red.

```
#TRIGGER {^Username:} {#CH}
#TRIGGER {^Password:} {#PW}
```
Logs in when the MUD asks for the character name and the password.

```
#TRIGGER {^You get (%d) coins} {split %1} autosplit
```
Splits coins as you pick them up. The trigger is in the class `autosplit`, so `#T- autosplit` turns it off.

```
#TRIGGER {^~[&hp/&{maxhp}hp &mana/&{maxmana}ma~]} {#IF (@hp < @maxhp/10) {cast 'heal'}} "" "prompt"
```
Reads your hit points and mana from the prompt into variables, and heals when the hit points are under a tenth.

```
#TRIGGER heal {^You feel sick} {drink antidote} "" "disable"
#T+ heal
```
A disabled trigger with an id, switched on when needed.

```
#TRIGGER {Char.Name (%w)} {#VAR CharName %1} "" {telnet|param=200}
```
A telnet trigger: runs when option 200 data matching the pattern arrives.

```
#TRIGGER (@hp < 50) {drink potion}
```
An expression trigger: fires when `@hp` drops under 50, and again the next time it drops under 50 after being 50 or more.

## Differences from cMUD

- azMUD also accepts the option words `repeat`, `temp` and `ansi`, and the type word `gmcp`.
- A trigger of type `alarm` is stored as an alarm, as in the alarm editor.
- A bare `$name` in a pattern is the local's value when that local exists. The older cMUD source reads it as the end of
  the line (which cannot match there); the cMUD forum shows `$mob=orc;#TRIGGER {$mob arrives}` working.
