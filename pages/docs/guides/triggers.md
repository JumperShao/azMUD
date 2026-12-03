# Triggers

A trigger watches the text the MUD sends you and runs commands when a line matches its pattern. Triggers are how you
automate a game: drink when you are thirsty, colour your friends' names, count kills, speedwalk when a mob arrives.

## Make a trigger

In the [package editor](package-editor.md), choose **New ▾ › Trigger**, type the **Pattern** and write the commands in
**Script Text**.

![A trigger in the package editor](../images/shots/editor-trigger.png){ .shot }

*A trigger: the pattern and its type at the top, the script below, the options in the More panel.*

The quickest way is from the game. Right-click a line in the output and choose **Create Trigger from Selection…** (or
**Create Trigger from This Line…** when nothing is selected). The editor opens on a new trigger with the Pattern wizard
showing that line, ready to mark the parts that change. **Actions › Make Trigger…** does the same from the menu bar.

From a script, use [[#TRIGGER]]:

```
#TRIGGER {chats} {#COLOR red}
#TRIGGER {^You get (%d) coins} {split %1} autosplit
```

The third argument is the class (`autosplit`), created if it is missing. A trigger with no id is named by its pattern;
define the same pattern again and the old trigger is replaced.

## Patterns

By default a pattern is a zMUD/cMUD pattern: plain text plus a few wildcards. A pattern matches anywhere in a line unless
you anchor it with `^` and `$`.

| Pattern | Matches |
|---|---|
| `*` | Any text, including none. |
| `?` | Any single character. |
| `%d` | Digits. |
| `%n` | A number, with an optional sign. |
| `%w` | Letters (a word). |
| `%a` | Letters and digits. |
| `%s` | White space. |
| `%x` | Characters that are not white space. |
| `%p` | Punctuation and symbols. |
| `%t` | A direction command. |
| `[abc]`, `[a-z]` | One or more characters from a list or range. `[^abc]` is any characters except those. |
| `^` and `$` | The start and the end of the line. `$` alone matches a blank line. |
| `(pattern)` | Captures what it matches as `%1`, `%2` and so on. |
| `{a\|b\|c}` | Any one of the alternatives. |
| `@list` | Any item of a string list variable. |
| `~` | Takes the next character literally: `~?` is a question mark, `~~` a tilde. |
| `&name` | Stores what `*` matches in the variable `name`. |

`@variable` in a pattern is replaced by its value before matching, and the trigger follows the variable when it changes.

Use `%1` to `%99` in the commands for the captured parts, `%0` for the whole match and `%line` for the whole line. A
capture can be given a name, `($hp:%d)`, which you then use as `$hp`. The full table of pattern characters is on the
[[#TRIGGER]] page.

### Regular expressions

For anything the wildcards cannot say, use a regular expression. Set **Type** to **Regex** in the editor, or add the
`regex` option from a script:

```
#TRIGGER {^(\w+) tells you, '(.*)'$} {#SHOW %1 said: %2} "" "regex"
```

You can also put a regular expression inside a normal pattern with `%/regex/%`. Parts in parentheses are `%1`, `%2`...,
and a named group `(?hp:\d+)` stores its match in the variable `hp`.

### Capture into variables

`&` stores a match straight into a variable before the script runs:

```
#TRIGGER {^HP: &hp/&maxhp$} {}
```

This sets `@hp` and `@maxhp` from a line such as `HP: 120/150`, with no script at all. Put another wildcard after the
`&` to restrict it: `&%dGold`. Use braces to end the name: `&%d{gold}gp`.

## Options

In the editor the options are check boxes (open **More** if you cannot see them); in a script they are words in the last
argument, separated by `|`.

| Editor | Script | Meaning |
|---|---|---|
| **Trigger on newline** | (default; `nocr` turns it off) | Test at the end of each line. |
| **Trigger on prompt** | `prompt` | Also test text that has no end of line, such as a prompt. Combine with `nocr` or the trigger can fire twice. |
| **On input** | | Also test the commands you type. |
| **Case sensitive** | `case` | The pattern is case sensitive. |
| **Verbatim** | `verbatim` | The pattern is matched literally, with no wildcards. |
| **ANSI colour** | `color` or `ansi` | The pattern holds ANSI colour codes; `%e` is the escape character. |
| **Repeat within line** | `repeat` | Fire for every match in the line, not just the first. |
| **Stop further processing** | `stop` | Do not test triggers of lower priority after this one fires. |
| **Temporary** | `temp` | Delete the trigger after it fires once. |
| **Trigger on trigger** | (off is `notrig`) | Other triggers can fire while this trigger runs (on text it prints, for example). |
| **Line colour** | `line=colour` | The line must start in that colour. |
| | `disable` | The trigger starts disabled. |
| **ID** | an id before the pattern | A short name for [[#T+]], [[#T-]], [[#STATE]] and [[#CONDITION]]. |
| **Priority** | `pri=n` | Triggers with a smaller number are tested first. |

**When a new trigger takes effect.** A trigger you create or enable from inside another trigger's script
(`#TRIGGER`, `#T+`, or the editor's enable toggle) does **not** test the line currently being processed — it
starts on the next line. Disabling a trigger (`#T-`) takes effect immediately, even on the current line.

**Prompts.** A prompt is a line without a line ending. azMUD treats text as a prompt when the MUD sends a go-ahead or
end-of-record marker, or after 250 milliseconds with nothing more. A prompt trigger therefore needs **Trigger on prompt**:

```
#TRIGGER {^~[&hp/&{maxhp}hp &mana/&{maxmana}ma~]} {#IF (@hp < @maxhp/10) {cast 'heal'}} "" "prompt"
```

**Colour triggers.** To match on the colour of the text, tick **ANSI colour** and write the colour codes in the pattern,
or set **Line colour** to match lines that start in a colour. The Test Pattern tab tests colour triggers on the plain text.

## Trigger types

Every trigger has a type, chosen in the **Fires on** box of the first state.

| Type | Fires on |
|---|---|
| Pattern | A line (or prompt) from the MUD that matches. The default. |
| CommandInput | A command you type, before it is sent. See [[#ONINPUT]]. |
| Expression | A variable change that makes the expression true: `#TRIGGER (@hp < 50) {drink potion}`. |
| Alarm | A time, like [[#ALARM]]. See [timers](timers.md). |
| Mxp | A closed MXP tag. See [[#MXPTRIG]] and [protocols](protocols.md). |
| Gmcp | A GMCP message whose package name matches. See [protocols](protocols.md). |
| Telnet | A telnet subnegotiation of the option number in the parameter. |

A trigger that fires on a command you type can change it: use [[#NOINPUT]] to stop the command being sent, or
[[#GAG]] to hide only its echo.

## Multi-state triggers

A trigger can have several **States**, each with its own type, pattern and script. The trigger starts in state 1; when
that state fires, it moves to the next, and after the last it starts again. Use **Add state** to add one.

| State type | Behaviour |
|---|---|
| Pattern | Fires on a matching line. |
| WithinLines (N) | Must match within N lines, otherwise the trigger starts again. |
| NextLine | The same as WithinLines with N = 1. |
| Skip (N) | Ignores N lines, then waits for the pattern. |
| Wait (ms) | Ignores lines for that long. With an empty pattern, fires when the time is up. |
| Duration (ms) | Fires on every match within the time window, then moves on. |
| LoopPattern (N) | Fires on the next N matches. |
| LoopLines (N) | Fires on every match within the next N lines. An empty pattern matches every line. |
| Reparse | Tests the same line again against the next state. |
| Expression, LoopExpression | Fire when an expression is true. |
| Alarm | Fires at a time. |
| Manual | Fires only when a script advances it. |

Inside a state's script, `%1` are that state's captures and `%t1` to `%t99` are the captures from every state that fired
in this round. [[#STATE]], [[#CONDITION]], [[#SUSPEND]] and [[#RESUME]] control a trigger from a script.

A multi-state trigger that reads a two-line score display:

```
State 1 pattern:  ^Your health:
State 2 pattern:  ^(%d)/(%d) hp          script: #VAR hp %1;#VAR maxhp %2
```

## The Pattern wizard

The **Pattern** tab builds a pattern from a sample line, so you do not have to write wildcards by hand. Type a line, or
pick a recent line from the MUD (**Recent…**), and press ++enter++. Then:

1. Highlight a part that changes, such as `120` in `You get 120 coins`.
2. Choose how it matches: exact text, `%d`, `%n`, `%w`, `%a`, `%s`, `%p`, `%x`, `*`, or a list of alternatives.
3. Tick **Save captured subpattern** to capture it as `%1`, `%2`…, and give it a **Name** if you want `$name`, or tick
   **into a variable (&)** to store it in a variable.

The pattern's parts show as coloured chips, and a banner says **PATTERN MATCHES!** or that it does not. **Merge** adds
another sample line to the pattern. **Next: Add Actions →** goes on to the **Wizard** tab, the script wizard, which builds
the script from steps: colour the line, capture to a window, send a command, gag, set a variable, play a sound,
highlight, substitute and more. The wizard shows the generated script, which you can still edit by hand in **Script
Text**. If you prefer the plain script box, tick **Hide wizard by default**.

## The trigger tester

The **Test Pattern** tab checks a trigger without waiting for the MUD. Type sample text, or pick a recent line (**Recent…**), and
press **Test Trigger**. It shows whether the trigger matches, the captures (`%1` to `%99` and named ones), every recent line
marked as matching or not, and the regular expression the pattern became.

![The Test Pattern tab matching sample lines](../images/shots/editor-trigger-tester.png){ .shot }

*Test Pattern: sample lines, which match, and what each capture holds.*

The tester uses your **Case sensitive**, **Verbatim** and **Repeat within line** options and your variables, so it
matches as a real trigger would. It tests the first state only.

## Changing and hiding text

Three commands change what you see. All of them work inside a trigger, and with a pattern argument they create the trigger
for you.

| Command | Effect |
|---|---|
| [[#GAG]] | Hides the line. `#GAG 2` hides this line and the next; `#GAG -1` removes the line before. |
| [[#SUBSTITUTE]] | Replaces the matched text. Triggers tested later still match the line as it was received. |
| [[#HIGHLIGHT]] and [[#COLOR]] | Make the line bold, or colour it. |

```
#GAG Zugg
#SUBSTITUTE Zugg CMUD-Guru
#TRIGGER {(*) tells you,} {#SUBSTITUTE {%1:}}
#TRIGGER {chats} {#COLOR red}
```

A gagged line is still received, so other triggers still see it. [[#GAGLOG]] keeps a line out of the log. To gag a whole
block of lines, see [[#GAGBLOCK]].

## Priorities

Triggers are tested in priority order, smallest number first. Use **Stop further processing** when a trigger should be the
last to fire on a line. In the editor, **View › Sort by Priority** shows the tree in that order.

## Examples

Heal at low hit points, using a prompt:

```
#TRIGGER {^<(%d)hp (%d)mana>} {#VAR hp %1;#VAR mana %2;#IF (@hp < 100) {cast 'cure light'}} "" "prompt"
```

Log in when the MUD asks (azMUD's AutoLog can set this up for you):

```
#TRIGGER {^Username:} {#CH}
#TRIGGER {^Password:} {#PW}
```

Count kills in a variable:

```
#TRIGGER {^You killed} {#ADD kills 1}
```

Send chat to its own window and keep it out of the main one:

```
#TRIGGER {^(*) tells you,} {#CAPTURE 1 tells;#GAG}
```

A poison trigger in the class `combat` that starts disabled and is switched on when you need it:

```
#TRIGGER poison {^You feel very sick} {quaff antidote} "combat" "disable"
#T+ poison
```

## Switching triggers off

[[#IGNORE]] (or **Options › Enable Triggers**, or the lightning-bolt button beside the command line) stops every trigger
from firing. [[#T-]] disables one trigger or a class. Use the check box in the tree for the same thing.

While you test, the **Script Debugger** (**Tools › Script Debugger**) traces every trigger as it fires.
