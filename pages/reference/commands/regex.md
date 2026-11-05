---
summary: "Creates a trigger whose pattern is a regular expression."
syntax:
  - "#REGEX [id] {pattern} {commands} [class] [options]"
categories: [Triggers and events]
related: ["#TRIGGER", "#ONINPUT", "#ACTION", "#TEMP", "#UNTRIGGER", "#SUBSTITUTE"]
---

`#REGEX` works like [[#TRIGGER]], except that the pattern is a regular expression instead of a zMUD pattern. Use it
when the line needs a precise match that `*` and `%w` cannot express: alternatives, repeats, optional parts.

## Parameters

| Parameter | Description |
|---|---|
| `id` | Optional. A name for the trigger, so you can find, change or remove it later. |
| `pattern` | The regular expression. It is tested against every line from the MUD and matches anywhere in the line, so add `^` and `$` to anchor it. |
| `commands` | What to run when the line matches. |
| `class` | Optional. The class the trigger is stored in. |
| `options` | Optional. The trigger options of [[#TRIGGER]] (`case`, `nocr`, `prompt`, `stop`, `pri=n`...). |

## Details

- Matching ignores upper and lower case unless the `case` option is given.
- Each pair of parentheses captures text into `%1`, `%2`... in the order of the opening parentheses. `(?:exp)` groups
  without capturing.
- `(?Varname:exp)` captures into the variable `Varname`, as `&Varname` does in a zMUD pattern.
- Variables written `@name` in the pattern are replaced by their value when the line is tested. To match a literal `@`,
  write `~@` (the `~` is zScript's quote character, not `\`).
- The usual regular expression syntax is supported: `. * + ? | [abc] [^a-z] ^ $`, and the escapes `\s \d \w \b`.
  As in cMUD's `#REGEX` help, `\a` is a letter (a-zA-Z), `\h` a hex digit (0-9A-F) and `\p` the `|` character; `\p{...}` is still a Unicode property. `\Q...\E` matches the text between literally.
- Matched text can be changed with [[#SUBSTITUTE]], coloured with [[#CW]] and so on, as in any trigger.

## Examples

```
#REGEX {a+} {#CW high,red}
```
Colours every run of `a` red.

```
#REGEX {(Zugg|Darker)} {#CW high,red}
```
Colours either name.

```
#REGEX {^(\d+)/(\d+) hp} {#VAR hp %1;#VAR maxhp %2}
```
Stores the numbers from a prompt such as `120/150 hp`.

```
#REGEX {^You have (?Gold:\d+) gold} {#SAY gold is @Gold}
```
Captures the number straight into the variable `Gold`.

## Differences from cMUD

- azMUD uses the .NET regular expression engine, with the cMUD forms above translated to it. Expressions written for
  PCRE work in nearly every case.
