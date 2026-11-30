# zScript language reference (cMUD 3.34 dialect)

This document describes the language that cMUD's interpreter implements. It is written for people building a compatible interpreter. The companion documents are:

- `zscript-commands.md`: every `#COMMAND`, with its argument kinds
- `zscript-functions.md`: every `%function`, every predefined `%variable`, and the argument pre-processing rules
- `zmud-mapper.md`: the mapper
- `zmud-to-cmud-changes.md`: every zMUD → cMUD behaviour change, and which one azMUD follows
- `../formats/cmud-package-pkg.md`: how settings are stored

The main source is the cMUD 3.34 offline help (798 articles, extracted from the installer). It was checked against the online knowledge base in September 2026: the online text matches except for the revisions noted as "added from the online KB". Some facts are observed in real package scripts; those are marked (observed). Items the help does not settle are marked **UNVERIFIED**. zMUD behaviour is described only where cMUD keeps compatibility with it or deliberately differs from it (§17).

---

## 1. Execution model

- A **script** is text: one or more **statements** separated by the separator character (`;`) or by newlines. Scripts are stored verbatim in packages (CRLF line ends, with indentation and `//` comments kept).
- Scripts run in these situations:
  - the command line (each Enter)
  - an alias, trigger, macro, button, menu item or event fires
  - a `#FUNCTION` is called
  - an alarm fires
  - `#EXEC`/`%exec` compiles a string at run time
- cMUD **compiles** each script to byte code on first use and recompiles it after an edit (help, "Compiled scripts"). The observable consequence is that **arguments are not textually substituted before parsing**. `%1`, `@var` and similar references are expanded at run time as values, so a value that contains `;`, `{` or spaces cannot change the structure of the script (help, "Quotes around %1..%99"). This is the most important difference from zMUD.
- Incoming MUD text is **not** processed while a script runs, so `#PRIORITY` is obsolete (help). The wait commands `#WAIT`, `#WAITFOR`, `#WAITTHREAD`, `#WAITSIGNAL` and `#SUSPEND` move the rest of the script into a separate thread (§15).

## 2. Special characters

All of these can be changed per session (Preferences > Scripting > Special Characters). The help warns: "These changes only effect the scripts entered on the command line. Stored scripts should always use the default values." **An interpreter should parse stored scripts with the defaults.**

| Char | Name | Role |
|---|---|---|
| `#` | Command char | Starts a command: `#ECHO hi` |
| `;` | Separator | Separates statements. The help says: "never put any spaces around the ; character", because text such as `;)` can be read as a smiley. A `_` (or any character a name starts with) after `;` is not a smiley: `k = 1;_k = 3` is two statements (VERIFIED in cMUD 3.34). |
| `@` | Variable char | Reads a variable (`@hp`) or calls a user function (`@f(1,2)`) |
| `%` | Parameter char | Starts a function (`%len(...)`), a predefined variable (`%char`), or a parameter (`%1`, `%-1`) |
| `$` | (not configurable) | Local variable or named parameter: `$x` |
| `:` | Focus char | Window focus prefix `name:cmd` (§14) |
| `/` | Class char | Class path separator: `Class1/Class2/name` |
| `.` | Movement char | Starts a speedwalk or stored path: `.3n2e`, `.shop` (§12) |
| `!` | History char | Recalls the command line from history |
| `~` | Quote (escape) char | Makes the next character literal, e.g. `~;`, `~@`, `~kill` (bypasses alias expansion). In patterns, `~[` matches `[` and `~~` matches `~`. |
| `>` | MapDir char | Sends a non-standard direction to the mapper while mapping: `>enter`, `>enter>e` |
| `&` | Database char | `&Field` = a field of the current record (`%rec`). In trigger patterns, `&var` captures into a variable (§9.1). |
| `` ` `` | Line quote char | At the start of a line, sends the whole line to the MUD verbatim |

The **Smart Command Line** preference (default on) lets text typed at the command line be sent verbatim when it does not look like a script. The help does not describe the checks; cMUD 3's change log does: a line that "doesn't compile and the first word isn't an alias or command" is "sent to the MUD verbatim instead of displaying the parse error message", and the smart command line "no longer strips spaces or quotes unless the first word on the command line is a valid alias (or command)" and keeps `&xxx` text. azMUD also treats `name:` as a window only when that window is open. This applies to the command line only, not to stored scripts.

## 3. Lexical structure and statements

### 3.1 Lines, blocks, continuation

- Statement separators: `;`, a newline in a stored script, or Shift-Enter on the command line (help, "Basic Usage").
- `{ ... }` groups text into a single argument. Braces nest, and a braced argument can span many lines. This is how multi-line blocks for `#IF`, `#LOOP`, `#ALIAS` and similar commands are written (observed in `Mapper.pkg`).
- **Indented continuation**: help, `#SWITCH`: "the first expression and command must be on the same line as the #SWITCH, and each new expression and command must be on their own lines, indented from the first." INFERRED general rule: a line that starts with whitespace and follows a command whose arguments are incomplete continues that command's argument list. Otherwise each line is a new statement. UNVERIFIED beyond `#SWITCH` and `#IF ... {} {}` chains.
- **Comments**: `//` starts a comment. It appears at the start of lines in real scripts (observed: `// Determine which page we're showing`). The Script Wizard uses a leading `//` as a step description. UNVERIFIED: whether `//` after code on the same line is a comment, and whether `/* */` exists.
- **Each statement must start with a command** (a `#command`, an assignment, an alias name, or literal MUD text). help: "Each line of your scripts in CMUD must start with a command". For example, zMUD's `#forall @list {%i}` sent each item to the MUD, but in cMUD you must write `#forall @list {#exec %i}` or `{#send %i}`.

### 3.2 Statement forms, recognised in this order (INFERRED order)

1. **Command**: `#name args...`. The name is case-insensitive and may be abbreviated to any prefix at least as long as its minimum abbreviation (the DB `helpname`; see `zscript-commands.md` §1.2). `#nnn cmd` (a number) repeats `cmd` nnn times.
2. **Assignment**: `name = value`, `name := value`, `$local = value`, `rec.key = value`, `class/name = value`. `@name = value` is **an error** in cMUD (help, "Variable assignment syntax").
3. **Speedwalk/path**: a statement starting with the movement char: `.n2e`, `.pathname`, `..pathname` (reversed) (§12).
4. **Window focus prefix**: `name:command`, `:name:command`, `::command` (§14).
5. **Alias call**: the first word of the statement matches an enabled alias → run the alias with the rest of the statement as arguments (§6). Prefix `~` to bypass: `~kill orc`.
6. **Direction**: a statement that is a configured direction command (e.g. `n`, `north`) is sent to the MUD and is also pushed onto the mapper's direction queue (INFERRED; see `zmud-mapper.md`).
7. **Otherwise**: the statement is expanded (§4) and the result is **sent to the MUD**, followed by CR/LF.

Command-input triggers (`#ONINPUT`, trigger type 3) run on each separated command before it is sent. help: "the parser splits up multiple commands *before* running command input triggers". A Command Input trigger with the "prompt" option runs *before* parsing.

### 3.3 Arguments of commands

A command's arguments are separated by whitespace. Each argument is one of:

| Form | Treatment |
|---|---|
| `{...}` | Grouped. The braces are removed. What happens next depends on the parameter kind: script blocks are compiled as scripts; strings are variable-expanded but not evaluated. |
| `"..."` | Literal string. **Variables and functions are not expanded inside double quotes in cMUD.** The outer quotes are removed. `""` inside is a literal `"` (help, `%json`). |
| `(...)` | Expression, evaluated (§5). Used by `#IF`, `#WHILE`, `#SWITCH` and in assignments. |
| bare word | Expanded (`@x`, `%f()`, `$l`, `%1`) and taken up to the next whitespace |

How each argument is pre-processed is set by the command's **parameter kind** table (String, Expression, Name, VarName, Literal, Pattern, CommandStore, ...). See `zscript-functions.md` §1.4 and `zscript-commands.md` §1.6. The same kinds apply to function arguments, which are comma-separated inside `%f(...)`. Commas inside quotes, braces or nested calls do not split arguments.

**Trailing arguments**: when a command gets more words than it has parameters, the surplus is folded into the last text parameter. This is how `#SHOW hello world` works; for example `#VA people john mary joseph` means value=`john`, default=`mary`, class=`joseph` (help, `#VAR`). Use braces to force one argument.

## 4. Expansion (substitution)

References expand at run time, when the statement or argument is evaluated. Precise forms:

| Syntax | Meaning |
|---|---|
| `@name` | Value of variable `name`, found by class lookup (§7.3). A name is letters, digits and `_`. It ends at the first other character, except that `.` continues a record-key path (`@rec.key`, `@list.2`, nested `@db.list.2` in v3). |
| `@{text}` | **Indirect**: `text` is expanded, and the result is the variable name: `@{@b}`, `@{a@i}`. Nesting is allowed. |
| `@path/name` | Variable in a specific class: `@TopClass/Sub/Var`, `@//Mapper/Data/mapData` (package or module-qualified, observed). `@./x` = current class, `@/x` = root. |
| `@func(args)` | Calls the user-defined `#FUNCTION`/`#VARFUNC` named `func` |
| `%name(args)` | Built-in function (`%copy("abc",2,1)`). With no arguments the parentheses are optional: `%random`. |
| `%name` | Predefined variable (`%char`, `%cr`, `%i`, `%line`, ...). A name that is both a variable and a function (`%char`, `%class`, `%line`, `%null`, `%trigger`, `%window`) is the variable when written without `(`. |
| `%{name}` | Delimited predefined variable: `%{i}.corpse` (the braces end it, so `.corpse` is text: `1.corpse`). Without braces, `%i.corpse` means field `corpse` of record `i`. |
| `%1`..`%99` | Alias, event or function arguments, or trigger captures (§9) |
| `%-1`..`%-99` | "the parameter plus all text following it": `%-1` = all arguments, `%-2` = from the second argument on. `%params` / `%params(n)` are the function forms. |
| `%0` | In an alias, the whole argument string. In a trigger, the captured text: empty for a pattern without parentheses, `%1` for `^PT2 (*)$` (VERIFIED in cMUD 3.34; azMUD joins several captures with spaces, UNVERIFIED). Use `%line` for the whole line. |
| `%t1`..`%t99` | Captures from any trigger state (multi-state triggers) |
| `%x1`..`%x99` | Start/end column positions of the captures |
| `$name` | Local variable or named parameter |
| `&field` | Field of the current database record (`%rec.field`). cMUD 3.34 reads it even inside a word: with no database open `R&D` is `R` and `a&&b` is `a&` (VERIFIED); azMUD reads it only at the start of a word (`R&D` stays text) unless the cMUD Compatibility switch `CmudAmpersandFields` is on or the script is in a package that runs as cMUD. With no database open `%rec` is "" and `%rec.Num` the text `.Num` (VERIFIED in cMUD 3.34). Text sent to the MUD keeps `&field` while no database is open. |
| `%pat(n)` | Sub-pattern `n` captured by the last `=~`/`LIKE` expression. This replaces zMUD's `%%1`. |

Rules:

- **Inside double quotes nothing expands.** For example, `#VAR message "%1"` stores the literal text `%1`. Write `#VAR message %1` instead (help, "Quotes around %1..%99"). The escape character is plain text inside quotes too: `"a~b"` is `a~b`, and `"a~"b"` is `a~` followed by `b"` (VERIFIED in cMUD 3.34). Only `""` stands for a quote. An unterminated quote is not an error.
- **`%%` is kept as written**: `%%v1` is the text `%%v1`, and `50%%` stays `50%%` (VERIFIED in cMUD 3.34).
- **A key on a value that does not have it** is "": `@zv.x` is "" when `zv` is `hi`, so `#SAY @name.How are you` shows ` are you`. A variable that does not exist keeps the key as text, without a method's arguments: `@nochans.x` is `.x`, `@nomsg.Add(2,3)` is `.Add` (VERIFIED in cMUD 3.34).
- **Inside braces variables expand but expressions are not evaluated**, for arguments of kind String or Name. Script-block braces are compiled as code, and their contents expand when that code runs.
- **Escapes**: `~` before `@`, `%`, `;`, `{`, `}`, `$`, `(`, `)`, `~` or any other special character makes it literal.
- **Result insertion**: an expansion is spliced in place with no separator: `%ansi(red)Hello`, `hp:@hp`.
- **Local variables expand immediately when used to build settings.** `$spell="heal";#ALIAS $spell {cast $spell}` creates alias `heal` with the script `cast heal`. This is the cMUD replacement for zMUD's `<...>` immediate expansion (help, "[] and <> syntax removed"; the forum confirms it for #TRIGGER, #ALIAS, #FUNCTION and #EVENT).
- `%expand(text,level)` and `%eval(expr)` give explicit control. `#EXEC`/`%exec` compile a string at run time.
- **Unquoted function arguments lose their spaces** (VERIFIED in cMUD 3.34). cMUD parses an unquoted function argument as an expression, where adjacent words join: `%upper(a b)` is `AB`, `%len(a b)` is 2 and `%proper(hELLO wORLD)` is `Helloworld`, also inside braced text (`#WRITE 1 {[%upper(a b)]}`). In a list argument (`%additem`, `%delitem`, `%replaceitem`) a braced list loses them too: `zr = %additem(x,{kill orc|b c})` gives `killorc|bc|x`. They stay in quoted text (`%upper("a b")`), in a braced argument without `|` (`%upper({a b})`), inside parentheses (`%pathexpand(.(port aylor)2e)`), in variable values, and when the function call is a bare command argument: `#VAR zr %upper(a b)` and `#VAR zr %additem(x,{kill orc|b c})` keep them.

## 5. Expressions

Expressions appear in `(...)`, in `#IF`/`#WHILE`/`#UNTIL`/`#SWITCH` conditions, as assignment values, in `%eval`, `#MATH`, `%if`, and in Expression-kind arguments.

### 5.1 Operators, highest precedence first (help, "Expressions")

| Level | Operators |
|---|---|
| 1 | `!v`, `not v` (logical NOT); unary `-v` |
| 2 | `*`, `/` (integer division when both operands are integers; "Any fraction is discarded"), `\` (modulus) |
| 3 | `+` (numeric add, or **string concatenation** if either operand is non-numeric), `-` |
| 4 | `=` (equal), `>`, `<`, `>=`, `<=`, `<>` / `!=` (not equal), `=~` / `LIKE` (string matches zScript pattern; captures are available through `%pat(n)`) |
| 4½ | `XOR` (logical). The help lists it after OR, but in cMUD 3.34 it binds tighter than AND and OR: `1 xor 0 and 0` is 0, `1 or 1 xor 1` is 1 (VERIFIED) |
| 5 | `&&`, `AND` (logical) |
| 6 | `\|\|`, `OR` (logical) |

- Parentheses override precedence.
- "If all parameters of the operation are numeric, then a numeric operation is used, otherwise a string operation is used." In cMUD 3.34 string comparisons are **case-sensitive**, by character code: `abc=ABC` is 0 and `"a"<"B"` is 0 (VERIFIED; zMUD ignored case, and cMUD's help says comparisons ignore case). azMUD ignores case (`OrdinalIgnoreCase`) unless the switch `CmudCaseCompare` is on; `#SWITCH`'s matching follows the same rule.
- **A quoted literal is text, never a number** (VERIFIED in cMUD 3.34): `"2"*"3"` is 0 (text counts as 0; `"10"/"4"` is 0 too), `1+"2"` is `12`, `"1.5"+1` is `1.51`, `"2"=2.0` is 0 (the number as written) and `"10">"9"` is 0 (text). A value that comes from a variable is still a number when it reads as one: with `zn = "5"`, `@zn+1` is 6 and `@zn = 5` is true; `@zn > "10"` compares text.
- Constants: `true` = 1 and `false` = 0, in any case (VERIFIED). `yes`, `no`, `on` and `off` are **not** constants in cMUD 3.34: they are words, so `#IF (no)` is true, `1 = yes` is 0, `yes+1` is `yes1` and `%if(1,yes,no)` is `yes`. Truthiness: 0 (also `"0"`, `0.0`) and the empty string are false; any other text, `" "` included, is true (VERIFIED).
- `=~` gives the **position** of the match (`"abc" =~ "c"` is 3), 0 when it does not match (VERIFIED). cMUD 3.34 has no `!~` operator (a line using it does not compile).
- **Short-circuit**: `AND`/`OR` stop evaluating once the result is known (help, "Expression optimization"). When the left side decides, the result is the left side itself: `abc or 0` is `abc`, `off or no` is `off`, `"" and 1` is ""; otherwise 1 or 0 (VERIFIED in cMUD 3.34).
- **Truth of a whole number**: cMUD 3.34 tests only the low 32 bits of a whole number in a condition (and in `AND`, `OR` and `%if`), so there `#IF (4294967296)` is false, while `!4294967296` is 0 (VERIFIED). That is a bug: azMUD tests the whole 64-bit value, so any number that is not 0 is true (a deliberate difference). A profile can opt in to cMUD's test (Preferences › Scripting › cMUD Compatibility, `%pref(CmudTruth32,1)`).
- **Constant folding** (cMUD 3.34; azMUD only with the switch `CmudFoldSums`, otherwise `+` is left to right and `abc+1+2` is `abc12`): numbers are worked out when the expression compiles, and a number added to a sum that ends in a number joins it: `abc+1+2` is `abc3`, `1+2+abc+3+4` is `3abc7`, `abc+1+2*3` is `abc7`. A variable is not a constant (`abc+@n+1` is `abc51` for n=5), and nothing is folded across `-` (`abc+1-2` is -2) (VERIFIED in cMUD 3.34).
- **Arithmetic on text** (VERIFIED in cMUD 3.34): dividing by zero gives 0 (`5/0`, `5.0/0`, `%mod(5,0)`), with no error; `X - Y` is 0 when `Y` is not a number (`5-abc`, `7-"2"`), and a text `X` counts as 0 (`@zv-5` is -5 for zv = abc). azMUD makes dividing by zero a runtime error ("division by zero") unless `CmudDivideByZero` is on, and counts text as 0 on either side of `-` (`5-abc` is 5) unless `CmudTextSubtract` is on.
- **Words**: a word that starts with a letter goes on through a hyphen, so `abc-def` and `a-1` are text. A leading `.` makes a number in the middle of an expression (`2*.5` is 1), but an assignment value that starts with `.` is stored as written (`zr = .5+.5` stores `.5+.5`), and a condition that starts with `.` does not compile (`#IF (.5)`) (VERIFIED in cMUD 3.34).
- **Text that is not an expression**: `zr = (1 & 0)` stores `1 & 0`, and in cMUD 3.34 such text loses the space before its first `|` (`zr = a b | c d | e` stores `a b| c d | e`) (VERIFIED). azMUD keeps the space unless `CmudBarSpace` is on.
- **Lines that do not compile do not run.** cMUD compiles a whole line (or a setting's whole script) before it runs it, and runs none of it when that fails: an unknown function, an unknown `#command`, a `!` right after a value (`zr = abc !x`, which is why `"abc" !~ "z"` fails), an argument that is only an operator such as `=`, `=~`, `||` or `not` (`#VAR v 1 = yes`), a condition that starts with `.`. `#ALIAS` with such a body creates nothing. On the command line, a line whose first word is not a command or alias is sent to the MUD as typed instead (the smart command line) (VERIFIED in cMUD 3.34).
- `AND`, `OR`, `XOR` and `NOT` are logical. Use `%bitand`, `%bitor`, `%bitxor`, `%bitnot` and `%bitshift` for bitwise operations.
- In cMUD, `|` and `&` are **not** OR/AND (help, "AND OR operators changed"). `|` is the string-list separator. Inside a condition (#IF, #WHILE, #UNTIL) cMUD 3.34 still reads a single `&` or `|` as zMUD's AND and OR: `#IF (1 & 0)` is false, while `zr = 1 & 0` stores the text `1 & 0` (VERIFIED).
- String literals inside expressions: `"text"`. `(@a = "blueberries")`.
- Numbers: integers are **64-bit signed**; floats are double precision (help, "64-bit integers"). `5/2` = 2, `5.0/2` = 2.5. A variable typed Float forces float arithmetic. (cMUD 3.34 works out `+`, `-` and `*` in floating point once a whole-number result passes 2^53, so `9007199254740992+1` is `9007199254740992`, a result past 2^63 is 0, digits after the 17th print as zeros, and near the 64-bit limit it prints garbled digits such as `9223372036854772G00` (VERIFIED). azMUD keeps the numbers exact; the cMUD Compatibility switch `CmudBigNumbers` copies cMUD, except the garbled digits.)

### 5.2 Assignment semantics (help, "#VAR command", "Variables")

| Statement | Result in `@b` (given `@a` = 2) | Resulting variable type |
|---|---|---|
| `b = @a+1` / `#VAR b @a+1` | `3` (evaluated) | Auto |
| `b = (@a+1)` | `3` | Auto |
| `b = {@a+1}` / `#VAR b {@a+1}` | `2+1` (expanded, not evaluated) | String (expanded) |
| `b = "@a+1"` | `@a+1` (literal) | String (literal) |
| `b = %concat(...)` | the function result | Auto |

cMUD 3.34 expands a stored function result again (VERIFIED): `zr = %upper("@zv")` stores `@zv`'s value, `zr = %upper("%1")` stores "", `%concat("@zv","x")` reads `@zvx`, and the end is trimmed; a quoted value (`zr = "@zv"`) is not. azMUD stores the result as returned unless the cMUD Compatibility switch `CmudReexpandResults` is on (or the script is in a package that runs as cMUD).

cMUD 3.34 also changes a member that a braced list refers to (VERIFIED): `{X|@t.hp}` adds `X` to `t.hp` itself, so `t.hp` and the list are both `50|X` (`{X|@list.1}` makes item 1 `a|X`). azMUD only builds the list (`X|50`) unless the switch `CmudListInPlace` is on.

A string list or record assigned from a braced literal becomes a list or record: `list = {a|b|c}`, `db = {name=Zugg|level=20}`. v3 is stricter here and requires `{}`, not `""`, around list values.

## 6. Aliases

- An alias matches only as the **first word** of a statement ("aliases are only translated if they are the first word in a command").
- Arguments are the remaining words, split on spaces and available as `%1..%99`. `%-n` gives the rest from argument n. `%numparam` counts them, and `%param(n)`/`%params(n)` read them.
- **Named arguments**: `#ALIAS kk($target,$n) {kill $target}`. There must be no space before `(`. The names create locals. In the package the list is stored in `<arglist>`, and the `$` is optional there.
- **No auto-append in cMUD**: unused arguments are *not* appended, so write `#ALIAS k {kill %params}`. The per-alias **Auto append** option restores zMUD behaviour and is enabled for aliases imported from zMUD `.MUD` files (help, "Aliases (Auto-append)").
- Recursion: `#ALIAS kill {kill %1}` loops forever. Use `~kill %1`.
- Name rules: an alias name must start with a letter (help, `#ALIAS`).
- Lookup order when several aliases share a name: if the current class is not root, check the current class and then its parents; if the current class is root, check all enabled classes, "starting with the last class created" (help, "Introduction to Classes"). A path such as `Class1/Test`, `./Test`, `/Test` or `../Test` forces a specific one.

## 7. Variables

### 7.1 Kinds

- **Global (session) variables**: settings (package `kind=3`) that are saved to disk. `#NOSAVE` and `#TEMPVAR` (v3) create unsaved ones. A name found in several classes is the root class's one, else the one in the class created last (cMUD 3.34: with `zq3` in class A and then in class B, `@zq3` is B's; with `zq` in the root class and in a class, `@zq` is the root's) (VERIFIED).
- **Local variables** (`$x`): created by `#LOCAL $a $b` or by first assignment `$a = 1`; also created by named arguments and named captures. They are scoped to the **script block** (`{}`) in which they are defined, and are visible in nested blocks. "You are not allowed to reference an undefined local variable" (compile error). They are much faster than globals and are not saved.
- **Predefined variables** (`%char`, `%i`, ...): see `zscript-functions.md` §2.

### 7.2 Types (help, "Variable Types"; pkg `subkind`)

`0` Auto, `1` Integer, `2` String expanded, `3` String literal, `4` String list, `5` Database record (table), `6` Array (COM), `7` Float, `8` COM object. Read or set the type with `%vartype(name[,type])`. In cMUD 3.34 `%vartype` returns the type's name, as its XML files write it in lower case: `auto`, `integer`, `string`, `literal`, `stringlist`, `record`, `array`, `float`, `com`, and "" for no variable (VERIFIED for auto, literal and record).

- **String list**: items separated by `|`. An item containing `|` is double-quoted (`"Personal|Clan"`). Index items with `%item(list,n)` (1-based) or `@list.n`. Membership: `%ismember`. Loop with `#FORALL list {... %i ...}`.
- **Record (table / database variable)**: `key=value|key=value`. Read with `%db(@r,key)`, `@r.key`, or `%rec.key` for the current database record. Write with `#ADDKEY r key value`, `r.key = value`, or `#VAR r.key value`. Loop with `#LOOPDB @r {%key %val}`. The help warns: "Do NOT attempt to create a database variable using the concat function". `@r.@k` does not work; use `%db(@r,@k)`.
- **v3 JSON model**: lists and tables are stored internally as JSON structures and can nest to any depth: `#SHOW @db.list.2`. `%json(value)` converts to and from JSON text. `%list` converts a string to a list. Relying on the string form (building lists with `%concat`) is legal but slow. The package and XML store both the legacy string and the JSON (`<json>`).

### 7.3 Class paths and lookup (help, "Introduction to Classes", "Class specifier changes")

- `a/b/name`: relative to the current class, walking down.
- `/name`: root class. `./name`: current class. `../name`: parent class. (zMUD had `/` and `./` the other way round.)
- `//Package/Module/.../name` (two leading slashes): absolute path starting at a package or module, used in real packages (observed: `@//Mapper/Data/mapData`, `#t- {//Eventhandler/Triggers/Unsafe}`). In cMUD 3.34 it reaches only a package, module or window: `@//cls/var` is "" for an ordinary class `cls` (VERIFIED). azMUD also reaches an ordinary top-level class, unless the profile opts in to cMUD's rule (Preferences › Scripting › cMUD Compatibility, `%pref(CmudPackagePaths,1)`).
- Read lookup: current class, then its parents up to the top of the package, then other *global* modules in the package, then *published* modules of other packages (help, "Classes").
- **Assignment to an existing variable updates the nearest one in the parent chain.** `#VAR ./x` or `#NEWVAR` forces creation in the current class.
- Variables in a disabled class are inaccessible unless you give the full path.

## 8. Functions (user-defined)

- `#FUNCTION name($a,$b) {script}` defines a full script function. Call it as `@name(1,2)`. `#RETURN v` sets the result and exits; `#RESULT v` sets it without exiting. Without named arguments the function uses `%1..%99` and `%numparam`.
- `#VARFUNC name($a) {expression}` defines an "inline" function whose value is expanded; it is evaluated only in an expression context. This is zMUD's old `#FUNC`.
- Lua functions: `language="Lua"`, body in Lua; `return` gives the result.

## 9. Triggers

### 9.1 Pattern syntax (zScript patterns; help, "Pattern Matching")

cMUD compiles zScript patterns to PCRE internally ("CMUD Patterns are compiled into regular expressions"). The **regex** option switches the pattern to raw PCRE.

| Token | Matches |
|---|---|
| `*` | any number (even zero) of characters, including whitespace |
| `?` | a single character |
| `%d` | one or more digits (0-9) |
| `%n` | a number, optionally with a leading `+` or `-` |
| `%w` | a word: one or more letters |
| `%a` | one or more alphanumeric characters |
| `%s` | whitespace (spaces, tabs) |
| `%x` | a run of non-whitespace |
| `%y` | like `%x`, but also matches at the start or end of the line |
| `%p` | punctuation |
| `%q` | like `%p`, but also matches at the start or end of the line |
| `%t` | a direction command (one of the configured direction words) |
| `%e` | the ESC character (for ANSI-colour patterns; needs the ANSI trigger option) |
| `%1`..`%99` | TinTin style: a greedy capture (`.+`) that lands at that number, with empty captures before it if needed (`{%1 follows you}`; a lone `%3` gives empty `%1` and `%2`). Always a wildcard, even when the trigger is created inside an alias (cMUD source). |
| `[range]` | one or more characters from the set: `[abc]`, `[a-c]`. Wildcards work inside: `^PT1 ([%w ]) end$` matches `PT1 ab cd end` with `%1` = `ab cd` (VERIFIED in cMUD 3.34; azMUD takes `%d %w %a %s %x %p`). |
| `^` | anchors at the start of the line |
| `$` | anchors at the end of the line. `$` on its own matches a blank line; `$` in the middle of a pattern matches a line boundary (multi-line pattern) |
| `(pattern)` | capture into `%1..%99`, numbered by counting `(` from the left. Nesting is allowed. |
| `($name:pattern)` | **named capture** into local `$name`. There must be no space between `(` and `$`. |
| `~c` | literal character `c` (`~[`, `~(`, `~*`, `~@`). `~~` matches `~`. |
| `{val1\|val2\|...}` | one of the listed strings. The offline help says wildcards cannot be used inside. The online article (added from the online KB, k=2684, Oct 2011) says instead that "a preference controls the use of wildcards here". Which `%pref` ID that is is UNVERIFIED; treat the values as literal by default. |
| `{^string}` | NOT the given string (negative match) |
| `@variable` | any item of a string list, or any key of a record. `{@var}` is used in practice (observed in forum XML: `^({@SpellStartedMessages})`). |
| `&nn` | exactly `nn` characters (fixed width) |
| `&VarName` | capture into global `@VarName`, using `*` by default. It **also counts as a `%n` capture**. |
| `&%dVarName`, `&[012]VarName` | the same, with the wildcard given right after `&` |
| `&{VarName}` | delimits the variable name: `&{Gold}gp` |
| `&rec.Field`, `&7.Field`, `&.Field` | capture into a record-variable field, database record 7, or the current record |
| `%/regex/%` | an embedded PCRE fragment (v2.0) |
| `%%func()` | call a cMUD function and match its result (v2.06). UNVERIFIED: whether the result is matched literally or as a pattern. |
| other `@var` | "the name of the variable will be replaced with its value before the pattern match is performed" |
| `${name}` | the value of a local of the script that creates the trigger, written into the stored pattern once (`$a=123;#TRIGGER {${a}test}` stores `123test`). A bare `$name` works the same when the local exists (the forum's `$mob arrives`); any other `$` is the end anchor. |

Notes:

- `%*` appears in the help's own examples (`#TRIGGER {(%*)} ...`) but is not in the table. Treat it as `*`. UNVERIFIED.
- Matching is **case-insensitive** unless the **case** option is set.
- A pattern is not anchored unless `^` or `$` is used: it matches anywhere in the line.
- The **verbatim** option matches the pattern text literally.
- **Regex triggers** (`#REGEX` or the regex option) use PCRE, with `(?:...)` non-capturing groups and `(?Varname:exp)` to capture into a cMUD variable. The regex is expanded for `@var` references; to match a literal `@`, escape it with `~`, not `\`. The help's backslash-class table (`\p` = `|`, `\a` = letter, `\h` = hex digit, `\w` = alphanumeric) is the old zMUD engine's. PCRE semantics apply in cMUD. UNVERIFIED for those non-PCRE escapes.

### 9.2 Trigger options (`#TRIGGER ... {options}`; the package `opt` bits are in `cmud-package-pkg.md` §4.5)

| Option keyword | Meaning |
|---|---|
| `nocr` | do NOT test at end of line (clears "Trigger on Newline", which is on by default) |
| `prompt` | also test at the end of each received packet that has no newline (prompts). The help advises combining it with `nocr`, or the trigger may fire twice. |
| `case` | case-sensitive |
| `verbatim` | literal pattern |
| `notrig` | clears "Trigger on Trigger": other triggers are disabled while this script runs |
| `color` | ANSI trigger: the line includes ESC codes, which `%e` matches |
| `disable` | disabled at startup |
| `stop` | stop further processing: no lower-priority triggers are tested |
| `pri=N` / `priority=N` | priority. Lower runs first. cMUD spaces priorities by 10. |
| `regex` | the pattern is PCRE |
| `line=color` | the line's starting colour must equal `color` ("Line Color") |
| (UI only) Repeat within line | fire once per match on the line (v2.0) |
| (type) | trigger type: `Exp`, `Skip`, `Wait`, `LoopPat`, `LoopLines`, `LoopExp`, `Dur`, `Manual`, `Within`, `reparse`, `Alarm`, `Command Input`, `Telnet`, `GSL`, `MCP`, `MXP`, `GMCP`. State parameter: `Param=N`, e.g. `{Skip\|Param=5}`. |

Processing model (INFERRED from the help):

- On each complete line (newline), test the enabled "newline" triggers in ascending priority.
- On a partial line at packet end, test the "prompt" triggers.
- A trigger fires once per line unless "repeat" is set.
- `stop` ends the scan.
- With "Trigger on Trigger" on, text produced by the script, such as `#SHOW` output, can fire other triggers. `#SUB`/`#PSUB` replacement text is **not** processed by further triggers (help, `#SUB`). `#PRINT` output does not fire triggers; `#SHOW` output does.
- Inside the script, `%1..%99`, named `$captures`, `%line` (the line text), `%trigger`, `%x1..` (positions) and `%t1..` (all-state captures) are available.

### 9.3 Trigger types and multi-state triggers (help, "Trigger Types", "Multistate triggers")

A trigger is a sequence of **states**. `#TRIGGER` creates state 0 and `#COND[ITION]` appends a state. **Only one state is active at a time.** When the active state fires, the trigger advances to the next state and wraps to 0 after the last. `#STATE id n` sets the state (0 = reset), and `#SET` sets a Manual state. Each state has its own pattern, script, type, param and options. The ID belongs to the trigger as a whole.

| Type | Can be the first state | Semantics |
|---|---|---|
| Pattern (0) | yes | Match a MUD line |
| Expression (1) | yes | Fires when the expression becomes true. It is re-tested whenever a variable it uses changes, with no MUD text needed: `#TRIGGER (@a=1) {...}` |
| Alarm (2) | yes | Time pattern (§10) |
| Command Input (3) | yes | Pattern tested against typed commands (`#ONINPUT`). `#SUB` rewrites the command, `#GAG` stops the echo, `#NOINPUT` stops the send. |
| Skip Lines (4) | substate only | Ignore the next Param lines, then wait for the pattern |
| Wait (5) | substate only | Ignore text for Param ms, then wait for the pattern. With an empty pattern it fires as soon as the time is up. Runs in no extra thread. |
| Loop Pattern (6) | substate only | Fire on the next Param matches, then advance |
| Loop Lines (7) | substate only | Fire on any match within the next Param lines (an empty pattern matches every line), then advance |
| Loop Expression (8) | yes | While the expression is true, fire once per received line, at most Param times. False → advance immediately. |
| Duration (9) | substate only | Fire on matching lines for Param ms. Lines must keep arriving for the state to advance. |
| Manual (10) | substate only | Changes state only via `#SET` |
| Within Lines (11) | substate only | Fire if the pattern arrives within Param lines, otherwise **reset** (help; one article says "advance", see `zscript-commands.md`) |
| MXP (12) | yes | Pattern = MXP tag name (`#MXPTRIG`). `%mxp.attr` holds the tag's arguments. |
| RegEx (13) | yes | Legacy type (same as the regex option) |
| ReParse (14) | substate only | Re-test the same line that matched the previous state. Advance whether it matches or not. |
| Telnet, GSL, MCP, GMCP | yes | Protocol-subchannel triggers (e.g. Telnet `IAC SB <opt> text IAC SE`). Numeric codes UNVERIFIED. |

## 10. Alarms (`#ALARM`, trigger type Alarm; help, `#ALARM`)

`#ALARM [id] {timepattern} {commands} [class]`

- `timepattern` is `hours:minutes:seconds`. Hours and minutes are optional and default to `*`. Each field is a number, `*` (any value), or `*N`, which matches when the value is divisible by N (`*10` → 10, 20, 30...).
- Leading `-`: measured against **connection time** instead of the clock: `#ALARM {-30:00} {save}` fires every 30 minutes of connect time.
- Leading `+`: **one-shot** after the given delay, then the alarm deletes itself: `#ALARM {+5} {save}`.
- Seconds may be fractional. The smallest unit is a millisecond. A repeating alarm cannot fire faster than every 0.5 s (`#alarm 0.501` is the fastest); one-shot alarms have no such limit.
- `#ALARM id {pattern}` with no commands changes that alarm's pattern.
- The time pattern is **not** expanded at creation, except that `+@var` is expanded internally, once. To build a pattern dynamically, use `#EXEC`.
- `%alarm(id[,ms])` reads or sets the remaining milliseconds. `#SUSPEND`/`#RESUME` pause and resume an alarm.

## 11. Events

- `#EVENT name {script}` or `#EVENT name($a,$b) {script}` defines a handler. Many handlers may share one name, including handlers in different packages. `#RAISEEVENT name args` (`#RAISE`) fires them all. Arguments are `%1..`, or named.
- Predefined events (help, `#EVENT`): `onConnect` (params: WindowName, HostName, ReconnectFlag), `onDisconnect`, `onExit`, `onLoad` (module/window first loaded, v2.12), `onRoomEnter`, `onWalkEnd`, `onRoomWalk`, `onRoomCreate`, `onTickWarning`, `onTick`. Event names are probably case-insensitive (INFERRED: the help writes `OnConnect` and `OnLoad`, while real exports use `onLoad` and `onKilled`).
- These replace zMUD's special aliases `atconnect` and `atexit`.

## 12. Speedwalking, paths and directions

- **Direction settings** (package `kind=8`) define a single speedwalk character, its reverse character, a list of MUD commands and a mapper direction. Stock English set: `n s e w u d` plus `h`=nw, `j`=ne, `k`=sw, `l`=se, with commands `n|north`, `nw|northwest`, and so on. `#DIR ns "n|north" n` defines one (char, reverse char, commands, map dir).
- **Speedwalk string** after the movement char: `.3n2ws`. Each element is `[count]dirchar`, count 1..999. `(commands)` embeds literal commands, separated by `;`: `.3n2w(unlock door;open door)s`. `%pathexpand("3nwe;open door;n")` gives `n|n|n|w|e|open door|n`, which shows that `;`-separated text elements are allowed inside a path. `%pathcompress` does the reverse.
- **Paths** (package `kind=4`): named speedwalk strings, run with `.name` and reversed with `..name` (`#RETRACE`). Record them with `#MARK`, `#PATH name`, `#BACKUP` and `#MAP dir`.
- Execution modes (help, "Speedwalking with the Map"; `%walkmode`):
  - **Fast (0)**: send every step at once.
  - **Safe (1)**: send every step, and move the map marker only as each step is confirmed.
  - **Slow (2)**: send one step at a time, waiting for `#OK` (or the automatic room-name trigger) before the next.
  - Slow-walk control: `#SLOW`, `#STEP`, `#PAUSE`, `#STOP`, `#OK [1]`. There is also a "Delay between sending lines" preference.
- Reversal uses each direction's reverse char. Help: "`#REVERSE` command only works in Euclidian areas".

## 13. Macros (keys)

- `#KEY keyname {commands} [class] [options]`, or the assignment form `<keyname>=command` (help, `#KEY`). Options: `append` (append to the command line), `nosend` (do not send), `chain` (daisy chain: if the command line ends with a space, append and send the whole line).
- Key names seen in the help, packages and XML:
  - `F1`..`F12`
  - `KEY1`..`KEY9` (numeric keypad digits; `KEY5` = keypad 5)
  - `ADD`, `SUB` (keypad + and -)
  - letters with modifiers: `CTRL-A`, `ALT-D`, `ALT-F2`, `CTRL-ALT-F1`, `CTRL-KEY8`
  - Modifier prefixes are `CTRL-`, `ALT-`, `SHIFT-` (INFERRED), combined in that order.
  - Other names (`KEY0`, keypad `*`/`/`/`.`, arrow keys, `INS`, `DEL`, `HOME`, `END`, `PGUP`, `PGDN`) are UNVERIFIED. Recommended canonical names by analogy: `KEY0`, `MUL`, `DIV`, `DEC`, `UP`, `DOWN`, `LEFT`, `RIGHT`, `INS`, `DEL`, `HOME`, `END`, `PGUP`, `PGDN`.
- The package stores the Windows virtual-key code, possibly with Delphi shortcut modifier bits (`cmud-package-pkg.md` §4.6). Parse `name` for portability.
- A macro in the session window overrides the same key defined in other packages. By default cMUD loads the "English Keypad" package: KEY8=n, KEY2=s, KEY4=w, KEY6=e, KEY7=nw, KEY9=ne, KEY1=sw, KEY3=se, KEY5=look, ADD=d, SUB=u (observed).

## 14. Windows and multiplaying (cMUD rules)

- `name:command`: run the commands (the rest of the line) in window `name` and give it focus. `:name:command`: the same without changing focus. `::command`: go back to the original window. (help, "Introduction to Multiplaying")
- cMUD dropped these zMUD forms: a bare `:` to send to all windows, partial window names, window numbers, and variables as window names (help, "Multiplaying :window: syntax"). Some older cMUD help still mentions `*` and partial names; treat those as UNVERIFIED. Use `#ALL` for all windows, and `#EXECWIN`/`#WINDOW` when the window name is in a variable.
- `#CAPTURE name` copies the triggering line to a window, creating it if needed.

## 15. Threads

`#WAIT ms`, `#WAITFOR {pattern} [timeout] {match} {timeout}`, `#WAITTHREAD`, `#WAITSIGNAL`/`#SIGNAL`, `#SUSPEND` and `#THREAD name {commands}` all create or suspend threads. After a wait, the rest of the script runs **in parallel** with other scripts. `#SECTION name {commands}` gives mutual exclusion. `#STOP threadid` kills a thread. `%threadid` and `%threadname` identify the current one. ESC aborts interactive threads. `#WAIT` with no argument moves the script to a new thread without delay. Wait-type trigger states do not create threads.

## 16. Lua (cMUD 2.0+)

- Any setting can use `language="Lua"` (zScript, Lua, VBScript, JavaScript, or other WSH languages). Only zScript and the integrated Lua have direct access to settings. The package column is probably `valkind` (UNVERIFIED).
- Lua globals:
  - `print(...)` and `echo(...)` → `#ECHO`; nested tables are printed.
  - `send(text)` → `#SEND`; `sendraw(text)` → `#SENDRAW`.
  - `windows[name or id]` returns a window object with the same API as `zs`.
- **`zs`** is the current window object:
  - `zs.name`, `zs.windowid`, `zs.isvalid`, `zs.aborted` (ESC pressed)
  - `zs.numparam`, `zs.param(n)` (= `%n` / trigger captures), `zs.params(n)` (= `%-n`)
  - `zs.var.name` / `zs.var["name"]`: read and write zScript variables, which are persisted. Path names work: `zs.var["//WA/URL"]` (observed).
  - `zs.cmd.name(args...)`: run a `#command`. `zs.func.name(args...)`: call a `%function`. `zs.sys.name`: read a predefined `%variable`.
  - `zs.name(...)` shorthand: looks up a command first, then a function, then a predefined variable. Parentheses are always required.
  - Commands that create settings return objects (Alias, Var, Trigger, Event, Menu, Path, Macro, Button, Direction, Class, Status). For example, `a = zs.alias("test","#show hi"); a.value = "..."`.
  - `zs.execalias(name, args...)`, `zs.execfunc(name, args...)`.
  - `zs.make<kind>{...}` constructors: `makealias`, `makevar`, `maketrigger`, `makeevent`, `makefunc`, `makebutton`, `makemenu`, `makepath`, `makestatus`. They take positional fields (e.g. pattern, value, class, name) or named properties: `zs.maketrigger{"you get (\\d+) coins", "split %1", isregex=true}`.
  - `zs.num<kind>` / `zs.get<kind>(name or index)` for alias, trigger, var, event, func, menu, path, button, status, class and module. `zs.curclass`, `zs.curmodule`, `zs.module`.
- Common object properties: `name`, `index`, `isvalid`, `class`, `value`, `enabled`, `fullname`, `priority`, `comment`, `beginupdate()`, `endupdate()`.
  - Alias: `autoappend`, `parsearg`.
  - Variable: `usedef`, `defval`.
  - Trigger: `trigger`, `waitcr`, `bothcr`, `isalarm`, `isregex`, `isexp`, `iscommand`, `trigcolor`, `verbatim`, `iscolor`, `exclusive`, `curcond`, `condkind`.
  - Button: many properties (`offcaption`, `oncaption`, `offcommand`, `oncommand`, `panelnum`, `boolval`, `toggle`, `butw`, `buth`, `butl`, `butt`, `autosize`, `autopos`, `offcol`, `oncol`, `transparent`, `explore`, `doinset`, `bitname`, `margin`, `tooltip`, `iconleft`, `alignright`, `dostack`, `gaugelowcol`, `gaugebackcol`, `gaugemax`, `gaugelow`, `textcol`, `istoggle`, `seper`, `multistate`, `ismenu`, `isgauge`, `showbar`). Colours are BGR integers.
- String lists passed to Lua are presented as Lua tables.
- `#LUA {code}` runs Lua inline. Ctrl-` toggles a Lua command line.

## 17. zMUD compatibility: differences an importer must handle

cMUD accepts most zMUD syntax. These are the deliberate differences (help, "Changes for zMUD users"). `zmud-to-cmud-changes.md` covers each one in detail and records which behaviour azMUD follows today.

| Area | zMUD | cMUD |
|---|---|---|
| Immediate evaluation `[expr]` | supported | **removed**. Drop the brackets or use `(expr)`. |
| Immediate expansion `<text>` | supported | **removed**. Use a `$local`. `<` and `>` no longer need escaping (MXP text). |
| Delayed parameters `%%1`, `@@var` | `%%1` delayed | `@@var` removed. `%%1` reaches one parameter level up (the reverse of zMUD); named arguments or locals are clearer. |
| Logical `\|` and `&` | OR, AND | must be `\|\|` / `&&` (or `OR` / `AND`) |
| `#VAR x @a+1` | stores `2+1` | **evaluates** to 3. Use `{}` to keep the text, `""` for a literal. |
| `#FUNC` | inline function | renamed `#VARFUNC`. `#FUNCTION` now defines full script functions. |
| `%1` in `"..."` | expanded (textual pre-substitution) | **not** expanded inside quotes. `%1` is a runtime value. |
| Alias arguments | auto-appended | not appended, unless the alias has the Auto-append option (on for imported aliases) |
| Class paths | `./x` = root, `/x` = current | `/x` = root, `./x` = current |
| `#T+ name` on a missing class | created the class | never creates. Use `#CLASS name 1`. |
| `#CLASS name 1` on a missing class | not created | always created |
| `@var = value` | allowed | error. Use `var = value`. |
| Special aliases `atconnect`, `atexit`, ... | aliases | events: `onConnect`, `onExit`, ... |
| `#GALIAS`, `#GVAR` | global settings | removed (use packages) |
| `#PRIORITY` | blocked incoming text | ignored (not needed) |
| `#GAG` in `#ONINPUT` | stopped the send | only stops the echo. Use `#NOINPUT`. |
| `#SEND` | raw send | echoes and goes through `#ONINPUT`. zMUD's behaviour is `#SENDRAW`. |
| `#MENU {File\|Exit}` | runs a menu item | menus renamed. Use `#CMD Exit`. |
| `%btncol(btn,back,text)` | background first | `%btncol(btn,text,back[,border])` when both colours are given |
| `%lastcom` | last command executed | only set when text is sent to the MUD. Use `%lastinput`. |
| Integers | 32-bit | 64-bit. Floats are double precision. |
| A line starting with an expression | e.g. `{%i}` sent text to the MUD | every statement must start with a command. Use `#EXEC` or `#SEND`. |
| `#WAIT` | message-loop delay | a real thread (§15) |
| Tab completion | Tab = dictionary, Shift-Tab = dictionary + output | Tab = output + dictionary, Shift-Tab = output only |
| Multiplay focus | `:cmd` sent to all windows, partial names, window numbers | not supported (§14) |
| Expression evaluation | full evaluation | short-circuit AND/OR |
