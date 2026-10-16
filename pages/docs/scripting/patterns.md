# Trigger patterns

A trigger's **pattern** says which lines it reacts to. aMUD patterns are the ones cMUD and zMUD use: plain text with a few
wildcards. This page covers the pattern language itself. The [Triggers guide](../guides/triggers.md) shows the trigger editor, the Pattern
Wizard and the Test tab.

## The simplest pattern

A pattern with no wildcards matches a line that **contains** that text, anywhere in it, in any mix of upper and lower case:

```
#TRIGGER {tells you} {#ECHO someone is talking}
```

This fires on `Zugg tells you hi`, on `He tells you to leave` and on `TELLS YOU` too.

Three things to remember:

- A pattern is **not anchored**. It can match in the middle of the line. Use `^` and `$` to pin it down.
- Matching ignores case, unless the trigger has the `case` option.
- Characters that are special in regular expressions, such as `.`, `+`, `(`, `|` and `\`, are ordinary characters here.
  `1+1=2` matches the text `1+1=2`.

## Wildcards

| Token | Matches |
|---|---|
| `*` | any amount of text, even none, including spaces |
| `?` | exactly one character |
| `%d` | one or more digits |
| `%n` | a number, with an optional `+` or `-` |
| `%w` | a word: one or more **letters** |
| `%a` | one or more letters or digits |
| `%s` | white space (spaces and tabs) |
| `%x` | one or more characters that are not white space |
| `%y` | like `%x`, but may also match nothing |
| `%p` | one or more punctuation marks or symbols |
| `%q` | like `%p`, but may also match nothing |
| `%t` | a direction command (`n`, `north`, and so on, as set in your directions) |
| `%e` | the ESC character, for patterns that include colour codes |
| `[abc]`, `[a-z]` | one or more characters from the set or range. `[^a-c]` is one or more characters not in it. |
| `{one\|two}` | one of the listed strings |
| `{^text}` | does not match `text` |
| `&nn` | exactly `nn` characters of anything |
| `^` | the start of the line |
| `$` | the end of the line. A pattern of `$` alone matches a blank line. |
| `~c` | the character `c`, whatever it is: `~*`, `~[`, `~(`, `~~` |

Examples:

| Pattern | Matches | Does not match |
|---|---|---|
| `You get %d coins` | `You get 150 coins` | `You get many coins` |
| `Temp: %n` | `Temp: -15`, `Temp: +3` | `Temp: warm` |
| `^%w says` | `Zugg says hi` | `Zugg2 says hi` (the `2` is not a letter) |
| `^%a says` | `Zugg2 says hi` | |
| `{north\|south} gate` | `the south gate` | `the east gate` |
| `^{^You}` | `Zugg arrives` | `You arrive` |
| `~[test~]` | `a [test] b` | `a t b` |
| `100~%` | `100% sure` | |
| `a?c` | `abc` | `ac` |

!!! warning "%w is letters only"
    `%w` does not match digits, underscores or hyphens. For names that may contain them, use `%a` (letters and digits) or `%x`
    (anything up to the next space).

!!! note "Alternatives hold plain text"
    `{a|b}` lists text. Wildcards do not work inside the braces. To choose between patterns, use two triggers, or a
    [regular expression](#regular-expression-triggers).

`*` is greedy: it takes as much as it can while the rest of the pattern still matches.

```
#TRIGGER {^(*) says (*)} {#ECHO [%1] [%2]}
```

On `Bob says Alice says hi` this shows `[Bob says Alice] [hi]`. The first `*` took everything up to the last ` says `. Use a
tighter wildcard (`^(%w) says (*)`) when you want the first word.

## Captures

Parentheses **capture** the text that matched inside them. The commands of the trigger read the captures as `%1`, `%2` and so
on, numbered by counting `(` from the left:

```
#TRIGGER {^(%w) tells you '(*)'} {#ECHO %1 said: %2}
```

On `Zugg tells you 'hello there'`, `%1` is `Zugg` and `%2` is `hello there`. `%0` is the whole matched text.

Groups can nest. In `((%w) (%d))` on `abc 12`, `%1` is `abc 12`, `%2` is `abc` and `%3` is `12`.

!!! note "Do not quote %1"
    Write `#VAR who %1`, not `#VAR who "%1"`. Nothing expands inside quotes, so the second form stores the text `%1`.

### Named captures

Give a capture a name instead of a number. The name is a [local variable](variables.md#local-variables) in the trigger's
script. Write `($name:pattern)` with no space after the `(`:

```
#TRIGGER {^($who:%w) says ($msg:*)} {#ECHO $who: $msg}
```

On `Bob says hi there` this shows `Bob: hi there`. Named captures also count as `%1`, `%2`.

### Capturing into a variable

`&name` stores what matched in the **global** variable `name`, before the trigger's script runs. It works even for a trigger with
no script, which makes it the shortest way to read a number off a prompt:

```
#TRIGGER {You get &%dGold coins}
```

On `You get 1000 coins`, `@Gold` becomes `1000`. The wildcard goes straight after the `&`: `&%dGold` captures digits, and
a plain `&Gold` captures with `*`. Use braces to end the name: `&%d{Gold}gp`. `&name` captures count as `%n` too.

```
#TRIGGER {^~[&hp/&{maxhp}hp &mana/&{maxmana}ma~]} {#IF (@hp < @maxhp/10) {cast heal}} "" "prompt"
```

This reads a prompt like `[100/150hp 50/60ma]` into four variables on every prompt, and heals under a tenth of your
health. The `~[` and `~]` match literal brackets, and the `prompt` option makes the trigger look at lines that have no end
of line yet.

The target can be a field of a record: `&char.Gold` stores into the `Gold` key of the variable `char`.

## Variables in a pattern

`@name` in a pattern is replaced by the variable's value before the line is tested. When the variable changes, the pattern is
rebuilt.

```
target = orc
#TRIGGER {^@target$} {#ECHO the target is here}
```

This fires on the line `orc`. After `target = goblin`, it fires on `goblin` instead.

If the variable holds a **list**, the pattern matches any item of the list. If it holds a **record**, it matches any key:

```
friends = {Zugg|Darker|Fang}
#TRIGGER {^@friends arrives} {#ECHO a friend came}
```

This fires on `Darker arrives`, and not on `Bob arrives`. Write `({@friends})` to capture which one it was.

If there is no such variable, the `@name` is matched as plain text, so an e-mail address in a pattern still works.

## Functions and regular expressions inside a pattern

Two forms drop into the middle of an ordinary pattern:

- `%%function(...)` runs a function and matches the text it returns, literally: `^%%eval(@n+1) apples` matches `6 apples` when `@n` is 5.
- `%/regex/%` holds a regular expression: `%/\d{3}/%x` matches three digits and then an `x`.

## Options

The options of a trigger change how its pattern is used. They are checkboxes in the editor and words in the last argument of
`#TRIGGER`:

| Option | Effect |
|---|---|
| `case` | the pattern is case sensitive |
| `nocr` | do not test at the end of each line |
| `prompt` | also test text that has no end of line yet, such as a prompt. The trigger still tests complete lines unless you add `nocr`; a prompt it has already tested is not tested again when only the end of line follows. |
| `verbatim` | match the pattern text literally, with no wildcards |
| `regex` | the pattern is a regular expression |
| `color` or `ansi` | the pattern contains colour codes, and `%e` is the ESC character |
| `stop` | lower-priority triggers are not tested after this one fires |
| `pri=n` | the priority: smaller numbers are tested first |
| `repeat` | fire for every match in the line, not just the first |

See [[#TRIGGER]] for all of them. Use `#TRIGGER {...} {...} "" "case|stop"` to set them from a script.

## Regular expression triggers

When wildcards are not enough, you can write the pattern as a regular expression. Use [[#REGEX]] or the `regex` option:

```
#REGEX {^(\d+)/(\d+) hp} {#VAR hp %1;#VAR maxhp %2}
```

On `120/150 hp` this stores 120 in `@hp` and 150 in `@maxhp`.

- aMUD uses the .NET regular expression engine. Patterns written for Perl or PCRE work in nearly every case.
- `(?:...)` groups without capturing. `(?<name>...)` is a named group.
- `(?Gold:\d+)` captures into the **variable** `Gold`, the same job as `&Gold` in a wildcard pattern.
- `@variable` in the regex is replaced by its value. To match a literal `@`, write `~@`, not `\@`.
- Matching ignores case unless the `case` option is on. `(?-i)` at the start makes it case sensitive for the pattern.
- `\Q...\E` matches the text between them literally. [[%quoteregex]] does the same for a variable's value.

!!! warning "cMUD's old escapes"
    cMUD's help gives `\a` as a letter, `\h` as a hex digit and `\p` as a pipe. aMUD does not: `\h` is a space or a tab, as in PCRE.
    Write `[a-zA-Z]`, `[0-9a-fA-F]` and `\|`.

## Testing a pattern from a script

Three tools test text against a pattern without a trigger.

`=~` in an expression uses a wildcard pattern. The captures are `%pat(1)`, `%pat(2)`:

```
#IF ("Zugg is here" =~ "(%w) is here") {#ECHO %pat(1)}
```

This shows `Zugg`. [[%pat]] has the details.

[[%match]] does the same and stores the captures in variables you name. It returns the position of the match, or 0:

```
#IF (%match(%line, "^(%w) tells you", $who)) {#ECHO from $who}
```

[[%regex]] is `%match` with a regular expression:

```
#IF (%regex(%line, "^(\d+)/(\d+)hp", $cur, $max)) {#ECHO $cur of $max}
```

Both accept `$name` for a local variable, and a `($name:...)` capture in the pattern fills the local `$name` too. They do
not set `%pat`; only `=~` does.

## Triggers that are not text patterns

A trigger can watch something other than text. Put the **expression** in parentheses instead of braces:

```
#TRIGGER (@hp < 50) {drink potion}
```

This fires when the expression becomes true, here when `@hp` drops under 50. It fires again only after the expression
has been false in between. A trigger can also be an alarm, a typed command ([[#ONINPUT]]), an MXP tag or a
GMCP message. The `#TRIGGER` page lists the types, and [[#CONDITION]] chains several states into one trigger.

## Safety

!!! danger "Anchor patterns that run text"
    A trigger such as `#TRIGGER {tells you '(*)'} {#EXEC %1}` runs whatever anybody tells you. Anchor the pattern with `^`, name
    the sender (`^Zugg tells you '(*)'`), and think about what other players can make the line say before you run
    text from the MUD as a script.

## Testing in the editor

The trigger editor has a **Test** tab. Type or paste lines of MUD output and it shows which match and what each capture
caught, without waiting for the MUD. The Pattern Wizard builds a pattern from a line you click. See the
[Triggers guide](../guides/triggers.md). The [Claude assistant](assistant.md) can test a pattern against sample lines too.
