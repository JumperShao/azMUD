# Expressions

An expression is something azMUD works out to a value: `@hp * 2`, `@name = "Zugg"`, `%len(@word) > 3`. Conditions,
calculations and many assignments are expressions.

## Where expressions appear

- In `( ... )` after a command that needs a condition: [[#IF]], [[#WHILE]], [[#UNTIL]], [[#SWITCH]].
- As the value of an assignment, when the value is bare or in parentheses: `gold = @gold + 10`.
- In [[#MATH]], [[#EVALUATE]], [[#CALL]] and [[%eval]].
- In expression triggers: `#TRIGGER (@hp < 50) {drink potion}`.
- In gauges and button conditions, wherever the editor asks for an expression.
- As a `( ... )` word in a command's text, as cMUD does: `#SHOW a (1+2) b` shows `a 3 b`, `#SAY (@hp)` shows the
  value, and `%concat((1+2),x)` is `3x`. A group with no operators loses its brackets (`#SHOW (abc)` shows `abc`).
  Inside braces or quotes it stays as written (`#SHOW {(1+2)}`), and text sent to the MUD keeps it (`say (1+2)`).

You can try any expression with [[#EVALUATE]]. Put the expression in parentheses: a command's arguments are separated
by spaces, so `#EVALUATE 7 / 2` would work out `7`, `/` and `2` one by one and show `7 / 2`.

```
#EVALUATE (7 / 2)
#EVALUATE (7.0 / 2)
#EVALUATE ("abc" + "def")
```

These show `3`, `3.5` and `abcdef`.

## Numbers and text

A value is a number or text, and azMUD decides which when it uses it.

- **Integers** are 64-bit and signed, so they are big enough for any experience total. 2147483647 + 1 is 2147483648.
- **Floating-point numbers** have a decimal point and double precision: `0.1 + 0.2` shows `0.3`.
- **Text** is anything else. `abc` is text. So is `3n2e`.

When both sides of an operator are numbers, the operation is numeric. Otherwise it is on text.

Text written in quotes is always text, even when it looks like a number: `"2"*"3"` is 0, `1+"2"` is `12`, and
`"10" > "9"` compares text. A variable that holds a number is a number, however it was set: after `zn = "5"`,
`@zn + 1` is 6.

```
#EVALUATE (5 / 2)
#EVALUATE (5.0 / 2)
#EVALUATE (1 + "2")
#EVALUATE (abc + 1)
```

The results are `2`, `2.5`, `12` and `abc1`. Dividing two integers gives an integer, with the fraction thrown away. A
quoted value is text, never a number, which is why `1 + "2"` joins to `12` (a variable that holds `2` is a number).

!!! warning "Integer division"
    `5 / 2` is `2`, not `2.5`. Make one side a float (`5.0 / 2`) or give the variable the Float type
    (see [Variables](variables.md#types)) to keep the fraction. Dividing by zero is an error and the script stops
    (cMUD 3.34 gives 0: a [compatibility switch](#cmud-compatibility-switches)).

## Operators

Highest precedence first. Operators on the same line group left to right. Use parentheses when in doubt.

| Operators | Meaning |
|---|---|
| `-x`, `!x`, `not x` | negative, logical not |
| `*`, `/`, `\` | multiply, divide, remainder (`7\3` is 1, `-7\3` is -1) |
| `+`, `-` | add and subtract. `+` joins text when either side is not a number. |
| `=`, `==`, `<>`, `!=`, `<`, `>`, `<=`, `>=` | comparison |
| `=~`, `LIKE` | text matches a pattern |
| `XOR` | logical exclusive or |
| `&&`, `AND` | logical and |
| `\|\|`, `OR` | logical or |

```
#EVALUATE (2 + 3 * 4)
#EVALUATE ((2 + 3) * 4)
#EVALUATE (7 \ 3)
#EVALUATE (10 - 4 - 3)
```

These show `14`, `20`, `1` and `3`.

### Comparison

`=` compares. It does not assign. In an expression `@a = 1` asks whether `@a` is 1.

- If both sides are numbers, they are compared as numbers: `10 > 9` is true. `"10" > "9"` is false, because quoted
  values are text.
- Otherwise they are compared as text, ignoring case: `"abc" = "ABC"` is true, `"abc" < "abd"` is true, and `"a" < "B"`
  is true. cMUD 3.34 compares by character code, seeing case, although its help says otherwise; a
  [compatibility switch](#cmud-compatibility-switches) does the same.
- The result is `1` for true and `0` for false.

```
#IF (@name = "zugg") {#ECHO Hello again}
```

This runs if `@name` holds `Zugg`, `ZUGG` or `zugg`.

An empty or missing variable is the empty text, so `@hp < 100` with no `hp` variable is a *text* comparison (and true,
because empty text sorts first). When a value may be missing, test for that first with [[%null]] or [[%defined]].

### Logic

`&&` (or `AND`), `||` (or `OR`), `XOR` and `!` (or `NOT`) work on truth values. 0 and empty text are false. Anything else is true.
Any number that is not 0 is true, however large (cMUD 3.34 looks only at the low 32 bits of a whole number, so there
`4294967296` is false; azMUD copies that bug only with a [cMUD compatibility switch](#cmud-compatibility-switches)). The result is 1 or 0,
except that when the left side of `AND` or `OR` decides, the result is that left side: `abc or 0` is `abc`, and
`"" and 1` is empty.

```
#IF (@hp < 50 && @mana > 20) {cast heal}
#IF (!@fighting) {rest}
#IF (@class = "mage" || @class = "cleric") {cast sanctuary}
```

`&&` and `||` stop as soon as the answer is known, so the right side is not worked out when the left side decides.
`(@pet AND @pet.hp < 10)` is safe even when `@pet` is empty.

Use [[%bitand]], [[%bitor]], [[%bitxor]], [[%bitnot]] and [[%bitshift]] for bit operations.

!!! warning "A single | or & is not or / and, except in a condition"
    In cMUD and in azMUD, `|` is the list separator and `&` marks a database field. Write `||` and `&&`, or `OR` and `AND`.
    zMUD used the single characters, and cMUD 3.34 still reads them that way inside the condition of [[#IF]],
    [[#WHILE]] and [[#UNTIL]]: `#IF (1 & 0)` is false, while `zr = 1 & 0` stores the text `1 & 0`. See
    [zMUD compatibility mode](#zmud-compatibility-mode) below.

### When a line does not compile

cMUD reads a whole line before it runs any of it, and runs none of it when something cannot be read: an unknown function
or `#command`, a `!` right after a value (`zr = abc !x`), or an argument that is only `=` (`#VAR v 1 = yes`). azMUD
does the same and reports the error. A line typed on the command line whose first word is not a command or alias is
sent to the MUD as typed instead.

### Joining text

`+` joins text when either side is not a number. Two values written next to each other with nothing between them are
joined as well. `+` works from left to right: `abc+1+2` is `abc12`. cMUD 3.34 adds numbers written in the expression first,
when it compiles the line, so there `abc+1+2` is `abc3`; a [compatibility switch](#cmud-compatibility-switches) does the
same.

```
first = Zugg
last = Soft
#EVALUATE (@first + " " + @last)
#EVALUATE @first" "@last
```

Both show `Zugg Soft`.

### Constants

The words `true` and `false`, in any case, are 1 and 0. `yes`, `no`, `on` and `off` are ordinary words, as in cMUD:
`#IF (no)` is true (the word is not empty), and `1 = yes` is false.

```
#IF (@autoloot = on) {get all corpse}
```

This is true when the variable holds the word `on`. `autoloot = on` stores `on`, and `autoloot = true` stores 1.

### Matching a pattern

`=~` (also written `LIKE`) tests text against a trigger pattern. It gives the position where the match starts, or 0
when there is none. There is no `!~`: write `!(text =~ pattern)`. The pattern uses the wildcards
described in [Trigger patterns](patterns.md). The parts caught by parentheses are available afterwards as `%pat(1)`,
`%pat(2)` and so on.

```
#IF (%line =~ "^You receive (%d) coins") {split %pat(1)}
```

In a trigger, this splits the number of coins from the line. See [[%pat]].

```
#EVALUATE ("abc" =~ "^b")
#EVALUATE ("abc" =~ "b")
```

These show `0` and `2`.

For a regular expression, use [[%regex]]. For a match that stores its parts straight into variables, use [[%match]].

## Quoting inside expressions

A quoted string in an expression is literal text: `"hello world"`. Inside it, double the quote mark to include one:
`"say ""hi"""` is `say "hi"`.

Nothing expands inside quotes. `"@name"` is the six characters `@name`, not the contents of the variable. To use a variable,
leave it outside the quotes.

```
#VAR name Zugg
#EVALUATE ("Hello " + @name)
#EVALUATE "Hello @name"
```

The first shows `Hello Zugg`. The second shows `Hello @name`.

!!! note "Text without quotes"
    A word without quotes is text too, so `abc = abc` works. Quotes become necessary when the text holds spaces, operator
    characters or something that looks like a number you want to treat as text. In a function's argument, words without
    quotes are joined without their spaces, as in cMUD: `%upper(a b)` is `AB`, so write `%upper("a b")`.

## How a value is read in a command

The same characters mean different things depending on where they appear. This table shows what `#VAR b ...` stores when `@a`
holds 2.

| You write | `@b` becomes | Because |
|---|---|---|
| `#VAR b @a+1` | `3` | a bare value is calculated |
| `#VAR b (@a+1)` | `3` | parentheses calculate |
| `#VAR b {@a+1}` | `2+1` | braces replace the variable and stop there |
| `#VAR b "@a+1"` | `@a+1` | quotes keep everything as typed |

The short form `b = @a+1` follows the same rules. Braces are the way to build text that holds operator characters.

## Working out an expression held in text

Sometimes the expression is not known when you write the script: it is in a variable, or the user types it.

[[%eval]] works out an expression written as quoted text:

```
#EVALUATE %eval("2*3")
#EVALUATE %eval("@hp+1")
```

These show `6` and one more than `@hp`. `%eval` also works out text that comes from a variable: with
`#VAR formula {@hp*2}`, `%eval(@formula)` is `100` (when `@hp` is 50). It evaluates an expression only, never script commands.

For a formula that is worked out every time you use it, make it an inline function with [[#VARFUNC]] and call it with
parentheses:

```
#VARFUNC double {@hp*2}
#EVALUATE @double()
```

This shows `100` when `@hp` is 50, and follows `@hp` as it changes. Without the parentheses, `@double` is the text `50*2`.

Related commands and functions:

- [[#MATH]] works out an expression and stores the result: `#MATH damage ((@str * 2) + @bonus)`. Put an expression with
  spaces in parentheses; without them, only the first word is used.
- [[#CALL]] works out an expression and throws the result away. Use it to call a function for what it does.
- [[#EXECUTE]] and [[%exec]] expand text and run it as a script, which is different from calculating it.
- [[%expand]] replaces the variables in text, with control over how many times.

Most of the time you do not need `%eval`: a bare or parenthesised expression is read once, when the script is loaded,
and is faster.

## Functions in expressions

Any `%function` can be used in an expression, and so can a user function with `@name(...)`:

```
#IF (%len(@word) > 3 && %upper(%left(@word,1)) = "A") {#ECHO long A word}
#EVALUATE %abs(7 - 12)
#EVALUATE %if(@hp < 50, "low", "fine")
```

See [Functions](functions.md).

## zMUD compatibility mode

cMUD changed the logical operators from zMUD: `|` and `&` became ordinary characters, and `||`, `&&`, `OR` and `AND` are
the operators. azMUD follows cMUD.

If you have scripts written for zMUD that use a single `|` or `&` as or and and, turn on the profile preference **zMUD
compatibility: single | and & are OR and AND** (Preferences > Scripting > General Scripting). A script can set it too:

```
#CALL %pref(zMUDCompat,1)
```

With it on, `1 | 0` is 1 and `1 & 0` is 0 in expressions. azMUD reads the preference whenever it parses a script, so scripts
already in use are parsed again.

!!! note "It is a per-profile setting"
    The switch belongs to the profile (session), not to a script. It is off by default. When you import a zMUD file,
    azMUD offers to convert `|` and `&` to `||` and `&&` for you, which is the better long-term fix. See
    [Coming from cMUD or zMUD](migrating-scripts.md).

### zMUD parameters in settings that scripts create

zMUD and cMUD read `%1` and `%%1` the opposite way when a running alias or trigger creates a setting. In zMUD, `%1` was
the creating alias's argument everywhere and `%%1` became `%1` in the new setting. In cMUD (and azMUD), `%1` in the new
setting's commands is its own argument and `%%1` is the creating alias's:

```
#ALIAS make {#ALIAS %1 {cast %1 %%1}}    zMUD's way
#ALIAS make {#ALIAS %1 {cast %%1 %1}}    cMUD's way
```

Either way, `make heal` then `heal Zugg` sends `cast heal Zugg`, but only with the matching setting. For zMUD scripts,
turn on **zMUD compatibility: %1 and %%1 in settings made by scripts** (Preferences > Scripting > General Scripting), or
`#CALL %pref(zMUDParams,1)`. With it on, a trigger pattern made by a running alias takes the alias's `%1` too
(`#TEMP {%1 arrives}`). It is a per-profile setting, off by default.

## cMUD compatibility switches { #cmud-compatibility-switches }

cMUD 3.34 has a few bugs that azMUD does not copy. Each has a switch in **Preferences › Scripting › cMUD Compatibility**,
for a session whose scripts were written around the bug. All are off by default. A script can turn one on with
[[%pref]], for example `#CALL %pref(CmudTruth32,1)`.

A package loaded from a cMUD file runs with **all** of them on, whatever the preferences say, so it behaves as it did in
cMUD. A package azMUD created or saved runs without them. Its Package Properties (Edit › Package Properties in the
package editor) can set **cMUD 3.34 behaviour** or **azMUD behaviour** for good; **Auto** decides as described here.

| Switch (`%pref` name) | azMUD (off) | cMUD 3.34 (on) | Where it shows |
|---|---|---|---|
| Text comparisons see case (`CmudCaseCompare`) | `=`, `<>`, `<`, `>`, `<=`, `>=` ignore case: `abc=ABC` is 1, `"a"<"B"` is 1. | Text is compared by character code: `abc=ABC` is 0, `"a"<"B"` is 0 (cMUD's help says comparisons ignore case). | Every comparison, [[#SWITCH]]'s matching |
| Text after a minus makes the result 0 (`CmudTextSubtract`) | Text that is not a number counts as 0 on either side: `5-abc` is 5, `7-"2"` is 7. | `5-abc` and `7-"2"` are 0 (while `abc-5` is -5). | `-` in any expression |
| Dividing by zero gives 0 (`CmudDivideByZero`) | Dividing by zero is an error that stops the script. A quoted literal is 0 in arithmetic, so `"10"/"4"` divides by zero too. | `5/0`, `5\0`, `5.0/0` and `%mod(5,0)` are 0, with no message. | `/` and `\` in any expression, [[%mod]] |
| Numbers join a sum when the line compiles (`CmudFoldSums`) | `+` works left to right: `abc+1+2` is `abc12`, `1+2+abc+3+4` is `3abc34`. | A number added to a sum that ends in a number joins it before the line runs: `abc3` and `3abc7`. A variable is not joined (`abc+@n+1` is `abc51` for n=5). | `+` in any expression |
| &name inside a word is a database field (`CmudAmpersandFields`) | `&` starts a field only at the start of a word: `R&D` is `R&D`, `a&&b` is `a&&b`. | `&D` in `R&D` is the field `D`: `R&D` is `R` with no database, `a&&b` is `a&`. | Any text or expression |
| The space before the first \| is dropped (`CmudBarSpace`) | `zr = a b \| c` stores `a b \| c`. | `zr = a b \| c` stores `a b\| c`. | `name = value` |
| Conditions test only the low 32 bits of a whole number (`CmudTruth32`) | Any number that is not 0 is true: `#IF (4294967296)` runs the true block. | Only the low 32 bits count: 4294967296 is false, 4294967297 is true. `!4294967296` is still 0. | [[#IF]], [[#ELSEIF]], [[#SWITCH]], [[#WHILE]], [[#UNTIL]], [[%if]], [[%switch]], `AND`, `OR` |
| `//name` paths reach only packages, modules and windows (`CmudPackagePaths`) | `@//Combat/hp` also reads `hp` from an ordinary top-level class `Combat`. | `@//Combat/hp` is empty unless `Combat` is a package, module or window. | Variable references and assignments (see [Variables](variables.md#classes)) |
| Tables keep their keys in hash order (`CmudTableOrder`) | Keys stay in the order they were added: after `#ADDKEY t name Zugg;#ADDKEY t level 20`, `@t` is `name=Zugg\|level=20`, and `%iskey("Name=Zugg\|Level=20",level)` is 2. | A stored table lists its keys in cMUD's hash order (`level=20\|name=Zugg`), and `%iskey` gives that place (1). Missing keys are 0 either way. | [[#ADDKEY]], [[#VARIABLE]], `name = {...}`, [[%iskey]], [[#LOOPDB]] |
| String functions' edge cases (`CmudStringQuirks`) | `%begins(x,"")` is 1; a run of spaces is one separator (`%numwords("a b  c")` is 3); `%hexnum` gives 0 for text that is not hex (`%hexnum(12g)` is 0; `0x`, `$` and `#` are allowed); `%concat("00",5678)` is `005678`. | `%begins(x,"")` is 0; every single space separates (4, and `%word("a  b",2)` is empty); a character that is not a hex digit counts as -1, in 32 bits (`%hexnum(12g)` is 287, `%hexnum(g)` 4294967295); `%concat("00",5678)` is the number 5678. | [[%begins]], [[%numwords]], [[%word]], [[%hexnum]], [[%concat]] |
| Whole numbers beyond 2^53 lose digits (`CmudBigNumbers`) | `+`, `-` and `*` are exact up to 2^63: `9007199254740992+1` is `9007199254740993`. | Once the result passes 2^53 it is worked out in floating point (`9007199254740992`), a result past 2^63 is 0, and digits after the 17th print as zeros (`1234567890123456789*1` is `1234567890123456600`). Near 2^63 cMUD prints garbled digits (`9223372036854772G00`), which azMUD does not copy. | `+`, `-`, `*` in any expression, [[#ADD]], [[#MATH]], [[%eval]] |
| {X\|@t.hp} changes @t.hp (`CmudListInPlace`) | A braced list only builds a list: `#SHOW {X|@t.hp}` shows `X|50`. | A braced list holding a key or item reference (`@t.hp`, `@list.1`) also adds the other items to that member: `#SHOW {X|@t.hp}` shows `50|X`, and `t.hp` becomes `50|X`. | Any braced argument or value: [[#SHOW]], [[#WRITE]], [[#ECHO]], [[#SAY]], [[#VARIABLE]], `name = {...}` |
| #READ works statement by statement (`CmudReadStatements`) | [[#READ]] runs each line of a script file on its own, so a `{...}` block must be on one line; `;` follows the comment setting. | Lines starting with `;` are skipped, lines are joined until their `{` and `}` balance, and each statement runs on its own. | [[#READ]] with a file name |
| Stored function results are expanded again (`CmudReexpandResults`) | An assignment stores what the function returned: `zr = %upper("@zv")` stores `@ZV`. | The result is expanded again and its end trimmed: `zr = %upper("@zv")` stores `@zv`'s value, `zr = %upper("%1")` stores nothing, `%concat("@zv","x")` reads `@zvx`. A quoted value (`zr = "@zv"`) is not affected. | `name = %func(...)`, [[#VARIABLE]], [[#TEMPVAR]] |

See [Breaking changes](breaking-changes.md#by-design) for why azMUD differs.

## Quick reference

| To do this | Write |
|---|---|
| Add, subtract, multiply | `@a + @b`, `@a - @b`, `@a * @b` |
| Divide with a fraction | `@a / 2.0` |
| Remainder | `@a \ 3` or `%mod(@a,3)` |
| Join text | `@first + " " + @last` |
| Compare | `@a = 5`, `@a <> 5`, `@a >= 5` |
| And, or, not | `@a && @b`, `@a \|\| @b`, `!@a` |
| Match a pattern | `%line =~ "You hit (%w)"` |
| Choose a value | `%if(@a > 5, big, small)` |
| Calculate and store | `#MATH x (@a * 2)` |
