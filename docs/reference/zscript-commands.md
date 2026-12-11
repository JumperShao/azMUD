# zScript Command Reference (cMUD 3.34 compatible)

Reference for people implementing a cMUD-compatible zScript interpreter. It covers every `#COMMAND` in cMUD 3.34, the final cMUD release by Zugg Software.

## 0. Sources and conventions of this document

Every statement comes from one of these sources, all taken from the official cMUD 3.34 installer:

- **Help** is the offline help database. There is one article per command: 244 articles, one of which is the `#nnn` repeat pseudo-command. The other articles cover scripting reference category pages, "Changes for zMUD users", "Whats new in v3", Pattern Matching, Trigger Types, Multistate triggers, Threads, Script Debugger, GMCP, SQL Scripting, Local Variables, Variables, Paths, Multiplaying, Events, and so on.
- **DB** is cMUD's internal syntax-checker command table (`commanddb.tsv`) and its parameter-kind table (`commanddb_params.tsv`). The DB lists 250 commands. Its text often still says "zMUD", because the table was inherited from zMUD. That text is quoted verbatim.
- **zMUD manual** is the zMUD 7 command summary. It is used only to flag commands that were renamed or removed.

Marking conventions:

- **UNVERIFIED:** marks a statement where the help is ambiguous or silent. What follows is the best reading of the sources, not confirmed behaviour.
- "Help:" or "DB:" labels a statement taken from that source when the two sources differ.
- In **Syntax** lines, `[ ]` stands for text the help shows in _italics_. The help says: "Arguments shown in _italics_ are optional." Everything else in a syntax line is required. Braces `{}` and quotes shown in a syntax line are part of the typical written form (see 1.5).
- Each entry has an auto-generated **DB** block with these fields:
  - The minimum abbreviation.
  - The parameter kinds for p1..p3, with the DB's own parameter descriptions.
  - The command-table flags (see 1.7).
  - The DB one-line summary.

---

## 1. General command syntax

### 1.1 Command character and special characters

A command is a word that starts with the **command character**, `#` by default. "`#` ... is always used to indicate the name of a CMUD Command that you want to execute" (Help, Scripting).

The special characters can be changed in Preferences > Scripting > Special Characters. The help warns that "These changes only effect the scripts entered on the command line. Stored scripts should always use the default values." Scripts can also save and change them at run time with `#DEFAULT`/`#NODEF`.

| # (in `#DEFAULT` string) | Name | Default | Purpose (Help wording) |
|---|---|---|---|
| 1 | Command Char | `#` | starts a CMUD command |
| 2 | Separator Char | `;` | separates multiple commands on a line |
| 3 | Variable Char | `@` | retrieves the value of a variable (also calls user functions `@f(...)`) |
| 4 | History Char | `!` | recalls commands from history (`!!`, `!3`, `!pattern`) |
| 5 | Parameter Char | `%` | starts a function or alias parameter (`%1`, `%i`, `%func()`) |
| 6 | Movement Char | `.` | starts a speedwalk or a path (`.3n2e`, `.pathname`) |
| 7 | Focus Char | `:` | sends commands to another window (`name:cmd`, `:name:cmd`) |
| 8 | Quote Char | `~` | escapes the next character so it is not special |
| 9 | Map Direction Char | `>` | sends non-standard direction moves to the mapper |
| 10 | Class Char | `/` | separates class names in a path (`Class1/Class2`) |
| 11 | Line escape char | `` ` `` | at the start of a line, sends the whole line to the MUD verbatim ("Line Quote Char") |
| (not in #DEF string) | Database Char | `&` | refers to a database column (`&Name`); in patterns, `&var` captures into a variable |

Local variables use `$` (`$name`). The help does not list `$` as a configurable special character.

The "Smart command line" preference is on by default: "the command line will perform additional checks to determine if a script is being entered, or if the line should be sent to the MUD verbatim. If disabled, then the command line is always parsed as if it were a CMUD script." The help does not describe the heuristics; cMUD 3's change log says a line that does not compile and does not start with an alias or command is sent to the MUD verbatim instead of reporting the parse error, and that spaces and quotes are only stripped when the first word is an alias or command. `#VERBATIM` toggles command-line parsing entirely.

### 1.2 Command name resolution and abbreviations

- **Case.** Command names are case-insensitive. The help's examples mix cases, for example `#ALIAS` and `#alias`, `#TRIGGER` and `#trig`.
- **Minimum abbreviation.** In the help, the underlined part of a command's heading is the minimum abbreviation. Each article's `Syntax:` line normally shows that short form, for example `#ALA` for `#ALARM` and `#AL` for `#ALIAS`. The DB's `helpname` column holds the same string, and it doubles as the help index key (`index=cmud_#ala`). The zMUD manual states the rule explicitly: "You can abbreviate each command using the letters shown in boldface."
- **Intermediate prefixes.** The help's examples use prefixes longer than the minimum and shorter than the full name, for example:
  - `#TRIG` (min `#TR`), `#MESS` (min `#MES`), `#EVAL` (min `#EVA`), `#EXEC` (min `#EXE`)
  - `#DBDEL` (min `#DBD`), `#CONFIG` (min `#CONF`), `#EDIT` (min `#ED`), `#COND` (min `#COND`)
  - `#CHAR` (min `#CH`), `#RAISE` (min `#RAISE`), `#VAR` (min `#VA`), `#DIR` (min `#DIR`)

  The working rule, which is consistent with every example: **a word resolves to command C if it is a prefix of C's full name and at least as long as C's minimum abbreviation.**
  - UNVERIFIED: the help never states this rule in words for cMUD.
  - A word longer than the full name, such as `#TRIGGERS`, does not match. UNVERIFIED.
- **Symbolic names.** `#C+ #C- #H+ #H- #T+ #T- #T?` have DB helpnames `cplus`, `cminus`, `hplus`, `hminus`, `tplus`, `tminus`, `tques`. These are help-index keys, not abbreviations. Type the symbolic name in full.
- **No abbreviation in the DB.** `dump`, `expand`, and `test` have an empty helpname. Treat them as full-name-only. UNVERIFIED.
- **`#CONNECT`.** The DB helpname is `con` and the help index is `cmud_#conn`. The help syntax line shows `#CON`. Use `con`.
- **Collisions.** Under the prefix rule, a few typed words match two commands. Suggested resolution, UNVERIFIED: an exact full-name match wins first; next, a command whose minimum abbreviation equals the typed word exactly; otherwise the word is ambiguous.

  | Typed | Candidates (min abbrev) | Suggested winner |
  |---|---|---|
  | `#QUE` | `#QUERY` (qu), `#QUEUE` (que) | `#QUEUE` (exact abbreviation) |
  | `#RET` | `#RETRACE` (re), `#RETURN` (ret) | `#RETURN` |
  | `#SCR` | `#SCRIPT` (scr), `#SCROLL` (sc) | `#SCRIPT` |
  | `#STA` | `#STATE` (sta), `#STATUS` (st) | `#STATE` |
  | `#STAT` | `#STATE`, `#STATUS` | ambiguous. UNVERIFIED: first match in table order would give `#STATE` |
  | `#UNT` | `#UNTIL` (un), `#UNTRIGGER` (unt) | `#UNTRIGGER` |

- **`#number` form.** `#` followed by a number (`#10 kill mound`) is the repeat shortcut. See `#nnn`.
- **Unknown `#word`.** The help does not say what happens with an unknown `#word`: sent to the MUD, or reported as a syntax error. UNVERIFIED. The package editor syntax checker (Ctrl-K) and the Compatibility Report flag syntax errors in stored scripts.

### 1.3 Line and statement structure

- **Separator.** `;` separates commands: "It's important to never put any spaces around the ; character" (Help, Scripting). Shift-Enter in the command line "works just like the command separator character".
- **Start lines with commands.** "Each line of your scripts in CMUD must start with a command, either a zScript command or a literal command to be sent to the MUD." A line that starts with an expression or function result, such as `#forall @SomeList {%i}`, does not send the item as it did in zMUD. Use `#EXEC %i`, `#SEND`, `#SENDRAW`, or `#CALL`. The help calls this "a bug and will be fixed in a future version".
- **Non-command lines.** A line that is not a command, alias, path, or assignment is sent to the MUD. Aliases are expanded, and `.path` or `.nsew` speedwalks are expanded into direction commands.
- **Assignment.** `varname = value` and `varname := value` are statements. `$local = value` assigns a local variable. `@VarName = 2592` is an error in cMUD; it was accepted in zMUD.
- **Focus prefix.** `window:commands` and `:window:commands` send commands to another window (see `#EXECWIN`, `#ALL`, and section 4).
- **Multi-line scripts.** A brace-delimited argument can span lines, for example:

  ```
  #SECTION VarSection {
    ...
  }
  ```

  `#SWITCH` has a specific multi-line rule. "To use the multiline syntax in CMUD, the first expression and command must be on the same line as the #SWITCH, and each new expression and command must be on their own lines, indented from the first." The help does not give a general continuation rule. UNVERIFIED: an indented following line continues the argument list of the previous command.
- **Compilation.** Scripts are compiled to byte code and cached. `#EXEC`/`%exec` compile a string at run time, which is slower. Behaviour is the same as interpretation except for speed.
- **Incoming text.** cMUD does not process incoming MUD text while a script is executing. zMUD did; see `#PRIORITY`.

### 1.4 Named parameters, `%1..%99`, and locals

- **Positional parameters.** Aliases, events, functions, and triggers receive arguments in `%1..%99`. `%-1..%-99` hold the n-th argument and every argument after it, each parsed (quotes removed) and joined with single spaces (cMUD source); with Parse arguments off, `%-1` is the text as typed. `%param(n)`, `%params(n)`, `%numparam`, and `%0` are also available; `%0` is the whole matched text in some trigger kinds.
- **Named parameters.** Write `name($a,$b)` immediately after the setting name, with no space before `(`. Each name must begin with `$`, because each one creates a local variable. This works for `#ALIAS`, `#EVENT`, `#FUNCTION`, and `#VARFUNC`.
- **Run-time expansion.** In cMUD, `%1..%99` "are expanded at runtime as normal variable references and cannot cause parsing problems depending upon their values." Do not put them inside `""` quotes, because "variable references are not expanded within quotes in CMUD."
- **Local variables.** Locals (`$x`) are scoped to the `{}` script block where they are defined. Referencing an undefined local is an error.
- **Parameter levels.** cMUD's help says `%%1` was removed, but the cMUD source (checked 2026-11-30) and Zugg's release test script show that it counts **parameter levels** instead. Code runs at level 1; a stored argument (an alias body, a trigger's commands, a #VARFUNC value) is level 2, and a stored argument inside that is level 3. A reference with as many `%` signs as its level is the creating script's parameter; any other is kept as written for the new setting. So `#ALIAS make {#ALIAS %1 {cast %%1 %1}}` then `make heal` stores `cast heal %1`, and `heal Zugg` sends `cast heal Zugg`. This reverses zMUD, where `%1` was immediate and `%%1` delayed. Command blocks such as `#IF {...}` add no level. zMUD's `@@var` does not exist in cMUD. Named parameters and locals are the clearer way to build settings. azMUD's `zMUDParams` switch (Preferences › Scripting) brings back zMUD's meaning for old scripts.

### 1.5 Argument conventions (braces, quotes, parentheses, bare words)

Arguments follow the command name and are separated by whitespace. A bare word is a single argument. Group multiple words with `{}` or `""`. The help's example: `#VA people john mary joseph` gives three arguments (name `people`, value `john`, default `mary`, class `joseph`). `#VA people {john mary joseph}` gives one value.

What each delimiter does to an argument's value (Help, Variables and "#VAR command" change note):

| Form | Meaning |
|---|---|
| `{text}` | String with variable/function expansion but **no expression evaluation**. As a `#VAR`/assignment value it gives the type String (expanded): re-expanded on read when it still holds `@` or `%`, never evaluated (VERIFIED in cMUD 3.34, 2026-11-30). "{} works similar to "" quotes. The difference is that variables are expanded within {}, but not expanded within ""." For command-block arguments (`Command`/`CommandStore` kinds), `{}` delimits a script that is compiled and executed or stored, not expanded at call time. |
| `"text"` | Literal string: no variable expansion. The enclosing quotes are not part of the value. `#SEND "hello there"` sends the text "without the quotes". `#VAR b "@a+1"` stores `@a+1`. |
| `(expr)` | Forces expression evaluation. It is required around the condition of `#IF`, `#WHILE`, `#UNTIL`, and `#SWITCH` (`Boolean` kind). VERIFIED in cMUD 3.34 (2026-11-30): in a text argument a `(...)` group standing alone as a word is evaluated too (`#SHOW a (1+2) b` shows `a 3 b`; `#SHOW (abc)` shows `abc`; `%concat((1+2),x)` is `3x`), while one joined to other text (`(1+2)x`, `x(1+2)`, `[(5)]`) is a Parse Error. In braces or quotes it is literal, and text sent to the MUD keeps it. |
| bare `value` | Depends on the parameter kind (1.6). For `#VAR`, "the #VAR command will evaluate expressions as expected": `#VAR b @a+1` stores 3. For `String` kinds, the bare word is expanded. |

- **Leading `@`.** Commands that take a variable name (`VarName` kind, and `Name` for most settings) expect the name **without** the leading `@`. A leading `@` is treated as an indirect reference: `#VA @simple def` creates the variable whose name is the value of `@simple`. `#SHOWDB` is the exception: it expects `@dbvar`.
- **Class argument.** Setting-creation commands take an optional class argument, usually after the command block: `"tells"`, `"tells|darker"`, `"Class1/Class2"`, `"/Class2"`, or `./`.
  - A class that does not exist is created.
  - An empty `""` class means the current or default class.
  - `/name` and `./name` path semantics: see `#VARIABLE` and section 4. The help contradicts itself on `/Subclass`.
- **Optional leading `id`.** Trigger-type commands (`#TRIGGER #ACTION #TEMP #REGEX #ONINPUT #MXPTRIG #ALARM #CONDITION`) accept an optional leading `id`. The help examples quote the id (`#TRIGGER "InvTrig" {Inventory} {...}`) or leave it bare (`#ALARM example {*5} {...}`). The pattern "should always be enclosed in braces {}".
  - UNVERIFIED how the parser tells an id from a pattern. The likely rule: when there are more leading non-block arguments than the pattern alone needs (for example, two arguments before the `{commands}` block), the first is the id.
  - A pattern written in parentheses, `#TRIGGER (@a=1) {...}`, makes an Expression trigger.
- **Options argument.** Options are a string list: `{prompt|nocr}` or `"Skip|Param=5"`.
- **Filling positional slots.** To reach a later positional argument, pass `""` or `{}` for the skipped ones: `#KEY F1 {eat bread} {} {append|nosend}`, `#MENU "Eat" {} "" "MySubMenu"`.

### 1.6 Parameter kinds (DB `commanddb_params.tsv`)

Every command parameter in the DB has a *kind*. The kind tells the parser how to pre-process the raw argument text before the command runs. Columns:

- `islit` = literal / unparsed
- `expand` = variables expanded
- `expandnum` = expansion depth
- `expr` = evaluate as expression
- `notrim` = do not trim whitespace
- `quote` = quote handling

| id | Kind | islit | expand | expandnum | expr | notrim | quote | DB description |
|---|---|---|---|---|---|---|---|---|
| 3 | String | 0 | 1 | 0 | 0 | 0 | 1 | A generic string value with all variables expanded. |
| 4 | Command | 0 | 1 | -1 | 0 | 0 | 0 | Argument is a set of script commands. Only perform the immediate <> and [] expansions. |
| 5 | Pattern | 1 | 0 | 0 | 0 | 1 | 0 | A trigger pattern. The pattern is parsed by the trigger command itself. |
| 6 | Expression | 0 | 0 | 0 | 1 | 0 | 1 | Evaluates the argument as an expression and returns the result. |
| 8 | Alarm | 1 | 0 | 0 | 0 | 1 | 0 | Leave argument untouched so Alarm command can parse it |
| 9 | WindowName | 0 | 1 | 1 | 0 | 0 | 1 | Same as Name but used for commands and functions that expect the name of a session window. |
| 10 | Color | 0 | 1 | 0 | 0 | 0 | 1 | Same as String, but used for commands/functions that take a color name. |
| 11 | FileNumber | 0 | 0 | 0 | 1 | 0 | 1 | Save as Expression but used by commands and functions expecting a file number. |
| 12 | FileName | 0 | 1 | 1 | 0 | 0 | 1 | Same as Name but used by commands and functions that expect a file name. |
| 14 | Direction | 0 | 1 | 0 | 0 | 0 | 1 | Same as String but used for commands and functions that take a map direction. |
| 18 | ClassName | 0 | 1 | 1 | 0 | 0 | 1 | The name of a class. Allow a single variable expansion level for indirect addressing. |
| 23 | Range | 1 | 0 | 0 | 0 | 0 | 1 | A Range of values. Can be a min and max value separated by a comma, or just a single value. Parsing is done by the command itself. |
| 24 | Name | 0 | 1 | 1 | 0 | 0 | 1 | A string with variables only expanded one level for indirection. |
| 25 | Literal | 1 | 0 | 0 | 0 | 0 | 0 | A generic unparsed argument. |
| 26 | Boolean | 1 | 0 | 0 | 0 | 0 | 0 | Used for commands such as IF, WHILE, etc. It is parsed and evaluated as needed by the specific command. |
| 27 | Record | 0 | 1 | 0 | 0 | 0 | 1 | Same as String but used for commands and functions expecting a database record string. |
| 28 | CommandStore | 1 | 0 | -1 | 0 | 0 | 0 | Commands stored in a script. %1..%99 are expanded. |
| 29 | ExpressionStore | 1 | 0 | -1 | 0 | 0 | 0 | Expression stored in function |
| 30 | StringStore | 1 | 0 | -1 | 0 | 0 | 0 | String stored in a setting |
| 31 | VarName | 1 | 0 | 0 | 0 | 0 | 0 | Name of a variable or local variable |
| 32 | List | 0 | 1 | 0 | 0 | 0 | 1 | Same as String but used for commands and functions expecting a string list. |
| 33 | ListRef | 0 | 1 | 0 | 0 | 0 | 1 | Same as List but if the variable doesnt exist it is NOT created. |

Kind 0 (`None`) marks an unused parameter slot.

How to read the table. The groupings below are derived from the column values and descriptions. Behaviours not spelled out in the DB description are UNVERIFIED.

- **Evaluated.** `Expression` and `FileNumber` are evaluated as expressions (`expr=1`). The command receives the value, for example `#ADD`'s amount, `#LOOP`-style counts, or `#IF`-style flags passed as `Expression`.
- **Expanded strings.** `String`, `Color`, `Direction`, `Record`, `List`, and `ListRef` are fully expanded: `@var`, `%func()`, `%1`, and `$local` references are replaced. Quoting rules from 1.5 apply (`quote=1`: a `"..."` argument is taken literally and its quotes are removed). They are not evaluated as expressions, so `1+2` stays the text `1+2`.
- **Name-like.** `Name`, `WindowName`, `FileName`, and `ClassName` are expanded **one level only** (`expandnum=1`). `@b` becomes the value of `b`, and that value is not expanded again. This supports indirection such as `#UNVAR @b` without double expansion.
- **Parsed by the command itself.** `Pattern`, `Alarm`, `Range`, `Literal`, `Boolean`, and `VarName` are passed raw (`islit=1`).
  - `Pattern` and `Alarm` are also not trimmed (`notrim=1`).
  - The trigger engine does its own `@var` substitution in patterns at match time. "You can also include variables in your pattern, and the name of the variable will be replaced with its value before the pattern match is performed." `#REGEX` patterns are "expanded for @var variable references". `#ALARM` does not expand its time pattern at creation.
  - `VarName` is the bare variable name, `$local` or global, without `@`.
- **Stored, not run now.** `CommandStore`, `ExpressionStore`, and `StringStore` hold text that is **stored** in a setting (alias body, trigger script, button caption, status text, and so on). `expandnum=-1` means only the "immediate" level is processed.
  - For `CommandStore`: "%1..%99 are expanded". When a trigger or alias creates another setting, the creating script's `%1..%99` and `$locals` are substituted into the stored text. The help's example: `#ALIAS make($spell) {#ALIAS $spell($target) {cast $spell $target}}` stores `cast heal $target`.
  - Otherwise `@var` references stay as text and are evaluated when the setting runs.
  - `StringStore` (menu captions, `#PICK` items, `#STATUS`, `#SUB` replacement text) are expanded when displayed or used. For example, `#MENU "Eat %selword"` expands "when the menu is displayed".
- **Script block run now.** `Command` is compiled as a nested script block and executed by the command, as in `#IF`, `#LOOP`, `#FORALL`, and `#SECTION`. The "immediate <> and [] expansions" referred to are zMUD syntax that cMUD removed (section 4), so in cMUD a `Command` block is effectively passed through unexpanded. It is expanded and executed at run time.

### 1.7 Command-table flag columns (DB `commanddb.tsv`)

The DB help does not document the command-level columns. These readings are inferred from which commands carry which values, so all of them are UNVERIFIED.

- **`preexpand`** takes the values `0`, `2`, `4`.
  - `0` appears on commands that parse or evaluate their own arguments: control structures (`#IF #LOOP #WHILE #FORALL #CASE #SWITCH`), variable-name commands (`#ADD #ADDITEM #MATH #NEWVAR #VARFUNC`), and trigger definers that take raw patterns (`#CONDITION #ONINPUT #REGEX #MXPTRIG`).
  - `2` is the ordinary default: arguments are pre-processed according to their parameter kinds before the command runs.
  - `4` appears only on thread-suspending or synchronizing commands (`#WAIT #WAITFOR #WAITSIGNAL #WAITTHREAD #SECTION #SUSPEND`). Scripts containing these run in a new thread (see `#WAIT`).
- **`full`** is `1` on `#DBPUT #DUMP #KILLALL #LOCAL #LOOK #MODULE #NOSAVE #RECALL #TEST #UNTIL #URL #ZONE`. Meaning unknown.
- **`repeat`** (blank/`0` = none) tells how parameters beyond p3 take their kinds.
  - `3`: p3's kind is reused for all further arguments. Examples are variadic `#SHOW`/`#SAY`/`#ECHO`/`#PICK`/`#YESNO`/`#CASE` and the 4th argument of `#WAITFOR`/`#WAITSIGNAL`.
  - `2`: the p2..p3 pair repeats. Examples are `#SWITCH` `(expr) {cmd}` pairs, `#NEW` field/value pairs, and `#RAISEEVENT` arguments.
- **`app`** is `1` on automapper, speedwalk/path, and database-module commands (plus `#PUEBLO` and `#WIZLIST`). It probably marks commands implemented by the application or modules rather than the core script engine.
- **`pluginid`**: `-1` marks the original (zMUD-lineage) command table. `0` (with `comindex=0`) marks commands added in cMUD, which matches the help's "New Commands" lists. `#PRIORITY` is also `0`: it was re-added as a compatibility no-op.

### 1.8 Echo and output commands at a glance

From the "Display Text Output" help page:

- `#SHOW` "Goes into the lowest level buffer and is treated exactly as mud text would be". Triggers fire on it; Telnet codes are processed.
- `#SAY` goes to the window that originated the script. The text is triggerable but only display codes (MXP/ANSI) are recognized.
- `#ECHO` goes to the same level as `#SAY`, but always to the currently focused window.
- `#PRINT` is display-only: it handles the same display codes but "is above what triggers look at".

---

## 2. Category index

The categories come from the help's Scripting Reference pages (`cmud_ref_*`) and the per-article `categories=` tags. A command can appear in several categories. `(v3)` marks commands listed in "Whats new in v3 / New commands". `(cMUD)` marks commands in the "Changes for zMUD users / New Commands" list. `(DB only)` marks commands that have no help article.

| Category | Commands |
|---|---|
| Loops / loop structures | `#ABORT` `#BREAK` `#CONTINUE` `#EXIT` `#FORALL` `#LMAP` `#LOOP` `#LOOPDB` `#REPEAT` `#UNTIL` `#WHILE` `#nnn` (`#number`), `#PRIORITY` (DB only, legacy) |
| Conditionals | `#CASE` `#IF` `#SWITCH` (cMUD) |
| Control (trigger states, suspend/resume) | `#RESUME` `#SET` `#STATE` `#SUSPEND` |
| Triggers and events | `#ACTION` `#ALARM` `#CONDITION` `#EVENT` (cMUD) `#FIRE` `#MXPTRIG` `#NOINPUT` `#ONINPUT` `#RAISEEVENT` (cMUD) `#REGEX` `#SENDSB` (cMUD) `#SETPROMPT` `#TEMP` `#TRIGGER` `#UNEVENT` (v3) |
| Create/modify settings | `#ALIAS` `#BUTTON` `#CLASS` `#DIRECTION` `#EDITOR` `#FUNCTION` (cMUD, changed) `#GAUGE` `#KEY` `#MENU` `#MODULE` (cMUD) `#NOSAVE` (cMUD) `#RENAME` `#STATUS` `#STWIN` `#STYLE` (v3) `#T+` `#T-` `#TAB` `#UPDATE` (v3) |
| Removing settings | `#DELCLASS` `#KILLALL` `#UNALIAS` `#UNBUTTON` `#UNCLASS` `#UNDIR` `#UNEVENT` (v3) `#UNKEY` `#UNLOAD` (v3) `#UNMENU` `#UNPATH` (v3) `#UNSTYLE` (v3) `#UNTAB` `#UNTRIGGER` `#UNVAR` |
| Variables | `#LOCAL` (cMUD) `#NEWVAR` (cMUD) `#RESET` `#TEMPVAR` (v3) `#VARFUNC` (cMUD) `#VARIABLE` |
| Math | `#ADD` `#MATH` |
| Lists (string lists) | `#ADDITEM` `#DELITEM` `#DELNITEM` `#SORT` (cMUD) |
| Records (database/table variables) | `#ADDKEY` `#DELKEY` `#LOOPDB` `#SHOWDB` `#SHOWTABLE` (v3) |
| Functions | `#FUNCTION` `#RESULT` (cMUD) `#RETURN` (cMUD) `#VARFUNC` (cMUD) |
| Display | `#CLR` `#COLOR` `#CW` `#ECHO` `#ECHOPROMPT` `#EVALUATE` `#FREEZE` `#GAG` `#GAGBLOCK` `#GAGLOG` `#GAGOFF` `#GAGON` `#GAGSPACE` (cMUD) `#HIGHLIGHT` `#IMAGE` `#MXP` `#PCOL` `#PRINT` `#PSUB` `#SAY` `#SAYADD` (cMUD) `#SAYPROMPT` `#SCROLL` `#SHOW` `#SHOWARR` `#SHOWDB` `#SHOWPROMPT` `#SHOWTABLE` (v3) `#STYLE` (v3) `#SUBSTITUTE` `#UNGAG` `#WRAP`; debug-only `#EXPAND` `#DUMP` (DB only) |
| MultiWindow | `#ALL` `#C+` `#C-` `#CAPTURE` `#CLOSE` `#EXECWIN` (cMUD) `#MAKEWINDOW` `#NAME` `#WINDOW` |
| Session | `#CHARACTER` `#CONNECT` `#DISCONNECT` `#HOST` `#IGNORE` `#LOAD` `#PW` `#SAVE` `#SESSION` `#UNLOAD` (v3) `#VERBATIM` |
| Files | `#CLOSE` `#ERASE` `#FILE` `#FTP` `#IMAGE` `#LOG` `#READ` `#RESET` `#SEND` `#TYPE` `#WRITE` `#WRITELOG` `#GAGLOG` `#HISTLOAD` (v3) `#HISTSAVE` (v3) `#DEBUGFILE` |
| Database module | `#DBCLOSE` `#DBDELETE` `#DBFIRST` `#DBGET` `#DBLOAD` `#DBNEXT` `#DBOFFLINE` `#DBONLINE` `#DBPREV` `#DBPUT` `#DBRESET` `#DBSAVE` `#FIND` `#LOOPVIEW` `#NEW` `#QUERY` `#VIEW` |
| SQL (v3) | `#SQLDB` `#SQLCLOSE` |
| Automapper | `#CONFIGURE` `#DESCRIBE` `#DOOR` `#FIND` `#LOCATION` (v3) `#LOOK` `#MAKEROOM` `#MAPQUERY` `#MERGE` `#MOVE` `#NODIR` `#NOMAP` `#OK` `#PORTAL` `#QUEUE` `#RECALL` `#TAG` `#TELEPORT` `#TRACK` (v3) `#UNLOC` (v3) `#UNPORTAL` `#WITHLOC` (v3) `#ZONE` (DB only) |
| Paths | `#BACKUP` `#MAP` `#MARK` `#PATH` `#PATHHIGH` `#RECORD` `#RETRACE` `#UNPATH` (v3) |
| Speedwalking (slow walk) | `#OK` `#PAUSE` `#SLOW` `#STEP` `#STOP` `#WALK` |
| Tick timer | `#T?` `#TIMER` `#TSET` `#TZERO` |
| Sounds and external programs | `#BEEP` `#CALL` `#COM` `#DDE` `#LAUNCH` `#MEDIA` `#PLAY` `#PLUGIN` `#URL` |
| DDE/COM | `#CALL` `#COM` `#DDE` |
| Other script languages | `#LUA` (cMUD) `#MSS` `#SCRIPT` `#SS` |
| User interface I/O | `#AFK` `#CMD` (cMUD) `#H+` `#H-` `#HISTORY` `#INPUT` `#MENU` `#MESSAGE` `#PICK` `#PROMPT` `#YESNO` |
| Threads | `#RESUME` `#SECTION` (cMUD) `#SIGNAL` (cMUD) `#STOP` `#SUSPEND` `#THREAD` (cMUD) `#WAIT` `#WAITFOR` (cMUD) `#WAITSIGNAL` (cMUD) `#WAITTHREAD` (cMUD) |
| Debugger | `#DEBUG` (cMUD) `#DEBUGFILE` `#WATCH` (DB only) `#UNWATCH` (DB only) |
| Special characters | `#DEFAULT` `#NODEF` |
| Protocols (telnet/MXP/GMCP/Pueblo) | `#MXP` `#MXPTRIG` `#PUEBLO` `#SENDGMCP` (v3) `#SENDSB` (cMUD) `#SENDRAW` (cMUD) |
| Miscellaneous | `#CR` `#EXECUTE` `#EXECWIN` `#HELP` `#NOOP` `#SEND` `#SENDPROMPT` `#SENDRAW` `#SENDSB` `#VERSION` `#WIZLIST` `#WAIT`; `#TEST` (DB only) |

The help's "Changes for zMUD users > New Commands" list names **#WAITHREAD**, a typo for `#WAITTHREAD`.

Checked against the online knowledge base (added from the online KB, September 2026). All 244 online command pages are in §3, and nothing in the online Scripting Reference category pages is missing. Differences from the offline help:

- The offline help lacks the "Create/Modify Settings" category page (k=2711; its index name `cmud_ref_settings` clashes with the "Settings" page, so the extraction kept only one). Its list is the row above. It writes `#EDIT name kind` ("Edit the specified setting"), an abbreviation of `#EDITOR`. The online page has no `#FUNCTION`, `#NOSAVE`, `#STYLE` or `#UPDATE`.
- The online "Miscellaneous" page (k=2723) also lists `#DEBUG`, `#FTP`, `#MSS`, `#SCRIPT` and `#SS`. This table puts them under Debugger, Files and Other script languages.
- The online "Files" page (k=2718, revised 2016) adds `#WRITELOG text`: "Writes a line of text to the currently active log".

---

## 3. Command entries (alphabetical)

Entry layout:

- Heading and aliases.
- **Syntax**, where `[ ]` marks optional (italic in help).
- The **DB** block.
- **Semantics**, as bullets taken from the help, plus the DB where it adds detail.
- **Examples**, copied from the help.
- **Notes**, including cMUD/zMUD status.

### #ABORT

**Syntax:** `#AB [all]`

- **Min. abbreviation (DB helpname):** `#AB`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — If present and non-zero, aborts entire script instead of just current program block (same as #EXIT).  Use #EXIT instead of #ABORT 1 for new scripts.
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Aborts further parsing of the current command line.  Commands after this on the same line are discarded.  Within a script it aborts the current block, such as the current #IF or #LOOP block.

**Semantics**

- Aborts further parsing of the current command line: "Commands after this on the same line are discarded." It also aborts processing of the current program block, such as the enclosing `#IF` or `#LOOP` block.
- If the flag is present and non-zero, "all active scripts are aborted instead of just the current program block". The DB says this is the same as `#EXIT` and recommends `#EXIT` in new scripts.
- The help's example uses the word `all` as the flag (`#abort all`). UNVERIFIED how `all` evaluates as an `Expression`. It is probably treated as a non-empty or true value. Implementers should accept `all` or any non-zero value.

**Examples**

- `get all corpse;#ABORT;split` sends `get all corpse`. `split` is ignored.
- `#IF (@Name="Zugg") {Command 1;#abort;Command 2};Command 3`: Command 3 always runs. Command 2 never runs.
- `#IF (@Name="Zugg") {Command 1;#abort all;Command 2};Command 3`: if the name matches, both Command 2 and Command 3 are aborted.

**Notes:** The help contrasts this with `#EXIT`, which exits the current script and returns to the caller.

### #ACTION

**Syntax:** `#AC [id] {pattern} {commands} [class options]`

- **Min. abbreviation (DB helpname):** `#AC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — The pattern to be tested
  - p2 `CommandStore` — The command(s) to be executed
  - p3 `ClassName` — The name of the class that the trigger belongs to.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Executes a command when text matching a pattern is received from the MUD.  Same as TRIGGER command.

**Semantics:** A synonym of `#TRIGGER`; see that entry. The id/pattern/commands/class/options arguments are identical.

### #ADD

**Syntax:** `#AD varname value`

- **Min. abbreviation (DB helpname):** `#AD`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` (required) — Name of variable to add to.
  - p2 `Expression` (required) — Numeric expression to be added to the variable, or string to be appended
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Add a number to a variable.  If the variable is a string, the value is appended to the variable

**Semantics**

- Adds *value* to the current value of variable *varname*. It is "included for backwards compatibility"; the preferred form is `varname = @varname + value`.
- Do not put `@` before *varname*.
- "If amount is not numeric, an error occurs." DB: "If the variable is a string, the value is appended to the variable". The sources conflict. UNVERIFIED: the likely behaviour is that a numeric variable plus a numeric amount adds, and a string variable gets the value appended.
- *value* can be a variable reference. Use a negative amount to subtract.

**Examples**

- `#ADD moves 1` is the same as `moves = @moves + 1`.
- `#ACTION {You get (%d) coins} {#ADD gold %1}`

**Notes:** When called from Lua it returns the Var object.

**cMUD Compatibility:** cMUD 3.34 works out whole-number `+`, `-` and `*` in floating point past 2^53 and gives 0 past 2^63 (VERIFIED). azMUD is exact unless `CmudBigNumbers` is on or the script is in a package that runs as cMUD (language reference §5).

### #ADDITEM

**Syntax:** `#ADDI listname item`

- **Min. abbreviation (DB helpname):** `#ADDI`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` (required) — Name of the string list variable
  - p2 `String` (required) — Item to be added to list
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Add an item to a string list

**Semantics**

- Adds *item* to the string list variable *listname*. The list is created if it does not exist.
- **Duplicates are not added** by this command. Use `%additem` to add a duplicate.
- Do not use `@` before the list name.
- If the list is kept sorted (`#SORT`), the item is inserted in sorted position; see the `#SORT` example.

**Example:** `#ADDITEM Friends Zugg`

### #ADDKEY

**Syntax:** `#ADDK varname key value`

- **Min. abbreviation (DB helpname):** `#ADDK`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` (required) — Database record to be modified.  Use %rec to change the current database record, or omit this parameter to use current database record.
  - p2 `String` — Key to be added.  Or, an entire database record to set multiple key/values.
  - p3 `String` — Value of key to be added
- **DB flags:** `preexpand=0 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Add a key-value pair to a database record.  First parameter is the name of a database key/value variable, or %rec for current database record, or a specific database record number.

**Semantics**

- Adds a key=value pair to a record (database/table) variable. Keys are unique; an existing value for the key is replaced.
- Do not use `@` before *varname*.
- `#ADDKEY recordvar {field=key|field=key...}` assigns several keys at once.
- `#ADDKEY dbrec {field1|field2|...} Value` sets several fields to the same value.
- DB: the first parameter may also be `%rec` (current database record) or a specific database record number. "Omit this parameter to use current database record."
- v3: a value can be a string list or table, which gives nested structures. Example: `#ADDKEY db list @list`, then `@db.list.2`.

**Examples**

- `#ADDKEY db Name Zugg`
- `#ADDKEY db {Name=Zugg|Level=20}`
- `#ADDKEY db {Name|Level} ""` clears both keys.

**cMUD Compatibility:** cMUD 3.34 stores a table's keys in SuperObject hash order (`#ADDKEY kt name Zugg;#ADDKEY kt level 20` shows `level=20|name=Zugg`, VERIFIED). azMUD keeps the order the keys were added unless `CmudTableOrder` is on or the script is in a package that runs as cMUD.

### #AFK

**Syntax:** `#AFK [password]`

- **Min. abbreviation (DB helpname):** `#AFK`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — The password required.  If blank, prompt for a password is given
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Pop up a window locking zMUD until a password has been entered

**Semantics**

- Shows a dialog that locks cMUD until the password is entered.
- If no password is given, the user is first prompted for the locking password.

**Examples:** `#AFK`, `#AFK test`

### #ALARM

**Syntax:** `#ALA [id] {timepattern} {commands} [class]`

- **Min. abbreviation (DB helpname):** `#ALA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Alarm` — The time pattern to be matched
  - p2 `CommandStore` — The command(s) to be executed.
  - p3 `ClassName` — The class name that this trigger belongs to.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute a command when a specific time arrives, either real time or MUD connection time.

**Semantics**

- Creates a time-based trigger.
- **Time pattern format** is `hours:minutes:seconds`. Hours and minutes are optional; a missing field is assumed to be `*`.
  - `*` matches any value.
  - `*value` matches when the time MOD value is zero (`*10` matches 10, 20, 30...).
  - A leading `-` uses connection time instead of the current clock time (`-30:00` means every 30 minutes of connect time).
  - A leading `+` makes a **one-time alarm** that runs *commands* once and then deletes itself (`+5` means in 5 seconds).
  - Fractional seconds are allowed. "The smallest unit of time you can use is a millisecond."
  - A **repeating** alarm cannot match an interval of half a second or less; the fastest is `#alarm 0.501 {...}`. One-time alarms are not restricted.
- With only *id* and *timepattern*, it **changes the pattern** of the existing alarm with that id (`#ALARM example {+3}`).
- The time pattern is **not expanded** for variables or functions at creation time. `#ALARM {+@temp} {...}` shows `@temp` unexpanded in the pattern display, but the value is "expanded internally, so changing temp will not affect when the alarm triggers." To build a pattern dynamically, use `#EXEC` with `%concat`. To change the firing time later, use `%alarm`.
- Alarms can be suspended and resumed (`#SUSPEND`, `#RESUME`).
- In a multistate trigger, `Alarm` is also a trigger type.

**Examples**

- `#ALARM {-30:00} {save}`
- `#ALARM {3:00:00} {gossip "Why aren't you sleeping?"}` fires at 3am local time.
- `#ALARM {+5} {save}`
- `#ALARM example {*5} {#ECHO example}` then `#ALARM example {+3}`
- `#EXEC {%concat(":Tells:#ALARM +",@temp," {#CLR}")}` creates an alarm in another window.

### #ALIAS

**Syntax:** `#AL [aliasname {commands} classname]`

- **Min. abbreviation (DB helpname):** `#AL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` — The name of the short-cut
  - p2 `CommandStore` — The command(s) to be executed.
  - p3 `ClassName` — The class name that this alias belongs to.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Assign a command to a short-cut name.

**Semantics**

- Assigns *commands* to the shortcut *aliasname*.
- The name must start with a letter; digits are allowed after the first letter (`t5` is valid, `5t` is not).
- With no arguments, all aliases are listed. With only a name, that alias's definition is displayed.
- *classname* is the class to create the alias in; the default is the current class. The class is created if missing, and nested classes use `"tells|darker"`.
- **Arguments.**
  - `%1..%99` hold the words after the alias name.
  - `%-1..%-99` hold that parameter and all the ones after it: `%-1` is every argument, `%-2` every argument from the second. cMUD joins the parsed arguments with single spaces, so quotes are removed and runs of spaces become one (`tl a "b c"` gives `%-2` = `b c`).
  - An argument that starts with `(` is an expression running to the next unbracketed space, and the alias gets its value: `sh (@a+1)` passes 124 when `@a` is 123 (cMUD source). `{...}` is expanded, `"..."` is literal.
  - `%param(n)` and `%params(n)` are equivalents.
  - Given the input `alias foo bar`: `%1`=`foo`, `%2`=`bar`, `%-1`=`foo bar`, `%-2`=`bar`.
- **Named parameters:** `#ALIAS kk($target) {kill $target;kick $target}`. Names must begin with `$` and are separated by commas, with **no space** between the alias name and `(`.
- **No auto-append (change from zMUD).** Unused arguments are *not* appended to the expansion. Use `%params`. The per-alias "Auto Append" option restores zMUD behaviour and is enabled on aliases imported from zMUD `.MUD` files.
- Tab completion: typing an alias name alone and pressing TAB replaces it with the alias body.
- Aliases can create aliases. `#AL make($spell) {#ALIAS $spell($target) {cast $spell $target}}`: `make heal` creates `#ALIAS heal($target) {cast heal $target}`.

**Examples**

- `#AL fs {fill waterskin statue}`
- `#AL fs {fill @container statue}` expands `@container` at run time.
- `#AL kk {kill %1;kick %1}`
- `#alias zt {tell zugg %-1} "tells"`
- `alias dt {tell darker %-1} "tells|darker"`. This help example omits the `#`. UNVERIFIED whether that is a typo or relies on an alias; treat it as `#alias`.

**Notes**

- `%%1` inside a stored block is the creating alias's `%1` (parameter levels, section 1.4); `%1` there belongs to the new setting.
- zMUD's special aliases (`atconnect`, `atexit`, ...) are replaced by events (`onConnect`, ...).
- Lua returns the Alias object.

### #ALL

**Syntax:** `#ALL {commands}`

- **Min. abbreviation (DB helpname):** `#ALL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Command(s) to be sent
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Send a command to all active windows.

**Semantics**

- Sends (executes) the commands in all character windows.
- This replaces zMUD's `:`-to-all-windows syntax, which cMUD does not support (see section 4).

**Example:** `#ALL {quit}`

### #BACKUP

**Syntax:** `#BA`

- **Min. abbreviation (DB helpname):** `#BA`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Remove the last direction from the currently recorded path and return to the last location in the MUD.

**Semantics**

- Removes the last direction from the currently recorded path.
- The step count of a repeated direction is decremented: `.n4s` becomes `.n3s`.
- The Paths introduction says it "will also attempt to move you to your previous location (e.g. if you went north by mistake, then did #BACKUP, you will be moved south)". The DB says "...and return to the last location in the MUD." The command article itself does not mention moving. UNVERIFIED: the likely behaviour is to also send the reverse direction.

**Example:** path `.nsew` becomes `.nse`.

### #BEEP

**Syntax:** `#BEEP [value]`

- **Min. abbreviation (DB helpname):** `#BE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — The window event corresponding to the sound you want to hear.  The default beep sound is zero.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Sound the bell.

**Semantics**

- Plays the current beep sound. A numeric *value* plays the corresponding Windows event sound instead; the default beep is 0.
- Does not block, so two consecutive beeps sound as one. Use `#ALARM` for a delay.

**Examples:** `#BEEP 16`, `#BEEP;#ALARM {+.5} {#BEEP}`

### #BREAK

**Syntax:** `#BREAK`

- **Min. abbreviation (DB helpname):** `#BR`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Exits the current loop

**Semantics**

- Must be used inside a loop.
- Exits the innermost loop and continues with the statement after it.

**Example:** `#LOOP 10 {#IF (%i = 5) {#BREAK};#SHOW %i};#SHOW after` displays 1,2,3,4,after.

**Notes**

- New in cMUD as a loop control.
- **zMUD compatibility:** in zMUD, `#BREAK` was a *debugger breakpoint* command (zMUD manual: "causes a breakpoint, which stops execution of script and loads the debugger"). Imported zMUD scripts that used it as a breakpoint will instead break out of loops.

### #BUTTON

**Syntax:** `#BU id|number [caption {commands}]`

- **Min. abbreviation (DB helpname):** `#BU`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` (required) — The button number (starting at 1) to be triggered
  - p2 `String` — If zero, the button is turned off, if non-zero it is turned on.  If this parameter is missing, the button is toggled.
  - p3 `Literal` — Other parameters
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Trigger a button

**Semantics**

- **Trigger form:** `#BU id|number` "triggers" (clicks) the button.
  - *number* is the button's position on the button bar. It can be a variable reference but must evaluate to a number.
  - Buttons can also be referenced by their ID name.
  - DB p2: "If zero, the button is turned off, if non-zero it is turned on. If this parameter is missing, the button is toggled." This is DB-only information for toggle buttons.
- **Define form:** `#BU test {Test Button} {look}` creates a button with ID `test`. A *number* of 0 appends a new button after the last one.
- **Full export/import form** (positional):

  `#BUTTON id|number Off-caption On-command On-caption Off-command Value-expression Variable-name Bitmap-filename AutoSize Width Height AutoPos Top Left Off-color On-color Button-Kind Bitmap-margin Classname Options ToolTip ID PanelNum`

  - *Off-caption* is the text when off, or the master caption of a multi-state button. It is expanded, so "use quotes instead of braces if variable or function references are used."
  - *On-command* runs when clicked, or when the state changes to on. For a Menu button it is the menu class name.
  - *On-caption*: toggle button text when on. For multi-state buttons, a string list of per-state captions.
  - *Off-command*: toggle button command when turned off. For multi-state buttons, a string list of per-state commands.
  - *Value-expression* sets the state: 0 = off, 1 = on, or a state number for multi-state buttons. For gauges it is the gauge value.
  - *Variable-name* is a variable that receives the state. Changing the variable changes the button.
  - *Bitmap-filename* is a BMP file or an internal resource bitmap name.
  - *AutoSize*: blank selects AutoSize, and Width/Height are ignored.
  - *Width* and *Height* are in pixels.
  - *AutoPos*: blank selects auto-position, and Top/Left are ignored.
  - *Top* and *Left* are in pixels.
  - *Off-color* is the off color, or the gauge background.
  - *On-color* is the on color, or a string list of state colors.
  - *Button-Kind*:
    - `Separ` for a separator.
    - `Menu` for a menu button.
    - For a gauge, a string list: `Gauge|normal color|low color|GaugeMax expr|GaugeLow expr`.
  - *Bitmap-margin* is the spacing between icon and caption; -1 is the default. Other negative values position the button absolutely: top = -(Margin+2) if the bitmap is on top, left = -(Margin+2) if on the left.
  - *Classname*.
  - *Options*: a string list of `explore`, `inset`, `stack`, `top` (icon above caption), `right` (right-aligned).
  - *ToolTip*.
  - *ID*.
  - *PanelNum*: 1..4, default 1. (Help, v3: a toolbar value of zero makes buttons float over the session window.)
- For multi-state buttons, On-caption, Off-command, and On-color can be string lists.

**Examples:** `#BU 1`, `#BU test {Test Button} {look}`

**Notes:** Lua returns the Button object.

### #C+

**Syntax:** `#C+ [windowname]`

- **Min. abbreviation (DB helpname):** (DB helpname `cplus` is a help-index key, not an abbreviation; type `#C+`)
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `WindowName` — The name of the window to capture to.  If missing, text is captured to the command editor.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Start capturing MUD output to a window.

**Semantics**

- Starts capturing lines received from the MUD and sending them to *windowname*. The window is created if needed.
- Without a name, lines go to the command editor, "assuming capturing is enabled within the editor".
- If the "Capture Commands" preference is on, command-line input is captured too.

**Example:** `#C+ temp`

### #C-

**Syntax:** `#C-`

- **Min. abbreviation (DB helpname):** (DB helpname `cminus` is a help-index key, not an abbreviation; type `#C-`)
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Stop capturing text to a window

**Semantics:** Stops capturing started by `#C+`.

### #CALL

**Syntax:** `#CALL expression`

- **Min. abbreviation (DB helpname):** `#CALL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` (required) — string to evaluate
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute the arguments.  Used to call COM methods instead of using the #COM command. Actually works the same as #NOOP

**Semantics**

- Evaluates the expression and discards the result. Use it to execute COM methods or any function for side effects. "Use instead of #NOOP for executing functions."
- DB: "Actually works the same as #NOOP".

**Examples:** `#CALL %comset(Msg,"Subject","This is a test")`, `#CALL @Msg.Save`, `#CALL @row.Next`

### #CAPTURE

**Syntax:** `#CAP [number windowname]`

- **Min. abbreviation (DB helpname):** `#CAP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — Number of lines to capture.  If -1 then all lines in the buffer are captured.  If omitted, 1 line is assumed (the last line)
  - p2 `WindowName` — The name of the window to send the text to.  If missing, the text is sent to the command editor.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Capture lines and send them to a window or the editor.  If lines count is zero, capture a block (ending with a blank line)

**Semantics**

- Copies the last *number* lines into another window.
  - Missing *number* means the last line.
  - `-1` means all lines.
  - DB: `0` means "capture a block (ending with a blank line)". This is DB only; UNVERIFIED in the help.
- With *windowname*, lines go to that window, which is created if needed. Otherwise they go to the command editor.

**Examples:** `#CAP`, `#TRIGGER {tells you} {#CAP tell;#GAG}`

### #CASE

**Syntax:** `#CA index {command1} [{commandn}]`

- **Min. abbreviation (DB helpname):** `#CA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` (required) — The command number to execute
  - p2 `Command` (required) — The first command
  - p3 `Command` — The second command
- **DB flags:** `preexpand=0 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Executes the command given by the first parameter

**Semantics**

- Evaluates *index* (1-based) and executes the corresponding command block.
- **Wrap-around:** an index greater than the number of commands wraps (5th of 4 means the 1st). This allows `%random`.
- A negative index gives undefined results.
- UNVERIFIED: the result for index 0. The wrap rule suggests 0 maps to the last command.

**Examples**

- `#CASE 2 {first command} {second command} {third command}` sends `second command`.
- `#CASE @joincmd {join} {rescue}`: odd values give `join`, even values give `rescue`.
- `#CASE %random {Hello} {Hi there} {Hiya} {Hi}`

### #CHARACTER

**Syntax:** `#CH`

- **Min. abbreviation (DB helpname):** `#CH`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Sends the name of your current character to the MUD.

**Semantics**

- Sends the current session's character name to the MUD.
- The character name and password are stored in the session database, not in the package.

**Example:** `#TRIG {^Username:} {#CH}`

### #CLASS

**Syntax:** `#CLA [classname state|options]`

- **Min. abbreviation (DB helpname):** `#CLA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `ClassName` — Name of Class to be toggled, or the name of the class to set as the default.  Use  or 0 to set default to the top of the current module.
  - p2 `Expression` — State: 0 = disabled, 1 = enabled.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Set the state of a class.  If only one parameter is given, the named class becomes the default.  If no parameters are given, the classes are listed.

**Semantics**

- `#CLASS name state` enables the class if *state* is true (1) and disables it if false (0). The state applies to
  **the whole subtree**: the class, every folder nested in it, and every setting (trigger, alias, variable, ...) inside
  those folders. Their own switches are written, so `#CLASS a/b 0` disables `a/b`, all of its subfolders and everything
  in them; `#CLASS a/b 1` enables them all again, including settings that were individually switched off.
- Every item's active state depends only on **its own** switch. Neither a folder nor a setting inherits it from a
  parent folder: switching a folder off directly does not silence anything inside it — use `#CLASS name 0` for that.
  This is a deliberate difference from cMUD's inherited class states.
- `#CLASS` with no arguments lists all classes with their status.
- `#CLASS name` sets the **default class**, the class new settings are created in when no class is given. `#CLASS 0` returns to the `<None>` default. DB: "Use or 0 to set default to the top of the current module"; the empty-string form was apparently lost from the DB text.
- `#CLASS name {options}` creates the class with an options string list (import/export form):
  - `enable`: enable the class at startup, "when connecting to the mud".
  - `disable`: disable it at startup.
  - `remove`: help command text says "remove the class at startup"; the Advanced list says "causes inheritted settings in that class to not be loaded".
  - `hidden`: mark the class as hidden.
  - `menu`: a special menu class for submenus.
  - `setdef`: the class becomes the default class for settings created by triggers, aliases, and so on running within it.
- **The class is always created if it does not exist**, in every form. This differs from zMUD, where the enable/disable form did not create it.
- `#CLASS classname` sets the current default class. `#CLASS classname 1` creates and enables the class *without* changing the current class (Help, "#T+ vs #CLASS").
- **Menu class:** menu items inside a Menu class are ignored by the normal right-click menu. A `#MENU` item whose *subclass* equals the menu class name shows them as its submenu.
- **SetDef:** when a trigger (alias, macro, ...) in a SetDef class creates a setting without a class, the new setting goes into the trigger's class instead of the current default class.

**Examples**

- `#CLASS Automapper 1`
- `#CLASS main 0;#CLASS main|a 1` — switch off `main` and its whole subtree, then switch `main|a` and everything in
  it back on; `main|a` (and its triggers, aliases, ...) is active even though `main` is off.
- `#CLASS`
- `#CLASS MyClass`, then `#ALIAS test {this is a test}`, then `#CLASS 0`
- `#CLASS MyMenu {menu}`
- `#TRIGGER {test} {#ALIAS test {hello world}} TestClass` (SetDef illustration)

**Notes:** Lua returns the Class object. For class path syntax in names (`class1/varname`, `./name`, `/name`), see `#VARIABLE` and section 4.

### #CLOSE

**Syntax:** `#CL filenum` or `#CL windowname`

- **Min. abbreviation (DB helpname):** `#CL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileNumber` (required) — File to be closed
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Close a file

**Semantics**

- Closes a file opened with `#FILE`, and shows `Closed <file> on file 1` (VERIFIED in cMUD 3.34).
- Given a window name instead of a file number, it closes that window.
- UNVERIFIED how a numeric window name is disambiguated. The DB kind is `FileNumber`, so a numeric value is a file.

**Examples:** `#CLOSE 1`, `#CLOSE Tell`

### #CLR

**Syntax:** `#CLR`

- **Min. abbreviation (DB helpname):** `#CLR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `WindowName` — Window to clear
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Clear the screen and empty the scrollback buffer (save as Empty command in Window menu)

**Semantics**

- Clears the screen. Help: "The scrollback buffer is unaffected." Use Layout > Empty Scrollback to clear it.
- DB: "Clear the screen and empty the scrollback buffer", with an optional p1 window name to clear.
- The sources conflict on scrollback; follow the help. The DB's optional WindowName argument is also accepted (the `#EXEC ... ":Tells:#ALARM ... {#CLR}"` example clears another window by running there).

### #CMD

**Syntax:** `#CMD command`

- **Min. abbreviation (DB helpname):** `#CMD`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of command to execute
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Execute an internal command

**Semantics**

- Executes a cMUD internal command by fixed name, independent of its menu location. Prefer it over `#MENU` for executing menu actions.
- Valid names (complete list from help):
  - New, NewClass, NewAlias, NewVar, NewPath, NewTrigger, NewMacro, NewButton, NewDir, NewMenu, NewStatus
  - Aliases, Variables, Paths, PackageLibrary, SpellCheck, Thesaurus
  - Open, Reconnect, Disconnect, Close, CloseAll
  - NewLog, AppendLog, Log, CloseLog, SaveBuffer
  - PrintSetup, Print, PrintSelected, PrintBuffer, PrintScreen, PrintScrollback, PrintColor
  - Exit, Cut, Copy, Paste, CopyDDE, SelectAll, Clear, Find
  - Classes, Triggers, Macros, Buttons, Directions, Menus, TabCompletion, StatusBars, Settings
  - PrefGeneral, PrefUserInterface, PrefCommandLine, PrefSpelling, PrefEmulation, PrefLogging, PrefSpamProtection, PrefWordWrap, PrefParsing, PrefScriptParsing, PrefSyntaxEditor, PrefPrettyPrinting
  - PrefColors, PrefColorSchemes, PrefANSI, PrefForeground, PrefBackground, PrefColorSyntax
  - PrefNetwork, PrefReconnection, PrefLookup, PrefProxy, PrefFonts, PrefMemory, PrefSlowWalking, PrefPrompt
  - PrefSounds, PrefGeneralSounds, PrefMSP, PrefMSPSounds, PrefMXP, PrefGeneralMXP, PrefElements, PrefEntities, PrefTags, PrefGSL, PrefSpecial, PrefTickTimer, PrefWindows, PrefWindowOptions, PrefLayout
  - Statistics, Parse, EnableTriggers
  - MakeAlias, RecordAlias, RecordPath, Speedwalk, TriggerWizard, MakeTrigger, DefineMacro, MakeButton, AddTabWord, DefineStatusBar
  - TickTimer, SyncTimer, SendFile, ExecuteScript, SpeedTest, SessionProperties
  - FullScreen, Maximize, LoadLayout, SaveLayout, LockLayout, NextWindow, Split, Refresh, ClearWindow, EmptyScrollback, ResetWindows
  - InstallPlugin, AutoMapper, History, Database, Debugger, Editor, Status
  - Help, HelpSearch, HelpReference, GettingStarted, Tutorials, Reference, ColorPicker
  - CheckVersion, WebHome, WebForum, License, Buy, About, CtrlTab
  - Theme, ThemeNormal, ThemeNone, ThemeFlat, ThemeOffice, ThemeAqua, ThemeLuna
  - Record, Keypad, DeleteSetting, EnableSetting, EditSetting, LoadToolbar, SaveToolbar, Feedback, ShowContainers, ShowCaption, NewSession, SaveSession
- These are GUI actions. A headless interpreter may treat them as host callbacks.

**Examples:** `#CMD aliases` opens the Aliases editor. `#CMD Exit` replaces zMUD's `#MENU {File|Exit}`.

**Notes:** New in cMUD.

### #COLOR

**Syntax:** `#CO [pattern] color`

- **Min. abbreviation (DB helpname):** `#CO`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — Optional pattern to match (creates a trigger)
  - p2 `Color` (required) — Color to change the entire line to.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Change the color of the last line of text or set up a color trigger

**Semantics**

- **Without a pattern:** changes the color of the last line received (in a trigger, the triggering line).
- **With a pattern:** creates a trigger that colors matching text. "#COLOR secretly uses the #CW command", so only the **matched phrase** is colored, not the whole line. `#CO {tells the group} red` is the same as `#TRIGGER {tells the group} {#CW red}`. For a whole-line trigger, write `#TRIGGER {...} {#COLOR red}`.
- **Color values:**
  - A numeric attribute (DOS text-mode attribute values, for example `159` = bold white on blue).
  - Comma-separated names (`bold,red`, `high,red`).
  - Numeric values from `%color`.
  - Names from `%colorname`.
  - `$RRGGBB` hexadecimal RGB.
  - A `#STYLE` name (`#COLOR MyStyle`).

**Examples:** `#CO red`, `#CO bold,red`, `#CO 159`, `#CO {tells the group} red`

### #COM

**Syntax:** `#COM varname methodname [arguments]`

- **Min. abbreviation (DB helpname):** `#COM`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Name of zMUD variable containing the link to the COM object (create with COMCREATE)
  - p2 `String` (required) — Method name
  - p3 `String` — Optional parameters to be sent to the COM object.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute a method of a COM object

**Semantics**

- Calls *methodname* on the COM object stored in variable *varname* (created with `%comcreate`). Extra arguments are passed to the method.
- No `@` before *varname*.
- COM method names are **case sensitive**.
- `#CALL @var.Method` is the alternative syntax.

**Example:** `#COM Msg Save`

**Notes:** Windows COM. A cross-platform implementation will likely stub this.

### #CONDITION

**Syntax:** `#COND [id] {pattern} {commands} [options]`

- **Min. abbreviation (DB helpname):** `#COND`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — Pattern for condition
  - p2 `CommandStore` — Commands executed for condition
  - p3 `String` — Options
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Add a condition to a trigger. If the first argument isn't the ID of a trigger, then the last trigger created is modified. The next argument is the state number.  If missing, a new condition is added to the end.

**Semantics**

- Adds a new state to a multistate trigger. Without *id*, the last trigger created is modified.
- *options* is a string list naming the condition **type** plus `Param=n` when needed. Types (keyword spellings used in help examples):

  | Keyword | Type | Param meaning |
  |---|---|---|
  | `Skip` | skip lines | lines to skip |
  | `Wait` | wait | milliseconds |
  | `LoopPat` | loop pattern | match count |
  | `LoopLines` | loop lines | line count |
  | `LoopExp` | loop expression | max fires |
  | `Dur` | duration | milliseconds |
  | `Within` | within lines | line count |
  | `reparse` | reparse | none |
  | `telnet` | Telnet option trigger | option number, 200 = ATCP |

  - Other types named in "Trigger Types" (Alarm, Command Input, Expression, GSL, MCP, MXP, Manual, Pattern) have no keyword spelling in the help. UNVERIFIED spellings: probably `alarm`, `exp`, `manual`, and so on.
  - Substate-only types: Duration, Loop Lines, Loop Pattern, Manual, ReParse, Skip Lines, Wait, Within Lines.
  - Ordinary trigger options (`nocr`, `prompt`, `case`, ...) presumably also apply per state. UNVERIFIED.
- DB: "If the first argument isn't the ID of a trigger, then the last trigger created is modified. The next argument is the state number. If missing, a new condition is added to the end." This suggests an optional state-number argument (`#COND id n {pattern} ...`) that replaces state *n*. UNVERIFIED; the help syntax has no state number.
- **State semantics** (Help, "Multistate triggers"):
  - Only one state is active at a time.
  - States advance sequentially when the active state fires.
  - After the last state, the trigger wraps to state 0.
  - States are numbered from 0.
  - The trigger ID is shared by all states.
  - Each state has its own options (case, regex, ...).
- **Per-type behaviour:**
  - *Skip*: ignore N lines, then fire on the next line that matches.
  - *Wait*: ignore text for N ms, then match. An empty pattern fires as soon as the time expires. A Wait state does not create a thread.
  - *LoopPat*: fire on the next N matches, then advance.
  - *LoopLines*: fire on any match within the next N lines, then advance after N lines. An empty pattern matches every line.
  - *LoopExp*: the pattern is an expression, tested on each received line and once on activation. It fires once per line while true, up to Param times. If false when a line arrives, it advances without firing.
  - *Dur*: fire for each matching line within N ms. It advances only when a line arrives after the time has expired.
  - *Within*: fire if the pattern arrives within N lines. Otherwise the trigger **resets** to the first state ("it does not advance to the next state").
    - The Trigger Types page says "else the state changes when the specified number of lines has been recieved"; the multistate page says the trigger resets. Treat it as a reset to state 0. UNVERIFIED which is exact.
  - *ReParse*: re-test the same line that matched the previous state. Fire if it matches; advance regardless.
  - *Manual*: set only via `#SET`.

**Examples**

- `#TRIGGER {Zugg} {#CW high,red}` then `#COND {Hello} {#CW high,blue}`
- `#COND {Hello} {#CW high,blue} {Skip|Param=5}`
- `#COND {} {#ADDITEM Inv %line} {LoopLines|Param=5}`
- `#CONDITION {Zugg} {#ADD NumZugg 1} "reparse"`

**Notes:** Lua returns the Trigger object.

### #CONFIGURE

**Syntax:** `#CONFIG filename`

- **Min. abbreviation (DB helpname):** `#CONF`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` (required) — Name of configuration file to load (.zfg assumed)
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Load a configuration file into the automapper

**Semantics**

- Loads an automapper configuration file (`.zfg` assumed).
- Useful for switching between configurations such as Brief and Full.

**Example:** `#CONFIG brief` loads `brief.zfg`.

### #CONNECT

**Syntax:** `#CON`

- **Min. abbreviation (DB helpname):** `#CON`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Reconnect to the current session.  If already connected, the connection is dropped and restablished.

**Semantics**

- Disconnects, then reconnects the current session, the same as File > Reconnect.
- DB: "If already connected, the connection is dropped and restablished."

### #CONTINUE

**Syntax:** `#CONTINUE`

- **Min. abbreviation (DB helpname):** `#CONT`
- **DB params:** none
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Jump to the next iteration of a loop

**Semantics:** Must be used inside a loop. It skips the rest of the current iteration and starts the next one.

**Example:** `#LOOP 10 {#IF (%i = 5) {#CONTINUE};#SHOW %i};#SHOW after` displays 1..4,6..10,after.

**Notes:** New in cMUD.

### #CR

**Syntax:** `#CR`

- **Min. abbreviation (DB helpname):** `#CR`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Send a newline (CR/LF) to the MUD

**Semantics:** Sends a blank line (newline) to the MUD.

### #CW

**Syntax:** `#CW [pattern] color`

- **Min. abbreviation (DB helpname):** `#CW`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — Optional pattern to match (creates a trigger)
  - p2 `Color` (required) — Color to set the matching text to
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Color the word or phrase matched by the last trigger

**Semantics**

- Used after a successful trigger match: colors **the phrase matched** by the trigger, not the whole line.
- With a pattern, it creates a trigger that colors every occurrence.
- Color values are as for `#COLOR`: `%color` numbers, `%colorname` names, `$RRGGBB`, and styles.

**Examples:** `#TRIGGER {Zugg} {#CW red}`, `#CW Zugg red`

### #DBCLOSE

**Syntax:** `#DBCLOSE database-name [NoSave]`

- **Min. abbreviation (DB helpname):** `#DBC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Name of the database to close, or blank to close the current database
  - p2 `Expression` — If non-zero, do not save the database before closing it.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Close a database

**Semantics**

- Closes the database and removes it from memory.
- A non-zero *NoSave* closes without saving first.
- DB: a blank name closes the current database.

**Example:** `#DBCLOSE eq`

**Notes:** Database-module commands apply to cMUD's built-in database module. The module uses 2-character database names: a record reference is `number` + optional 2-char database name, as in `8eq`. See the "Database Names" help page.

### #DBDELETE

**Syntax:** `#DBDELETE database-rec`

- **Min. abbreviation (DB helpname):** `#DBD`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Record number to delete.  Record number has the format #xx where # is the record number, and xx is the first 2 chars of the database name.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Delete a record in the database

**Semantics:** Deletes a record. *database-rec* is the record number with an optional two-character database name appended.

**Examples:** `#DBDEL 20`, `#DBDEL 8eq`

### #DBFIRST

**Syntax:** `#DBFIRST`

- **Min. abbreviation (DB helpname):** `#DBF`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Set current database record to the first in the current view

**Semantics:** Makes the first record of the current view the current record (`%rec`).

**Example:** `#DBFIRST;#WHILE (!%null(%rec)) {#SHOW &Name;#DBNEXT}`

### #DBGET

**Syntax:** `#DBGET database-rec`

- **Min. abbreviation (DB helpname):** `#DBG`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Record number to retrieve.  Record number has the format #xx where # is the record number, and xx is the first 2 chars of the database name.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Set a record in the database as the current record

**Semantics:** Retrieves a record and makes it the current record, available as `%rec`.

**Examples:** `#DBGET 20`, `#DBGET 8eq`

### #DBLOAD

**Syntax:** `#DBLOAD database-name`

- **Min. abbreviation (DB helpname):** `#DBL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of database to load
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Load a database file

**Semantics:** Loads a database and makes it current. A database already in memory is not reloaded.

**Example:** `#DBLOAD eq`

### #DBNEXT

**Syntax:** `#DBNEXT`

- **Min. abbreviation (DB helpname):** `#DBN`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Go to next record in the current view.

**Semantics:** Moves to the next record in the current view. If there is none, `%rec` becomes null.

### #DBOFFLINE

**Syntax:** `#DBOFFLINE`

- **Min. abbreviation (DB helpname):** `#DBOF`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Put the database module into the offline mode for scripting without effecting the user interface

**Semantics:** Puts the database into Offline mode, "so that scripting commands do not effect the user interface".

### #DBONLINE

**Syntax:** `#DBONLINE`

- **Min. abbreviation (DB helpname):** `#DBON`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Put the database into online mode so that changes effect the user interface

**Semantics:** Puts the database into Online mode, so scripting commands affect the user interface.

### #DBPREV

**Syntax:** `#DBPREV`

- **Min. abbreviation (DB helpname):** `#DBPR`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Go to previous record in current database view

**Semantics:** Moves to the previous record. If there is none, `%rec` is null.

### #DBPUT

**Syntax:** `#DBPUT database-rec value-list`

- **Min. abbreviation (DB helpname):** `#DBP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Record number to save as.  If missing, the current database record is used.
  - p2 `String` (required) — Database record value list.  If missing, the current database record is used.
  - p3 `String`
- **DB flags:** `preexpand=2 full=1 repeat=- app=1 pluginid=-1`
- **DB summary:** Save a record into the database

**Semantics**

- Saves data to an *existing* record. The value list can be:
  - a database variable;
  - a series of `field value` pairs;
  - `"Name1=Value1|Name2=Value2|..."`.
- DB: if the record number is missing, the current record is used.

**Examples**

- `#DBPUT 20eq @NewItem`
- `#DBPUT 20eq %dbget(21eq)`
- `#DBPUT 20eq %rec`
- `#DBPUT 20 Name Zugg Class Warrior`
- `#DBPUT 20 {Name=Zugg|Class=Warrior}`

### #DBRESET

**Syntax:** `#DBRESET`

- **Min. abbreviation (DB helpname):** `#DBR`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Reset a previous #find or #query command.

**Semantics:** Resets a previous `#FIND` or `#QUERY`, returning the view to its normal list of records.

### #DBSAVE

**Syntax:** `#DBSAVE [filename]`

- **Min. abbreviation (DB helpname):** `#DBS`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Optional filename to save.  If omitted, filename used to open database is used.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Save current database file

**Semantics**

- Saves the current database to *filename*, which becomes the database's new name.
- Without a filename, all open databases are saved to their existing files.

**Examples:** `#DBSAVE neweq` saves to `neweq.db`; `ne` is now the database name. `#DBSAVE` saves all open databases.

### #DDE

**Syntax:** `#DDE server topic macro`

- **Min. abbreviation (DB helpname):** `#DD`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The name of the DDE server
  - p2 `String` (required) — The DDE topic to send the macro to
  - p3 `String` (required) — The text of the macro to be sent
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Send a DDE macro to a DDE server

**Semantics**

- Sends a DDE macro to an external program. The server name is usually the program name without `.EXE`.
- Related functions: `%dde(server,topic,item)`, `%ddepoke(server,topic,item,value)`, `%ddemacro(server,topic,macro)` (same as `#DDE`), `%ddeopen(server,topic)` (a global connection, after which server and topic may be omitted), and `%ddeclose()`.
- cMUD is itself a DDE server:
  - Server `cmud`, topic `cmud`, item `data`.
  - DDEPoke sets `data` to a string, which is expanded.
  - DDE retrieves the result.
  - DDEMacro executes a command string "as if it were typed".

**Examples:** `#DDE FIREFOX WWW_OpenURL "http://www.zuggsoft.com/cmud"`, `#DDE CMUD CMUD "remove all;drop all"`

**Notes:** Windows-only.

### #DEBUG

**Syntax:** `#DEB [message]`

- **Min. abbreviation (DB helpname):** `#DEB`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — String to send to the debug window.  If this is a simple number, then 0 disabled debugging, 1 enables debugging.
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** If no argument is given, the script debug window is shown.  If an argument is given, then the string is output to the debug window.

**Semantics**

- No argument: displays the Script Debugger window. The example text calls this a toggle.
- `1` enables the debugger; `0` disables it.
- `"-"` adds a separator bar.
- Any other message is written to the debugger window. Messages appear only while the debugger is enabled.

**Examples:** `#DEBUG`, `#DEBUG "This is a test message"`, `#DEBUG "-"`

**Notes**

- New in cMUD (v2.11). Before v2.11, `#DEBUG` was the command now named `#DEBUGFILE`.
- Debugger message classes, shown for context:
  - a) session text
  - b) #debug messages
  - c) thread start
  - d) thread end
  - e) thread resume
  - f) triggers, with `%1..%99`
  - g) output line changes (#CW/#SUB)
  - h) ANSI codes
  - i) raw I/O
  - j) text sent
  - k) variable change
  - l) setting compile

### #DEBUGFILE

**Syntax:** `#DEBUGFILE raw-file readable-file`

- **Min. abbreviation (DB helpname):** `#DEBUGFILE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` — File to dump raw characters from MUD to
  - p2 `FileName` — Trace file name.  Shows both incoming and outgoing data
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Toggle debug output to files

**Semantics**

- Starts logging all incoming and outgoing data.
  - *raw-file* is an exact replica of incoming text including control codes. It can be replayed with `#READ testraw.txt raw`.
  - *readable-file* is a human-readable packet trace, with control codes shown as `<SB>`, `<ESC>`, and so on.
- `#DEBUGFILE` with no arguments stops logging.

**Examples:** `#DEBUGFILE testraw.txt test.txt`, `#DEBUGFILE`

**Notes**

- This was named `#DEBUG` before v2.11.
- The `#READ file raw` replay form is mentioned only here ("only for advanced users and isn't documented further").

### #DEFAULT

**Syntax:** `#DEF special-char-string`

- **Min. abbreviation (DB helpname):** `#DEF`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` — Override special characters with this string.  String is: Com Separ Var Hist Param Move Focus Quote.  Using x keeps default
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Set all special characters to default.  Current values are saved to the stack and can be recalled with the #NODEF command.

**Semantics**

- Pushes the current special characters onto a stack and sets the defaults. Restore them with `#NODEF`.
- An optional quoted 12-character string sets new values, with `x` (or a missing position) meaning the default. Positions, from the cMUD source (`PrefData.SpecialChar`; `%def` returns them in the same order):
  1. Command `#`
  2. Separator `;`
  3. Variable `@`
  4. History `!`
  5. Parameter `%`
  6. Movement `.`
  7. Focus `:`
  8. Quote `~`
  9. Map Direction `>`
  10. Database `&`
  11. Class `/`
  12. Line escape `` ` ``
- The help lists 11 positions without the database character (Class 10, Line 11). The source has the database character at 10; azMUD follows the source.
- The help says the string "must be enclosed in quotes", but its own example uses braces: `#DEF {xx$}`. The DB describes an 8-character order (Com Separ Var Hist Param Move Focus Quote), from zMUD. Accept either delimiter and a short string. UNVERIFIED.

**Examples:** `#DEF`, `#DEF {xx$}` sets the variable char to `$`.

### #DELCLASS

**Syntax:** `#DELC classname`

- **Min. abbreviation (DB helpname):** `#DELC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Name of class to delete
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Delete a class including all settings assigned to the class

**Semantics:** Deletes a class **and all settings in it**, irrecoverably. Compare `#UNCLASS`.

### #DELITEM

**Syntax:** `#DELI listname item`

- **Min. abbreviation (DB helpname):** `#DELI`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` (required) — Name of string list
  - p2 `String` (required) — Item to be deleted from list
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Delete an item from a string list

**Semantics**

- Deletes *item* from the string list. **All occurrences** are removed.
- Use `%delitem` to delete only the first occurrence.
- No `@`.

**Example:** `#DELITEM Friends Zugg`

### #DELKEY

**Syntax:** `#DELK varname key`

- **Min. abbreviation (DB helpname):** `#DELK`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` (required) — Database record to be modified
  - p2 `String` (required) — Key to be deleted
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Delete a key-value pair from a database record.

**Semantics:** Removes *key* from the record variable. No `@`.

**Example:** `#DELKEY db Name`

### #DELNITEM

**Syntax:** `#DELN listname n`

- **Min. abbreviation (DB helpname):** `#DELN`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` (required) — Name of string list
  - p2 `Expression` (required) — Item number to remove
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Delete the numbered item from a string list

**Semantics:** Deletes the *n*th item (1-based) of the string list. No `@`.

**Example:** `#DELNITEM Friends 2`

### #DESCRIBE

**Syntax:** `#DES [vNum zone]`

- **Min. abbreviation (DB helpname):** `#DES`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Room name or number.  Omit to describe the current room.
  - p2 `String` — Name of zone.  Omit for current zone
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Describe a room on the map

**Semantics**

- Displays a room's name, description, exits, and contents.
- Without arguments, it describes the current room.
- *zone* is a zone name or number.
- The DB marks p1 as required ("Omit to describe the current room"); the help makes it optional.

**Example:** `#DESCRIBE 10`

### #DIRECTION

**Syntax:** `#DIR dirchar[revchar] dircommand [mapdir]`

- **Min. abbreviation (DB helpname):** `#DIR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Single character to use in speedwalking paths. To reverse a path, make the second char in this string the reverse character. (like ns)
  - p2 `String` (required) — Commands assigned to the direction (seperate by | chars)
  - p3 `String` — Direction used in the mapper
- **DB flags:** `preexpand=0 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Defines a speedwalk direction. 4th argument is optional Class name.

**Semantics**

- Defines a speedwalk direction.
  - *dirchar* is the single speedwalk character. An optional second character is the reverse direction.
  - *dircommand* is a string list of commands for the direction.
  - *mapdir* is the mapper direction: one of `n, ne, e, se, s, sw, w, nw, u, d, other`.
- DB: an optional 4th argument is the class name.
- Direction settings are required for the automapper.

**Example:** `#DIR ns "n|north" n`

**Notes:** Lua returns the Direction object.

### #DISCONNECT

**Syntax:** `#DI`

- **Min. abbreviation (DB helpname):** `#DI`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Disconnect from the current session

**Semantics:** Disconnects the current session with no confirmation.

### #DOOR

**Syntax:** `#DOOR direction [name]`

- **Min. abbreviation (DB helpname):** `#DOOR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Direction to create door
  - p2 `String` — Name of door
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Create a door in a specified direction on the map

**Semantics:** Creates a door on the map in the given direction, with an optional name.

**Examples:** `#DOOR n gate`, `#TRIGGER {(%w) is closed} {#DOOR %lastdir() %1;#NODIR}`

### #DUMP

**No help article (DB only).**

**Syntax:** UNVERIFIED. The DB lists no parameters.

- **Min. abbreviation (DB helpname):** (none in DB; type the full name `#DUMP`)
- **DB params:** none
- **DB flags:** `preexpand=2 full=1 repeat=- app=0 pluginid=-1`
- **DB summary:** Dump the parameters

**Semantics**

- DB: "Dump the parameters".
- Apparently a debugging command that displays its (pre-expanded, `preexpand=2`) arguments. UNVERIFIED; it is undocumented, and the DB has no minimum abbreviation. It is probably an internal diagnostic and can be implemented as "echo each parsed argument".

### #ECHO

**Syntax:** `#EC string`

- **Min. abbreviation (DB helpname):** `#EC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — String to be echoed
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Echo the string to the current zMUD window, regardless of which window uses the echo command.

**Semantics**

- Echoes the string to the **window the user is currently viewing** (the focused window). This is the difference from `#SAY`, which echoes to the window that issued the command or trigger.
- Buffer level is the same as `#SAY`: triggerable, with display codes only (see 1.8).
- DB `repeat=3`: all arguments are expanded and concatenated. UNVERIFIED: whether they are joined with a space, as in `#SHOW %key "=" %val`.

**Example:** `#TRIGGER {The glow fades} {#ECHO {Sanc out in window %window}}`

**cMUD Compatibility:** in cMUD 3.34 a braced argument that lists a key or item reference (`{X|@t.hp}`) also adds the other items to that member (VERIFIED with #WRITE, #SHOW and assignments). azMUD does so only when `CmudListInPlace` is on or the script is in a package that runs as cMUD (language reference §5.2).

### #ECHOPROMPT

**Syntax:** `#ECHOP string`

- **Min. abbreviation (DB helpname):** `#ECHOP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — String to be echoed
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Same as #echo but does not add a newline to the end of the string.

**Semantics:** The same as `#ECHO`, but no newline is added at the end.

### #EDITOR

**Syntax:** `#ED name [kind]`

- **Min. abbreviation (DB helpname):** `#ED`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` (required) — Name of setting to edit (case insensitive)
  - p2 `String` — Type of setting to edit (alias, trigger, path, variable, macro, etc)
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Display the settings editor in order to edit the named setting

**Semantics**

- Opens the settings editor on the named setting.
- *kind* (alias, trigger, path, variable, macro, ...) resolves name conflicts.

**Example:** `#ALIAS test {hello}` then `#EDIT test`

**Notes:** GUI only.

### #ERASE

**Syntax:** `#ERA filenum`

- **Min. abbreviation (DB helpname):** `#ERA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileNumber` (required) — The file number to be deleted as specified by a previous FILE command.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Erase a file from the current directory on disk.

**Semantics:** Erases (deletes from disk) the file opened as *filenum*.

**Example:** `#FILE 1 old.log` then `#ERA 1`

**Notes:** `#FILE` restricts access to the data directory and forbids EXE, HLP, and MUD files.

### #EVALUATE

**Syntax:** `#EVA expression`

- **Min. abbreviation (DB helpname):** `#EVA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` (required) — Expression to be echoed
  - p2 `Expression`
  - p3 `Expression`
- **DB flags:** `preexpand=0 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Echo the evaluation of the parameters

**Semantics**

- Evaluates the argument as an expression and echoes the result to the output window.
- Contrast `#SHOW`, which only expands and does not evaluate.

**Examples:** `#EVAL 100/4` shows 25. `#VAR a 100;#EVAL @a+1` shows 101.

### #EVENT

**Syntax:** `#EV event_name {commands}`

- **Min. abbreviation (DB helpname):** `#EV`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` — Name of the event
  - p2 `CommandStore` — Commands to execute
  - p3 `ClassName` — Class folder containing event
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=0`
- **DB summary:** Create an event

**Semantics**

- Creates an event handler that fires when cMUD raises the event internally, or when `#RAISEEVENT` raises it.
- Multiple handlers for the same event name may exist, even across packages, and all of them fire.
- DB: an optional 3rd argument is the class folder.
- **Predefined events:**

  | Event | When it fires |
  |---|---|
  | `OnConnect` | connecting to a session. Parameters: WindowName, HostName, ReconnectFlag. |
  | `OnDisconnect` | disconnecting |
  | `OnExit` | closing a session window |
  | `OnLoad` | when a module or window is first loaded (v2.12) |
  | `OnRoomEnter` | entering a room |
  | `OnWalkEnd` | end of a speedwalk |
  | `OnRoomWalk` | speedwalking through a room |
  | `OnRoomCreate` | a new map room is created |
  | `OnTickWarning` | a tick is about to happen |
  | `OnTick` | a tick happens |

- User-defined events use any unique name.
- Arguments passed by `#RAISE` arrive in `%1..%99`, `%-1`, and `%params`. Named arguments (`#EVENT onPrompt($hp,$mana) {...}`) work as with aliases.
- Event names appear case-insensitive in the examples (`onConnect` and `OnConnect` are both used). UNVERIFIED.

**Examples**

- `#EVENT MyEvent {#SHOW MyEvent: %1}` then `#RAISE MyEvent "test"`
- `#EVENT OnKill($target) {kill $target}`

**Notes**

- New in cMUD. This replaces zMUD's `atconnect` and similar special aliases.
- Lua returns the Event object.

### #EXECUTE

**Syntax:** `#EXE {commands}`

- **Min. abbreviation (DB helpname):** `#EXE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The command(s) to be executed.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute a command

**Semantics**

- Expands the argument (variables and functions) and executes the result as a command line or script.
- A `{braced}` argument keeps its inner braces and quotes: `#EXEC {#WRITE 1 {P13 two words}}` writes `P13 two words` (VERIFIED in cMUD 3.34).
- It bypasses the compile cache, so it is slower.
- Security warning: do not `#EXEC` untrusted MUD text. Anchor trigger patterns with `^`.

**Examples:** `#TRIGGER {^Zugg tells you '(*)'} {#EXEC %1}`, `#forall @SomeList {#exec %i}`

### #EXECWIN

**Syntax:** `#EXECWIN windowname {commands}`

- **Min. abbreviation (DB helpname):** `#EXECW`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of window
  - p2 `Command` (required) — Commands to execute
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Execute commands in another window/module

**Semantics**

- Executes the commands in the given window (DB: "window/module").
- Similar to `windowname:command;command`, but it allows a multi-line script and a variable window name.
- It targets a single window only; use `#ALL` for every window.

**Notes:** New in cMUD.

### #EXIT

**Syntax:** `#EXIT`

- **Min. abbreviation (DB helpname):** `#EXIT`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Exits the current script.  Same as #ABORT 1.  Use #EXIT for new scripts instead of #ABORT.

**Semantics**

- Exits the current script and returns to the calling script.
- To also exit the callers, use `#ABORT all`.
- DB: "Same as #ABORT 1". The help distinguishes the two: `#EXIT` is one script level, `#ABORT all` is everything.

**Examples**

- `#LOOP 10 {#IF (%i = 5) {#EXIT};#SHOW %i};#SHOW after` shows 1..4. The whole command line is the script, so `after` is not shown.
- `#ALIAS example {#LOOP 10 {#IF (%i = 5) {#EXIT};#SHOW %i}}` then `example;#SHOW after` shows 1..4,after.

**Notes:** New in cMUD.

### #EXPAND

**No help article (DB only).**

**Syntax:** UNVERIFIED. By the DB: `#EXPAND string [string...]`

- **Min. abbreviation (DB helpname):** (none in DB; type the full name `#EXPAND`)
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — String to be expanded
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=0 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Echo the expansion of the parameters

**Semantics**

- DB: "Echo the expansion of the parameters". p1 is described as "String to be expanded".
- Presumably it displays each argument after variable/function expansion without evaluation, like `#SHOW`, but as a diagnostic. UNVERIFIED.
- The DB has no minimum abbreviation.

### #FILE

**Syntax:** `#FI [filenum filename]`

- **Min. abbreviation (DB helpname):** `#FI`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileNumber` — The file ID number to be opened.  Files 1-5 are text files, 6-10 are string record files.
  - p2 `FileName` (required) — The name of the file on disk
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Open a file in the current directory for reading or writing

**Semantics**

- Opens a file for reading and writing, and shows `Opened <file> as file 1` (VERIFIED in cMUD 3.34; `%line` then reads that line). There are 10 file slots:
  - **1-5** are text files, read sequentially or appended to.
  - **6-10** are "string record files", read and written randomly by record number.
- Opening an already-open slot closes the previous file.
- The filename is restricted to the data directory (usually under My Documents) and cannot be an EXE, HLP, or MUD file.
- With no arguments, the names of all open files are displayed.
- `%ioresult` reports the result of the last I/O command (0 = success).

**Example:** `#FILE 1 test.txt`

### #FIND

**Syntax:** `#FIN string [view column SupressOutput]` or `#FIN`

- **Min. abbreviation (DB helpname):** `#FIN`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — String to search database for.  By default, the first column of the current view is searched for records containing this substring
  - p2 `String` — Name of view|database to search.  If missing or null, current view and database is used.
  - p3 `String` — Name of column to search.  Default is first column.  Can also be a number representing the column to search
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Find the current location on the map, or a record in the database.  Use without any arguments to find location on the map. Set 4th parameter to non-zero to prevent display of results

**Semantics**

- **Database form:**
  - Searches the current view for records whose first column *contains* the string.
  - If the first column is a Number field, the string must be a number and must match exactly.
  - *view* is a string list `View|Database`.
  - *column* is a column name or a 1-based number.
  - A non-zero *SupressOutput* suppresses display.
- **Mapper form (no arguments):** issues the MUD Look command, compares the room description with the map, and sets the map location to the matching room.

**Examples:** `#FIND blue Potions`, `#FIND`

### #FIRE

**Syntax:** `#FIRE text`

- **Min. abbreviation (DB helpname):** `#FIRE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — String to send to triggers
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Causes triggers to fire that match the provided text, without displaying the text to the window.

**Semantics**

- Sends *text* through the trigger system as if it had been received from the server. The text is **not displayed**.
- Triggers that modify display (`#COLOR`, `#SUB`, `#CW`, ...) act on the **current text on the screen**, not on the fired text.

**Example:** `#TRIGGER {Hp: (%d)} {#VAR hitpoints %1}` then `#FIRE "Hp: 100"`

**Notes:** Not in the zMUD 7 command list. It is a cMUD addition (pluginid 0).

### #FORALL

**Syntax:** `#FO stringlist {commands}`

- **Min. abbreviation (DB helpname):** `#FO`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The list of items to loop through.  Items are seperated by |.  Each item is assigned to %i in turn.
  - p2 `Command` (required) — The command to execute.  The current element of the list is stored in %i.
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Loop through the elements of a list and execute the command for each element.

**Semantics**

- Loops through the `|`-separated items of the list. Each item is assigned to `%i`, and the commands are executed.
- Nested loops: `%i` is the **outermost** loop's value and `%j` the next one in. `#FORALL {a|b} {#LOOP 2 {#SHOW %i %j}}` shows `a 1`, `a 2`, `b 1`, `b 2` (VERIFIED in cMUD 3.34).
- In cMUD the command body must start with a command. `{%i}` alone does not send the item (see 1.3); use `{#exec %i}`.

**Example:** `list="sword|ring|shield"` then `#FORALL @list {repair %i}`

### #FREEZE

**Syntax:** `#FR [value]`

- **Min. abbreviation (DB helpname):** `#FR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — If zero, the screen is unfrozen, if non-zero the screen is frozen.  If omitted, the frozen status is toggled.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Freeze the screen.

**Semantics**

- Splits the output screen to show scrollback. Text is still received and triggers still run, but the screen does not scroll.
- `0` unsplits, non-zero splits, and no argument toggles.
- The same as Ctrl-Z, Window > Freeze, or Scroll Lock.

**Examples:** `#FR 1`, `#FR`

### #FTP

**Syntax:** `#FTP [command arguments]`

- **Min. abbreviation (DB helpname):** `#FTP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — FTP command.  See help file.
  - p2 `String` — Argument 1
  - p3 `String` — Argument 2
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Perform file transfers using FTP

**Semantics**

- The help says: **"Not currently implemented in CMUD."** It documents the zMUD behaviour. v3 notes say CMUDPro/TeSSH have an FTP/SFTP module, but not via this command.
- The documented sub-commands:
  - `open hostname[:port] [username] [password]`: port 21 by default. Credentials are remembered in zFTP.INI; the fallback is anonymous.
  - `close`
  - `dir` or `list`
  - `cwd`
  - `ascii` (default) and `binary`
  - `get filename [localname]`
  - `put filename`
  - `getedit filename` loads the file into the editor, with an FTP upload button.
- With no arguments it opens a GUI.

**Notes:** An implementer may treat this as a no-op or an error.

### #FUNCTION

**Syntax:** `#FU name {script} [classname]`

- **Min. abbreviation (DB helpname):** `#FU`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` — Name of function
  - p2 `CommandStore` — Commands to be executed
  - p3 `ClassName` — The class name that this alias belongs to.
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Store a function definition

**Semantics**

- Creates a user-defined **script function**. It is called as `@name(args)`.
- The script must use `#RETURN` (set the value and exit) or `#RESULT` (set the value and continue) to produce a value.
- Arguments are available as `%1..%99`, `%param(n)`, and `%numparam`, or as named parameters: `#FUNCTION MySum($a,$b) {...}`.

**Examples**

- `#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}`: `@MySum(1,3)` gives 4.
- `#FUNCTION MySum {$val=0;#LOOP %numparam {$val = $val + %param(%i)};#RETURN $val}`

**Notes:** **zMUD compatibility / changed in cMUD 2.0:** in zMUD (and cMUD before 2.0), `#FUNCTION` created an *inline expression* function. That command is now `#VARFUNC`, and imported zMUD `#FUNC` definitions must become `#VARFUNC`.

### #GAG

**Syntax:** `#GA [pattern|number]`

- **Min. abbreviation (DB helpname):** `#GA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — Optional number of lines to gag.  If present, do *not* include the pattern argument.
  - p2 `Pattern` — The pattern to text.  If omitted, the last line received from the MUD is deleted.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Delete lines from the MUD that match a pattern. If the argument is not a pattern, it is the number of lines to Gag (if minus, gag previous lines)

**Semantics**

- No argument: deletes the last line received (in a trigger, the triggering line).
- With a *pattern*: creates a trigger that gags matching lines, equivalent to `#TRIGGER pattern {#GAG}`.
- With a *number*: the number of lines to gag. Positive numbers gag the current line plus following lines (`#GAG 2` gags the line and the next line). Negative numbers gag that many lines *before* the current trigger line.
- The DB orders the params as (Expression number, Pattern): "If the argument is not a pattern, it is the number of lines to Gag". UNVERIFIED how numeric-looking patterns are distinguished; the likely rule is that an argument that evaluates to a number is a count.
- In an `#ONINPUT` trigger, `#GAG` only prevents the command from being **echoed**. It still sends; use `#NOINPUT` to stop sending. This differs from zMUD.

**Examples:** `#GA`, `#GA Zugg`, `#TRIGGER {chat} {#GAG 2}`, `#TRIGGER {chat} {#GAG -1}`

### #GAGBLOCK

**Syntax:** `#GAGB`

- **Min. abbreviation (DB helpname):** `#GAGB`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Gag text from MUD until a blank line is reached.

**Semantics:** Gags the following text from the MUD until a blank line is received. `#GAGOFF` cancels mid-block.

### #GAGLOG

**Syntax:** `#GAGLOG`

- **Min. abbreviation (DB helpname):** `#GAGLOG`
- **DB params:** none
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Prevents triggered line from being written to the log file.

**Semantics:** Prevents the triggered line from being written to the log file. It is still displayed.

**Example:** `#TRIGGER {^Status} {#GAGLOG}`

**Notes:** cMUD addition.

### #GAGOFF

**Syntax:** `#GAGOFF [value]`

- **Min. abbreviation (DB helpname):** `#GAGOFF`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — If present and non-zero, forces Gag counter to zero
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Turn off the Gagging of lines from the MUD (decrements Gag counter, when zero, gagging is stopped)

**Semantics**

- Decrements the gag counter that `#GAGON` increments. At zero, gagging stops.
- Any parameter (DB: "present and non-zero") forces the counter to zero.

### #GAGON

**Syntax:** `#GAGON`

- **Min. abbreviation (DB helpname):** `#GAGON`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Turn on gagging of all text from MUD (Increments the Gag counter)

**Semantics**

- Increments the gag counter and turns on gag mode: no text is displayed.
- Text is still received and triggers still run.

### #GAGSPACE

**Syntax:** `#GAGSPACE [value]`

- **Min. abbreviation (DB helpname):** `#GAGS`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — If present and equal to zero, then do not delete the current line (just remove following blank lines)
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Gag the current line, plus any following blank lines

**Semantics**

- Gags the current line plus any following blank lines from the server.
- If *value* is present and equal to 0, the current line is kept and only the following blank lines are removed.

**Notes:** New in cMUD.

### #GAUGE

**Syntax:** `#GAUGE id caption [value maxvalue lowvalue class normcolor lowcolor backcolor]`

- **Min. abbreviation (DB helpname):** `#GAU`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — The ID/name of the gauge
  - p2 `String` (required) — The caption displayed on the gauge
  - p3 `Literal` — Expression for the value of the gauge.  See More help for other parameters
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Creates a graphical gauge button

**Semantics**

- Creates or modifies a gauge, which is a special button.
  - *id* is the gauge's short name (not displayed).
  - *caption* is the text in the middle. It may be blank.
  - *value* is the tracked expression (for example `@hp`).
  - *maxvalue* is the maximum expression.
  - *lowvalue* is an expression. When value < lowvalue, *lowcolor* is used; otherwise *normcolor*.
  - *class*.
  - *backcolor* is the background color, default silver.
- Color names are as in `%color`.
- Re-running with an existing id modifies that gauge. `#GAUGE hp ""` clears the caption.

**Examples:** `#GAUGE hp "hp" @hp @maxhp (@maxhp/10) "" "blue" "red"`, `#GAUGE hp ""`

**Notes**

- The DB kinds for p2 and p3 are `String` and `Literal`. The value expressions are stored and re-evaluated, not evaluated once.
- Lua returns the Button object.

### #H+

**Syntax:** `#H+`

- **Min. abbreviation (DB helpname):** (DB helpname `hplus` is a help-index key, not an abbreviation; type `#H+`)
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** retrieve the next command from the history buffer.

**Semantics**

- Retrieves the *next* command from the command history.
- It only works after `#H-`. Normally it is bound to Down-arrow.

### #H-

**Syntax:** `#H-`

- **Min. abbreviation (DB helpname):** (DB helpname `hminus` is a help-index key, not an abbreviation; type `#H-`)
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Retrieve the previous command from the history buffer

**Semantics:** Retrieves the *previous* command from history into the command line. Normally it is bound to Up-arrow.

### #HELP

**Syntax:** `#HE [command]`

- **Min. abbreviation (DB helpname):** `#HE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` — Command name you want help on.  If missing, the help contents are shown.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Get help on a zMUD command

**Semantics:** Shows the help contents, or help on a command.

**Example:** `#HELP alias`

### #HIGHLIGHT

**Syntax:** `#HI [pattern]`

- **Min. abbreviation (DB helpname):** `#HI`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — The pattern to be tested for highlighting.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Highlight the last line of text (toggles the ANSI highlight/bold attribute)

**Semantics**

- No pattern: makes the last line received bold (brighter).
- With a pattern: creates a trigger, the same as `#TRIGGER pattern {#HIGHLIGHT}`.
- DB: "toggles the ANSI highlight/bold attribute".

**Examples:** `#HI`, `#HI Zugg`

**Notes:** `#HI` is also the abbreviation shown in `#HISTORY`'s example ("`#HI` displays the last 20 commands"), which is a help error. By the DB, `hi` resolves to `#HIGHLIGHT`, and `#HIS` is the minimum for `#HISTORY`.

### #HISTLOAD

**Syntax:** `#HISTLOAD filename [append]`

- **Min. abbreviation (DB helpname):** `#HISTL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` (required) — Name of file to load
  - p2 `Expression` — If present and non-zero, append file to current history
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Load command history from file

**Semantics**

- Loads the command history from a file.
- A non-zero *append* appends to the current history; otherwise the history is overwritten.

**Example:** `#HISTLOAD myhistory.txt 1`

**Notes:** New in v3.

### #HISTORY

**Syntax:** `#HIS [ShowDialog]`

- **Min. abbreviation (DB helpname):** `#HIS`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — If present, display the History dialog box instead of just dumping the history to the screen.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Displays the commands stored in the command history.

**Semantics**

- Displays the last 20 commands with their line numbers. The count is set by the "Number of commands to save in history" preference, default 20.
- Recall uses the history character:
  - `!!` is the last command.
  - `!n` is command number n.
  - `!pattern` is the last command beginning with that text.
  - `!k<TAB>` copies the match into the command line for editing.
- If *ShowDialog* is given, the interactive history dialog opens instead.

**Examples:** `!!`, `!3`, `!k`

### #HISTSAVE

**Syntax:** `#HISTSAVE filename`

- **Min. abbreviation (DB helpname):** `#HISTS`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` (required) — Name of file to save history.  File is relative to current session folder.
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Save command history to file

**Semantics:** Saves the command history to a file. DB: the path is relative to the session folder.

**Notes:** New in v3.

### #HOST

**Syntax:** `#HO`

- **Min. abbreviation (DB helpname):** `#HO`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Send the name of the current MUD host

**Semantics:** Sends the current MUD host name to the MUD.

### #IF

**Syntax:** `#IF (expression) {true-command} [{false-command}]`

- **Min. abbreviation (DB helpname):** `#I`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Boolean` (required) — The expression to be tested
  - p2 `Command` (required) — Command(s) to be executed if expression is true (non zero)
  - p3 `Command` — Command(s) to be executed if expression is false
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** If an expression is true, execute the specified command, if false, execute the next specified command.

**Semantics**

- Evaluates the expression. If true (non-zero), the true-command runs; otherwise the optional false-command runs.
- Expressions may contain variables, operators, and functions. In a condition (also #WHILE and #UNTIL) a single `&` or `|` is AND or OR as in zMUD (`#IF (1 & 0)` is false) (VERIFIED in cMUD 3.34). cMUD 3.34 tests only the low 32 bits of a whole number (`#IF (4294967296)` is false there); azMUD tests the whole 64-bit value on purpose. A condition that starts with `.` does not compile (`#IF (.5)`), so the line does not run.
- With `=~`/`LIKE`, captured sub-patterns are available through `%pat(n)`.
- Minimum abbreviation `#I`.
- Logical operators are short-circuit ("Expression optimization").
- zMUD's `|` and `&` as OR and AND are not supported; use `||`/`OR` and `&&`/`AND`.
- UNVERIFIED: an else-if chain is written by nesting `#IF` or with `#SWITCH`. The help shows no `elseif` keyword.

**Examples**

- `#IF (@autosplit) {split @gold}`
- `#IF (@gold < 100000) {emote is poor} {emote is RICH!}`
- `#IF (@line =~ "You receive (%d) coins") {split %pat(1)}`

**cMUD Compatibility:** cMUD 3.34 tests only the low 32 bits of a whole-number condition (4294967296 is false; VERIFIED). azMUD tests all 64 bits unless `CmudTruth32` is on or the script is in a package that runs as cMUD (language reference §5.1).

### #IGNORE

**Syntax:** `#IG [value]`

- **Min. abbreviation (DB helpname):** `#IG`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — If missing, toggle flag.  If 1, turn on ignore, if 0, turn off ignore.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Toggle the processing of triggers.

**Semantics**

- Toggles execution of all trigger actions in the session.
- With *value*: true disables triggers, false enables them.
- "Undesirable effects will occur if this command is used within a trigger."

**Examples:** `#IG`, `#IG 1`

### #IMAGE

**Syntax:** `#IM [filename]`

- **Min. abbreviation (DB helpname):** `#IM`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` — The name of the graphics file to display.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Display a graphical image in a popup window.  Supports BMP, GIF, and JPG formats. If the filename is omitted, the popup image window is closed.

**Semantics**

- Displays a BMP, GIF, or JPG image in a popup window.
- With no filename, the popup closes.

**Examples:** `#IM image.gif`, `#IM`

### #SHOWPIC

> azMUD extension (not in cMUD's command table).

**Syntax:** `#SHOWPIC [filename]`

- **Min. abbreviation:** `#SHOWPIC`
- **Params:** p1 `String` (optional) — the image file; a name in the session's `images/` folder (as with MXP `<IMAGE>`), a path in the data directory, or an http(s) URL. Omit it to close the picture window.
- **DB summary:** Show an image in its own floating window.

**Semantics**

- Loads the image file (BMP, GIF, JPG, PNG, ...) and shows it in a separate, borderless floating window. Name resolution is the same as MXP `<IMAGE>` (`SessionImages.Resolve`): an absolute path or http(s) URL, or a file under the session's `images/` folder (optionally its `T` subfolder) or the session folder; a plain name falling back to zScript's data directory for compatibility. `DownloadImage` governs URL downloads.
- With no argument, closes the picture window (if one is open).
- The window is sized to the image, can be dragged with the mouse from anywhere on it, and closes on a double-click or Escape.
- Only one picture window exists at a time: each `#SHOWPIC` reuses it, swapping in the new image and resizing the window to that image (the previous bitmap is released). Every call also brings the window to the front.
- The window's last position is remembered (also across restarts), so it reopens where it was last dragged. Showing or updating it does not take the keyboard focus from the input line.
- **Mouse wheel:** scrolling over the window cycles through the newest 10 image files **whose name (without the extension) ends in `_4`** in that picture's directory, e.g. `1796092866859753_4.jpg` (oldest to newest, wrapping around). Single captcha tiles (`_1`..`_3`) and other images are skipped. Scroll down for the next, up for the previous. If the current picture is such a file and older than those 10, it is used as the 10th entry, so cycling starts from the image on screen; a current file without the `_4` suffix is not added. Each switch resizes the window to the new image and does not steal the input focus. URL images have no local directory and cannot be cycled. Only common image extensions (png, jpg, jpeg, gif, bmp, webp) are included.
- **Ctrl+wheel** (Meta on macOS) zooms the picture instead of cycling it: scroll up enlarges, down shrinks (10%–1000%), and the window grows/shrinks with the image. The zoom returns to 1:1 whenever the picture changes (wheel cycle or a new `#SHOWPIC`).
- Unlike `#IMAGE` (which is a pane over the output), this is an independent window.

**Examples:** `#SHOWPIC map.png`, `#SHOWPIC` (close)

### #INSERTPIC

> azMUD extension (not in cMUD's command table).

**Syntax:** `#INSERTPIC source`

- **Min. abbreviation:** `#INSERTPIC`
- **Params:** p1 `String` (required) — a network URL (`http://` / `https://`) or a local image file.
- **DB summary:** Insert a picture inline in the main output at the current position.

**Semantics**

- Inserts the picture **into the output line at the current cursor position**, not in a floating window (`#SHOWPIC`) or the image pane (`#IMAGE`). Like a MUD-sent MXP `<IMAGE>`, the placeholder stays where the tag was even as later text arrives.
- A **network URL** is handed to `#MXP` as `<IMAGE url="...">`. The client's inline-image loader downloads it in the background and draws it — the same rendering, cache and size limits as a MUD-sent `<IMAGE>`. Remote downloads require `DownloadImage` to be on; when it is off the URL has no local file and nothing is drawn.
- A **local file** is resolved like `#SHOWPIC`: an absolute path, or a name under the session's `images/` folder (or its `T` subfolder) or the session folder, falling back to zScript's data directory. It is injected as `<IMAGE fname="...">` with its full path and shown straight from disk (no download). A local file must stay inside the data directory; names that escape it are rejected.
- Nothing is shown while the image is still loading; its place stays blank until it is ready. A failed image also stays blank.
- An image **taller than 200 pixels is scaled down to a height of 200**, keeping its aspect ratio (width shrinks by the same factor). Images 200 px high or shorter are shown at their natural size. This cap applies only to `#INSERTPIC`; MUD-sent `<IMAGE>` tags and `#PKU_FULLME` keep their own size.
- With `MXPDebug` on, the injected tag itself is displayed, as with any `#MXP` tag. Without a UI (e.g. a script host with no client) the command raises an `azMUD.Ui` event whose first argument is `InsertPicture` and whose second is the source.

**Examples:** `#INSERTPIC https://fullme.pkuxkx.net/b2evo_captcha_tmpABC.jpg`, `#INSERTPIC map.png`

### #PKU_FULLME

> azMUD extension (not in cMUD's command table).

**Syntax:** `#PKU_FULLME filename`

- **Min. abbreviation:** `#PKU_FULLME`
- **Params:** p1 `String` (required) — the numeric `filename` from a PKUXKX (北侠) `fullme` URL, e.g. `1796092866859753` from `http://fullme.pkuxkx.net/robot.php?filename=1796092866859753`.
- **DB summary:** Download and join the PKUXKX fullme verification pictures.

**Semantics**

- Requests `http://fullme.pkuxkx.net/robot.php?filename=<filename>`, reads the small returned page and extracts the captcha id between `/b2evo_captcha_tmp` and `.jpg`. The page URL itself is HTML, not a picture: the id is needed to build the real `.jpg` URL.
- The first picture is handed to `#MXP` as `<IMAGE url="http://fullme.pkuxkx.net/b2evo_captcha_tmp<id>.jpg">`. The placeholder is inserted at the current output position at once, and the app's MXP image loader downloads the picture in the background — the same rendering and download path as a MUD-sent `<IMAGE>`, so later text is appended after it. No local copy is written for this picture.
- The other 3 pictures use the original flow: each page request yields a fresh id; they are saved as `<filename>_1.jpg` .. `_3.jpg`, padded with blank tiles when missing, joined side by side or stacked (whichever fits the overall shape) with a 5-pixel black gap, and saved as `<filename>_4.png` in the session's `images/` folder.
- The joined picture is **not** opened automatically — use `#SHOWPIC <filename>_4.png` (or the full saved path printed in the status line) when you want to see it. The first picture above is still inserted inline at the current output position.
- The completion/error messages are emitted through `#SAY`, so triggers and `#GAG` can match them (e.g. `#GA {fullme *: saved *}`).
- `DownloadImage` off: MXP is not allowed to fetch remote URLs, so the first picture is downloaded locally as `<filename>_0.jpg` and shown through `<IMAGE fname="...">` instead. With `MXPDebug` on, the injected tag itself is also displayed, as with any other MXP tag.
- Command names may contain underscores, so `#PKU_FULLME` can be typed and abbreviated like other commands.

**Example:** `#PKU_FULLME 1796092866859753` then `#SHOWPIC 1796092866859753_4.png` if you want the joined image in the floating window.

### #INPUT

**Syntax:** `#IN string [highlight]`

- **Min. abbreviation (DB helpname):** `#IN`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Text to be put into the command buffer.
  - p2 `Expression` — If present and non-zero, cause text in command buffer to be highlighted
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Put the specified text into the command buffer

**Semantics**

- Replaces the command-line contents with the (expanded) string.
- A non-zero second argument highlights the text.

**Example:** `#IN {get @item}`

### #KEY

**Syntax:** `#KE key {commands} [class options]`

- **Min. abbreviation (DB helpname):** `#KE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — The name of the key to be defined.
  - p2 `CommandStore` (required) — The command(s) to be executed when the key is pressed.
  - p3 `ClassName` — The class name that this key belongs to.
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Define a macro key

**Semantics**

- Assigns commands to a macro key. *key* is the full key name: `F1`, `CTRL-A`, `ALT-F2`.
- Alternative syntax: `<key>=command`, for example `<ALT-D>={drink water}`.
- A blank or omitted class means the default class.
- *options* is a string list:
  - `append` appends the command to the command line.
  - `nosend` does not send to the MUD.
  - `chain` enables daisy-chaining: if the command line ends with a space, the macro text is appended and the whole line is sent; otherwise the macro is sent normally.
- Normally the command is sent and the command line is untouched.

**Examples:** `#KEY F1 {eat bread} {} {append|nosend}`, `<ALT-D>={drink water}`

**Notes:** Lua returns the Macro object.

### #KILLALL

**Syntax:** `#KILLALL [all]`

- **Min. abbreviation (DB helpname):** `#KI`
- **DB params:** none
- **DB flags:** `preexpand=2 full=1 repeat=- app=0 pluginid=-1`
- **DB summary:** Deletes all aliases, macros, triggers, and tab-completion words

**Semantics**

- Erases all classes, macro keys, aliases, variables, triggers, buttons, menus, and tab words in the **current module or window**.
- With the string `all`, all settings in all packages are removed from memory.

**Example:** `#KILLALL`

### #LAUNCH

**Syntax:** `#LAUNCH commandline`

- **Min. abbreviation (DB helpname):** `#LAUNCH`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of program to execute
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Launch an external program

**Semantics:** Launches an external application. The argument is the executable name plus its arguments.

**Examples:** `#LAUNCH notepad.exe`, `#LAUNCH "notepad.exe test.txt"`

### #LMAP

**Syntax:** `#LM path {commands}`

- **Min. abbreviation (DB helpname):** `#LM`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — path to loop through
  - p2 `Command` (required) — Command(s) to be executed for each room along the path
- **DB flags:** `preexpand=0 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Loop through a speedwalk string and set %i to the room number of each room along the path

**Semantics**

- Walks the speedwalk *path* on the map, from the current map location, without moving. For each room along the path, `%i` is set to the room number and the commands run.
- **The current room is included.**

**Example:** `#LMAP "3sn" {#SHOW %roomname(%i)}`

### #LOAD

**Syntax:** `#LOA filename`

- **Min. abbreviation (DB helpname):** `#LOA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` (required) — The name of the package (or full filename) to be loaded.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Load a package into the current session.  To read a script file, see the READ command.

**Semantics**

- Loads a package file into the current session.
- To execute a script file, use `#READ`.

**Example:** `#LOAD combat.pkg`

### #LOCAL

**Syntax:** `#LOCAL $name [$name...]`

- **Min. abbreviation (DB helpname):** `#LOCAL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — name of variable (including the $)
  - p2 `Name` — name of variable (including the $)
  - p3 `Name` — name of variable (including the $)
- **DB flags:** `preexpand=0 full=1 repeat=0 app=0 pluginid=0`
- **DB summary:** Declare local variables

**Semantics**

- Declares local variables at the current script level. Each name must start with `$`.
- Declare and initialize with `$localvariable=value`.
- Scope: the `{}` block where the variable is defined, plus nested blocks. It disappears when the script ends.
- On the command line, locals persist only within one line (`;`-separated).
- Referencing an undefined local is a compile error.

**Example:** `#LOCAL $temp1 $temp2`

**Notes:** New in cMUD.

### #LOCATION

**Syntax:** `#LOC [name roomkey color]`

- **Min. abbreviation (DB helpname):** `#LOC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Name of location.  If omitted, list known locations
  - p2 `Expression` — Room number to set location to.  If this value is not a number, then this argument is skipped and this argument is used as the marker color.
  - p3 `String` — Color of location marker
- **DB flags:** `preexpand=2 full=0 repeat=3 app=1 pluginid=0`
- **DB summary:** Select a location to be used for map commands and functions

**Semantics**

- Creates or displays map **location markers** (v3 mapper).
  - No arguments: lists known locations.
  - `#LOC name`: sets the named marker to the current map room.
  - `#LOC name roomkey`: sets the named marker to that room.
  - *color* sets the marker color.
  - DB: if the 2nd argument is not a number, it is taken as the color.
- It also sets the **current location** used by the `%roomXXX` functions.
- `#LOC 123` (numeric only) sets the current location marker to room 123.
- Location markers are saved with the session.
- A location can be used wherever a room key is expected with the syntax `:locname`, as in `#WALK :Party`.

**Examples**

- `#LOC Dog 123 red`
- `#LOC`
- `#LOC 123`
- `#LOC Dog 456`
- `#LOC Dog` then `#SHOW %roomname()`

**Notes:** New in v3.

### #LOG

**Syntax:** `#LO [filename new]`

- **Min. abbreviation (DB helpname):** `#LO`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` — The name of a file to begin logging to.  If missing, the log status is toggled.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Start a log file or toggle the logging status

**Semantics**

- With a filename, opens a log file. An existing file is appended to unless the second argument is `new`, which creates a new file.
- Without arguments, toggles logging.

**Examples:** `#LO test.txt`, `#LO`

### #LOOK

**Syntax:** `#LOOK`

- **Min. abbreviation (DB helpname):** `#LOOK`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Look Command to send MUD
- **DB flags:** `preexpand=2 full=1 repeat=- app=1 pluginid=-1`
- **DB summary:** Re-reads the description of the current room for the mapper

**Semantics**

- Sends the MUD Look command and loads the displayed name, description, and exits into the current mapper room.
- DB: an optional p1 is the "Look Command to send MUD".

### #LOOP

**Syntax:** `#LOO range {commands}`

- **Min. abbreviation (DB helpname):** `#LOO`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Range` (required) — The minimum and maximum extent of the loop, separated by a comma.  If only one number is given, the loop extends from one to that number
  - p2 `Command` (required) — Command(s) to be executed
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute a command a specified number of times.  The loop index can be accessed with the %i function

**Semantics**

- Executes the commands for each value in *range*.
  - A range is `min,max`. A single value N means `1,N`.
  - The loop variable is `%i`. Use `%{i}` when text follows, because `%i.corpse` would be parsed as a database field reference.
- **Reverse loops:** if start > end, the loop counts down (`5,1` gives 5 4 3 2 1).
- A single negative value counts from -1 down: `#LOOP -3` gives -1 -2 -3.
- The range may contain variables (`#LOO @num {...}`).
- `%repeatnum` is the same as `%i`.
- Nested loops: `%i` is the **outermost** loop's counter and `%j` the next one in. `#LOOP 2 {#LOOP 3 {#SHOW %i %j}}` shows i=1 with j=1,2,3, then i=2 with j=1,2,3 (VERIFIED in cMUD 3.34).

**Examples**

- `#LOO 3 {north}`
- `#LOO 1,4 {get coins %{i}.corpse}`
- `#LOO @num {eat bread}`
- `#LOOP 5,1 {#SHOW %i}`
- `#LOOP -3 {#SHOW %i}`

### #LOOPDB

**Syntax:** `#LOOPDB dbrec {commands}`

- **Min. abbreviation (DB helpname):** `#LOOPDB`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Database record to loop through
  - p2 `Command` (required) — Command(s) to execute
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Loop over the key-value pairs in a database record.  For each iteration of the loop, %key contains the key string, and %val contains the value string

**Semantics:** Loops over each key/value pair of a record variable. `%key` holds the key and `%val` holds the value.

**Example:** `#LOOPDB @db {#SHOW %key "=" %val}` shows `Name = Zugg`, then `Race = Dwarf`.

**Notes:** The help example uses `@db`, so pass the value, not the name.

### #LOOPVIEW

**Syntax:** `#LOOPVIEW [view] {Commands}`

- **Min. abbreviation (DB helpname):** `#LOOPV`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — View to loop through.  Omit to use the current view.
  - p2 `Command` — Command(s) to execute
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Loop through all records in the current database view.  Current record in %rec To specify a different view or database, put the View|Database you want as the first argument, and the commands as the second

**Semantics**

- Loops through the records of the current database view (or `View|Database`), executing the commands for each.
- DB: the current record is in `%rec`.

**Examples:** `#LOOPVIEW {#SHOW &Name}`, `#LOOPVIEW Weapons {#SHOW &Name,&Hit,&Dam}`

### #LUA

**Syntax:** `#LUA {script}`

- **Min. abbreviation (DB helpname):** `#LUA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The script to execute
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Execute a Lua script

**Semantics**

- Executes the given Lua script using cMUD's integrated Lua (v2.0+).
- Lua can call zScript commands as `zs.cmd.name(args)` or `zs.name(args)`.

**Example:** `#LUA {a=1;print("value is",a)}`

**Notes:** New in cMUD.

### #MAKEROOM

**Syntax:** `#MAKE direction [name description]`

- **Min. abbreviation (DB helpname):** `#MAKE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Direction to create room
  - p2 `String` — Room name
  - p3 `String` — Room Description
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Create a new room on the map

**Semantics**

- Creates a new map room in the given direction, with an optional name and description.
- **No arguments:** creates a room in the direction at the top of the mapper command queue, filled with the best captured name, description, and exits. This forces room creation when the mapper is stuck.
- *direction* may be a string list for non-standard exits:
  1. The exit command used to enter the room.
  2. The map direction to place the room.
  3. Optional: the exit command of the return link. It defaults to the same command as the link itself.
- The DB marks p1 as required, but the help documents the no-argument form.

**Examples:** `#MAKE n {Temple} {You are in the temple}`, `#MAKE "enter|e|exit" {Closet} {You are in a dark closet}`

### #MAKEWINDOW

**Syntax:** `#MAKEW name action [options]`

- **Min. abbreviation (DB helpname):** `#MAKEW`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of window
  - p2 `String` — Action (open, close, redirect)
  - p3 `String` — Options.  This database variable lists options for the window.  See help for more detail.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Create a new window.  Similar to #WINDOW command but has more options

**Semantics**

- Creates or controls a child window of the current session.
- *action*:
  - `OPEN` creates and opens the window.
  - `CLOSE` closes it.
  - `REDIRECT` redirects **all MUD output** to the window, calling Open first if needed.
- Special names:
  - `_top` is the parent MUD window.
  - `_previous` is the window that had focus before this window was created.
- *options* is a database variable or string list: `option1=value1|option2=value2...`. The help text for this list is garbled in the source; the keywords are:
  - `scrolling=yes|no`: whether the window text scrolls.
  - `internal`: docks the new window inside the current MUD window. See `align`. Floating, Left, Top, Width, and Height are ignored for this option.
  - `floating`: "stay on top". Ignored for internal windows.
  - `align=left|right|top|bottom`: the edge an internal window docks to. "Left is current ignored and functions the same as Right."
  - `top=value`, `left=value`, `width=value`, `height=value`.
  - `title=string`: the window caption.
  - `persistant` (sic): the position and size are saved on close and restored on the next open.
  - `force`: for persistent windows, ignore saved values and use the given Left/Top/Width/Height.
- **Coordinate values:** pixels (`50`), percentage of screen (`50%`), or characters (`10c`, for example `height=10c`).

**Examples**

- `#MAKEWINDOW Tells open "scrolling=yes|left=50%|top=0|width=50%|height=30%|persistant"`. The help omits the closing quote.
- `#MAKEWINDOW Tells Redirect`
- `#MAKEWINDOW _previous Redirect`
- `#MAKEWINDOW Tells close`

### #MAP

**Syntax:** `#MAP direction`

- **Min. abbreviation (DB helpname):** `#MAP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Direction` (required) — The direction to be added
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Add a direction to the current speedwalk path and move in that direction on the map

**Semantics**

- Adds *direction* to the path being recorded, merging repeats (`.2n` becomes `.3n`).
- Also moves the mapper position one room in that direction.
- The option `noclear` prevents the mapper queue from being cleared. UNVERIFIED placement: likely the second argument, `#MAP north noclear`.

**Examples:** `#MAP north`, `#TRIGGER {%w leaves (%w)} {#MAP %1}`

### #MAPQUERY

**Syntax:** `#MAPQUERY where-clause`

- **Min. abbreviation (DB helpname):** `#MAPQ`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — SQL WHERE expression
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Query the map with a custom SQL WHERE expression and display the Spreadsheet view with the results.

**Semantics:** Searches map rooms with an SQL WHERE clause and shows the Find Room results.

**Example:** `#MAPQUERY {[Name] LIKE '%street%'}`. `[Name]` must be bracketed because Name is an SQL reserved word; strings use single quotes; `%` is the SQL wildcard.

**Notes:** The `%` and `[]` inside the braces are passed to SQL literally. The p1 kind is `String`, so variables would still be expanded.

### #MARK

**Syntax:** `#MA`

- **Min. abbreviation (DB helpname):** `#MA`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Begin recording a speedwalk path

**Semantics:** Marks the start of a path. It clears the recorded path and turns on path recording.

### #MATH

**Syntax:** `#MAT varname expression [class]`

- **Min. abbreviation (DB helpname):** `#MAT`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — The name of the variable
  - p2 `Expression` (required) — The expression to be evaluated and assigned to the variable
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Evaluate an expression and assign the result to a variable

**Semantics**

- Evaluates the expression (numeric, logical, and text functions; variables expanded) and assigns the result to *varname*.
- An optional *class* holds or creates the variable.
- No `@`.
- In cMUD, `#VAR` also evaluates expressions, so `#MATH` is kept for compatibility (zMUD `#VAR` did not evaluate).

**Examples:** `#MATH test (1+3)*4` gives 16. `#MATH test2 @test-4`. `#ALIAS add {#MATH value %1+%2}`.

**cMUD Compatibility:** cMUD 3.34 works out whole-number `+`, `-` and `*` in floating point past 2^53 and gives 0 past 2^63 (VERIFIED). azMUD is exact unless `CmudBigNumbers` is on or the script is in a package that runs as cMUD (language reference §5).

### #MEDIA

**Syntax:** `#ME command`

- **Min. abbreviation (DB helpname):** `#ME`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The command to be sent.  Commands include back, close, eject, next, pause, play, prev, resume, rewind, step, stop
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Send a command to the multimedia device

**Semantics**

- Sends a command to the current multimedia device, usually after `#PLAY`.
- Commands: `back`, `close`, `eject`, `next`, `pause`, `play`, `prev`, `resume`, `rewind`, `step`, `stop`.

**Example:** `#MEDIA next`

### #MENU

**Syntax:** `#MENU command`, or the speed-menu form `#MENU [id|number] caption {commands} [class subclass]`

- **Min. abbreviation (DB helpname):** `#MEN`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The menu command to be executed.  Seperate submenu names with a bar |. Or, the caption of the speedmenu item
  - p2 `CommandStore` — The command assigned to the speedmenu item
  - p3 `ClassName` — Class of speed menu item
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute a menu command, or define a speed menu item. You can control the position of the speedmenu item by putting the menu number before the caption argument.

**Semantics**

- **Execute form:** executes a menu command by its caption path, with `|` separating submenus (`File|Exit`). It "just executes the menu command as if the user clicked". Dialog values cannot be filled in.
- **Define form** (used by import/export) defines a right-click "speed menu" item.
  - With no number, the item is appended.
  - *caption* is the displayed text. A caption of `-` makes a separator.
  - *commands* run on selection.
  - *class* is the setting class.
  - *subclass* names a Menu Class (`#CLASS name {menu}`) whose items form this item's submenu.
- Captions and commands are expanded **when the menu is displayed** or used (`%selword` and similar), not at definition time.
- UNVERIFIED how the parser tells the execute form from the define form. The likely rule is the argument count: one argument executes, two or more define.

**Examples**

- `#MENU {File|Exit}`
- `#MENU {Actions|Make Button}`
- `#MENU {Mapper|File|Map Creation Mode}`
- `#MENU Kill {kill %selword}`
- `#CLASS MySubMenu {menu}`, then `#MENU "Eat bread" {eat bread}` ..., then `#CLASS 0`, then `#MENU "Eat" {} "" "MySubMenu"`

**Notes**

- **zMUD compatibility:** many menu items were moved or renamed in cMUD, so zMUD `#MENU` execute calls may break. Use `#CMD`.
- Lua returns the Menu object.

### #MERGE

**Syntax:** `#MER`

- **Min. abbreviation (DB helpname):** `#MER`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Merge the selected stack of rooms on the map

**Semantics:** Merges rooms stacked at the current map location.

### #MESSAGE

**Syntax:** `#MES [time] string`

- **Min. abbreviation (DB helpname):** `#MES`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Message to be displayed
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Display a message in a popup window that disappears in 10 seconds

**Semantics**

- Shows a small borderless popup with the string and a close checkbox. It auto-closes after 10 seconds.
- An optional leading *time* sets the duration in seconds.
- UNVERIFIED how a numeric first argument is distinguished from a message. The likely rule: with two or more arguments and a numeric first argument, the first is the time.

**Examples:** `#MESS "Sanctuary is out!"`, `#MESS 1 "Quick message"`

### #MODULE

**Syntax:** `#MODULE modulename`

- **Min. abbreviation (DB helpname):** `#MODULE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Name of module to set as the current.  Use 0 or  to set the current module to the current window.
  - p2 `Expression` — Optional value to enable or disable a module.  A value of 0 disables, non-zero enables.
- **DB flags:** `preexpand=2 full=1 repeat=0 app=0 pluginid=0`
- **DB summary:** Sets the current module, or creates a new module.  If no argument is given, display known modules.

**Semantics**

- Creates a module with the name, or switches the current module to it.
- DB:
  - With no argument, known modules are displayed.
  - `0` or an empty name sets the current module to the current window.
  - An optional 2nd argument enables (non-zero) or disables (0) the module.

**Notes:** New in cMUD. Modules are "super classes" that can be published to other packages.

### #MOVE

**Syntax:** `#MO direction`

- **Min. abbreviation (DB helpname):** `#MO`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Direction` (required) — Direction to move
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Move a direction on the map

**Semantics:** Moves the mapper position one room in the given direction. Nothing is sent to the MUD.

**Example:** `#MOVE north`

### #MSS

**Syntax:** `#MSS [script language]`

- **Min. abbreviation (DB helpname):** `#MSS`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The script to execute.  zMUD variables are expanded before execution.
  - p2 `String` — Language to use.  Defaults to VBScript
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute a Microsoft Script (VBScript, JavaScript, etc)

**Semantics**

- Executes a script with the Microsoft Script Control (VBScript by default, or JavaScript or any installed WSH language).
- cMUD variables in the script are expanded first.
- With no script, the script control is reset, which clears its variables and functions.
- It blocks the calling zScript until the script finishes. Triggers still process.

**Example:** `#VAR X 2` then `#MSS {x=@X:msgbox x}`

**Notes:** Windows-only.

### #MXP

**Syntax:** `#MXP [mode] text`

- **Min. abbreviation (DB helpname):** `#MXP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — MXP String
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Send a secure MXP command to the screen

**Semantics**

- Echoes the text like `#SHOW`, but Secure MXP tags are allowed.
- *mode* `1` enables secure mode and `0` disables it. The default is on.
- If the text begins with a function call, specify the mode explicitly. Otherwise the function's result may be taken as the mode.

**Examples**

- Correct: `#MXP 1 %concat("<color ",%pref(ForeCol7)," >Hello folks </color>")`
- Incorrect: the same without the `1`.

### #MXPTRIG

**Syntax:** `#MXPTRIG [id] {pattern} {commands} [class options]`

- **Min. abbreviation (DB helpname):** `#MXPTRIG`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — The MXP tag pattern to trigger on
  - p2 `CommandStore` — The commands to execute.
  - p3 `ClassName` — The class to assign this trigger to
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Create an MXP Trigger

**Semantics**

- Creates an MXP trigger. *pattern* is the MXP tag name, with optional MXP arguments.
- **Default:** fires on the **closing** tag. `%0` is the text between the opening and closing tags; `%mxp.data` is the same but includes embedded tags.
- **Options `Prompt|NoCr`:** fires on the **opening** tag, before cMUD acts on it. The script may change tag arguments through the `%mxp` record (for example `%mxp.fore=Blue`). Only arguments of OPEN tags can be changed.
- v2.0+: MXP triggers also fire on undefined tags such as ordinary XML tags, and support `<tag/>`.

**Example:** `#MXPTRIG {color red} {%mxp.fore=Blue} "" "Prompt|NoCr"`

### #NAME

**Syntax:** `#NA newname`

- **Min. abbreviation (DB helpname):** `#NA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The new name for the window
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Change the name of the current session.  This is stored in the ID field of the character database.

**Semantics:** Renames the current window. After that, `newname:command` addresses it.

**Example:** `#NAME tank`

### #NEW

**Syntax:** `#NEW View Key-Value-list`

- **Min. abbreviation (DB helpname):** `#NE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — View|Database to create the record in.  Set to null to use current view and database.
  - p2 `String` (required) — Value of column 1, or Name=Value to set specific field.  Or, use a database key/value variable to set multiple fields.
  - p3 `String` — Value of column 2
- **DB flags:** `preexpand=2 full=0 repeat=2 app=0 pluginid=-1`
- **DB summary:** Create a new database record.  Each parameter is the value for the column, or of the form Name=Value where Name is the field to assign the Value to.

**Semantics**

- Creates a database record in the view. An optional 2nd element of the View string list names the database; `""` means the current view.
- The values can be:
  - a database variable;
  - `field value` pairs;
  - `Name=Value` arguments;
  - `"Name1=Value1|Name2=Value2"`.
- DB: plain values fill columns in order.
- The new record becomes current.

**Examples:** `#NEW Weapon @Item`, `#NEW "" %rec`, `#NEW Potion Name=Blue Spell=Heal`, `#NEW Potion {Name=Blue|Spell=Heal}`

### #NEWVAR

**Syntax:** `#NEWVAR varname value [defaultval]`

- **Min. abbreviation (DB helpname):** `#NEWV`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Name of variable
  - p2 `Expression` (required) — Value of variable
  - p3 `Expression` — Default value
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Create a new variable in the current class.  Does not search outside the class for an existing variable of the same name.

**Semantics**

- Creates a variable **in the current class** without searching other classes for an existing variable of that name.
- Equivalent to `#VAR ./varname value`, but more efficient.

**Example:** `#CLASS 0;#VAR A 1;#CLASS NewClass;#NEWVAR A 123` creates a second `@A` in NewClass.

**Notes:** New in cMUD.

### #NODEF

**Syntax:** `#NODEF`

- **Min. abbreviation (DB helpname):** `#NOD`
- **DB params:** none
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Restores values of special characters saved by the #DEFAULT command

**Semantics:** Restores the special characters saved by `#DEFAULT` (pops the stack).

### #NODIR

**Syntax:** `#NODIR [flag]`

- **Min. abbreviation (DB helpname):** `#NODIR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — If 1, clear entire queue instead of just top direction.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Removes last direction from the mapper queue

**Semantics**

- Removes the **last** direction from the mapper's command queue, typically in a trigger for a failed move.
- `flag` = 1 clears the entire queue.

**Examples:** `#TRIGGER {^You can't go that direction} {#NODIR}`, `#TRIGGER {(%w) is closed} {#DOOR %lastdir() %1;#NODIR}`

**Notes:** The DB summary says it removes "last direction", and its p1 text says "top direction". The help says "last direction".

### #NOINPUT

**Syntax:** `#NOINPUT`

- **Min. abbreviation (DB helpname):** `#NOIN`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Clears the text being sent to the MUD within an #ONINPUT trigger.

**Semantics:** Inside an `#ONINPUT` trigger, clears the text being sent to the MUD, so nothing is sent.

**Example:** `#ONINPUT {^target (%w)} {#VAR target %1;#NOINPUT}`

**Notes:** New in cMUD. It replaces zMUD's use of `#GAG` in `#ONINPUT` triggers.

### #NOMAP

**Syntax:** `#NOMAP [pattern]`

- **Min. abbreviation (DB helpname):** `#NOMAP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — The pattern to be tested for ignoring
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Prevent trigger line from being parsed by mapper.

**Semantics**

- Stops the mapper from parsing a line.
- No pattern: applies to the line matched by the current trigger.
- With a pattern: creates a trigger that does it.

**Examples:** `#TRIGGER {gossips} {#NOMAP}` and `#NOMAP {gossips}` are equivalent.

### #NOOP

**Syntax:** `#NO`

- **Min. abbreviation (DB helpname):** `#NO`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` — Optional text to be executed
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Do nothing...well, not really.  If an argument is given, it is executed like with the Call command.

**Semantics**

- Does nothing, but "it *does* expand its parameters". It can execute a function and discard the result.
- `#CALL` is preferred.

### #NOSAVE

**Syntax:** `#NOSAVE name [value] [type]`

- **Min. abbreviation (DB helpname):** `#NOSAVE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` (required) — Name of setting to stop saving
  - p2 `Expression` — If omitted or zero, stop saving the setting.  If non-zero, start saving the setting again
  - p3 `String` — Type of setting (alias, trigger, path, variable, macro, etc)
- **DB flags:** `preexpand=0 full=1 repeat=0 app=0 pluginid=0`
- **DB summary:** Disable saving of setting to database.  Increases speed but prevents values from saving across sessions.

**Semantics**

- Stops saving changes to the named setting to the package database. It is a performance aid; changes are lost across sessions.
- A non-zero *value* re-enables saving.
- *type* (alias, trigger, path, variable, macro, event, ...) resolves name conflicts.
- Variables with the "Use Default" option are automatically nosave.

**Example:** `myvar = 0;#NOSAVE myvar;myvar = 1` leaves 0 stored. Then `#NOSAVE myvar 1;myvar = 2` stores 2.

**Notes:** New in cMUD.

### #OK

**Syntax:** `#OK`

- **Min. abbreviation (DB helpname):** `#OK`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — If missing or zero, do not continue after pause or stop.  If 1, continue after pause and stop.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Confirm a successful slow walk step.  First parameter determines if this continues the speedwalk after being paused or stopped.

**Semantics**

- Confirms the pending slow-walk step (see `#SLOW`).
- With the mapper configured, an `#OK` trigger is created automatically.
- Normally the next step is sent when the MUD prompt is received. `#OK 1` takes the next step immediately.
- DB p1: "If missing or zero, do not continue after pause or stop. If 1, continue after pause and stop." This is a different reading. UNVERIFIED: `1` may both step immediately and resume a paused or stopped walk.
- `%walkconfirm` reports whether the step was confirmed.

**Examples:** `#TRIGGER {^Exits} {#OK}`, `#TRIGGER {^It is pitch black} {#OK}`

### #ONINPUT

**Syntax:** `#ONINPUT [id] {pattern} {commands} [classname options]`

- **Min. abbreviation (DB helpname):** `#ONIN`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — The pattern to be tested
  - p2 `CommandStore` — The command(s) to be executed
  - p3 `ClassName` — The class name that the trigger belongs to
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Create a trigger on a command entered by the player.  See #TRIGGER help for details on pattern matching.

**Semantics**

- Creates a **command input trigger**: the pattern is tested against commands the user enters, not MUD output.
- The trigger's output **replaces** the entered command.
- Inside the trigger:
  - `#SUB` replaces parts of the command.
  - `#GAG` prevents echoing.
  - `#NOINPUT` prevents sending.
- The line is split on `;` **before** input triggers run, so each command is tested separately.
- The `Prompt` option runs the trigger **before** cMUD parses the command line. This allows full override of special-character parsing.
- Pattern syntax is as for `#TRIGGER`.

**Examples**

- `#ONINPUT {^h$} {cast 'heal'}`
- `#ONINPUT {^~'(*)} {say %1}`: input `'hello;test` sends `say hello`, then `test`.

### #PATH

**Syntax:** `#PA [pathname value]`

- **Min. abbreviation (DB helpname):** `#PA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Name of path to be saved
  - p2 `String` — Optional path to be stored
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Save the current speedwalk path being recorded.

**Semantics**

- No arguments: displays the path currently being recorded.
- `#PA name`: saves the recorded path as path *name*. It is invoked as `.name`.
- `#PA name value`: stores *value* instead of the recorded path.
- Paths may contain up to 999 steps per direction count.
- Paths may embed commands in parentheses: `.3n2w(unlock door;open door)s`.

**Examples:** `#PA`, `#PA magic`, `#PA forest .3n2e`, `#PATH goshop {.3n2ws}`

**Notes:** Lua returns the Path object.

### #PATHHIGH

**Syntax:** `#PATHHIGH path [roomid]`

- **Min. abbreviation (DB helpname):** `#PATHH`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Speedwalk path to highlight
  - p2 `Expression` — Optional starting room ID.  If missing, use current room.
- **DB flags:** `preexpand=0 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Highlight a path on the map

**Semantics:** Highlights a path on the map, starting from *roomid* or from the current room.

**Example:** `#PATHHIGH 3ne`

### #PAUSE

**Syntax:** `#PAU`

- **Min. abbreviation (DB helpname):** `#PAU`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Pause a Slow-walk path.  It confirms the previous step, but then stops the speedwalk.  Resume with the Step command.

**Semantics:** Pauses the current slow walk. It **confirms the last step** but stops walking. Resume with `#STEP`.

**Example:** `#TRIGGER {A gang member is here} {#PAUSE;kill gang}`

### #PCOL

**Syntax:** `#PCOL color [XStart XEnd YStart YEnd]`

- **Min. abbreviation (DB helpname):** `#PCOL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Color` (required) — Color.  See #COLOR for list of color terms.
  - p2 `Expression` — Start X value.  If omitted, start of line is used.
  - p3 `Expression` — End X value.  If omitted, end of line is used.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Color a part of a line.  After the color argument, specify the: XStart XEnd YStart YEnd values.  Y values are relative to current line.  0 (or missing) is current line, 1 is previous line, etc.

**Semantics**

- Colors part of a line.
  - *color* is a name, a `%color` number, an HTML name from `%colorname`, or hex. Prefix `mxp` to force the HTML color when the name clashes with an ANSI name (`mxpred`).
  - Omitted *XStart* means the line start. Omitted *XEnd* means the line end.
  - *YStart* and *YEnd* are relative to the current line: missing or 0 is the current line, 1 is the previous line, and so on.
- In triggers, `%x1..%x99` give the "XStart XEnd" pair of each matched sub-pattern. `%x1` expands to two numbers.

**Example:** `#TRIGGER {(%w) tells you} {#PCOL mxpblue %x1}`

**Notes:** UNVERIFIED whether X positions are 0- or 1-based and whether XEnd is inclusive.

### #PICK

**Syntax:** `#PI val1 [val2 val3...]`

- **Min. abbreviation (DB helpname):** `#PI`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `StringStore` (required) — First command in list. p:string specifies text prompt in dialog. o:1 forces single selection.
  - p2 `StringStore` — Second command in list
  - p3 `StringStore` — Third command in list
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Select commands from a popup pick list. The user can select more than one command from the list. Parameters are evaluated before display

**Semantics**

- Shows a pick list. The user selects one or more lines, and the selected values are joined with the command separator `;` and **executed as commands**. Escape executes nothing.
- Special arguments:
  - `p:string` is the dialog prompt.
  - `o:1` allows only one selection.
  - A leading `*` on a value pre-selects it (the default).
  - `caption:command` displays the caption and executes the command.
- A single string-list argument (`#PICK {@Actions}`) is split on `|` into items. The items are expanded at display time.

**Examples**

- `#PI {get all corpse} {get all.coins corpse} {sac corpse}`
- `#VAR Actions "p:Select an action|o:1|kill @mob|kick @mob|*stun @mob"` then `#PICK {@Actions}`
- `#PICK {p:Select an action:} {o:1} {kill:kill @mob} {kick:kick @mob} {*stun:stun @mob}`

**Notes:** UNVERIFIED how `caption:command` splitting interacts with a prompt text that contains `:`. The example `p:Select an action:` suggests `p:` takes the rest literally.

### #PLAY

**Syntax:** `#PL filename|off`

- **Min. abbreviation (DB helpname):** `#PL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` (required) — Filename of multimedia object to be played.   File must be in current directory.  To play a CD, use the device name (e.g. D:) of the CDROM unit.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Play a multimedia clip.  Object can be a wav, mid, avi, cd-player, or other registered MCI device.

**Semantics**

- Plays a media file. The type comes from the extension (WAV, MID, AVI, MP3 tested; anything Windows Media Player supports).
- A drive such as `D:` plays an audio CD.
- It does not block. **Multiple files can play simultaneously**, unlike zMUD.
- `#PLAY off` stops playback.
- DB: the file must be in the current directory.

**Examples:** `#PLAY start.wav`, `#PLAY D:`, `#TRIGGER {hits you} {#PLAY @sound}`, `#PLAY off`

### #PLUGIN

**Syntax:** `#PLU [plugin-name value]`

- **Min. abbreviation (DB helpname):** `#PLU`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Name of plugin
  - p2 `Expression` — If 1, load the plugin, if 0 then unload the plugin
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Load or unload a plugin.  If no parameters are given, list the current plugins

**Semantics**

- The help says: **"Not currently implemented in CMUD."**
- zMUD semantics: `value` 0 unloads, otherwise loads. A COM plugin is exposed as `%_pluginname`. DB: with no parameters, lists plugins.

**Examples:** `#PLUGIN Sample 0`, `#SHOW %_Sample.Property`

### #PORTAL

**Syntax:** `#POR PortalName [RoomID]`

- **Min. abbreviation (DB helpname):** `#POR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of portal
  - p2 `Expression` — Destination room ID of portal.  If omitted, current map position is used.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Create a new portal command or change the destination of an existing mapper portal.

**Semantics**

- Creates or modifies a mapper portal.
  - *PortalName* must equal the exact MUD command that teleports you.
  - *RoomID* is the destination; it defaults to the current map room.

**Example:** `#PORTAL "cast recall"`

### #PRINT

**Syntax:** `#PRINT text`

- **Min. abbreviation (DB helpname):** `#PRINT`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Text to display
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=0`
- **DB summary:** Display the text on the screen without running any triggers on it

**Semantics**

- Displays the text without sending it to the MUD, with a newline added. Use `%cr` for embedded newlines.
- **The displayed text does not fire triggers** (display-only buffer, see 1.8). It handles the same display codes as `#SAY`/`#ECHO`.

**Examples**

- `#PRINT You have @gold coins`
- `#TRIGGER {Zugg} {#SUB Darker}` then `#PRINT "Something to do with Zugg."`. The `#SUB` trigger does not fire.

**Notes:** Not in the zMUD 7 command list; a cMUD addition.

### #PRIORITY

**No help article (DB only).** It is described in "Changes for zMUD users > #PRIORITY command".

**Syntax:** `#PRI {commands}` (by DB)

- **Min. abbreviation (DB helpname):** `#PRI`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Command` (required) — Commands to be executed
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Executes its command argument.  For backwards compatibility. Should not be used in new scripts.

**Semantics**

- Executes its command argument. It exists for backwards compatibility.
- In zMUD, it prevented incoming MUD text from being processed while the enclosed commands ran. "CMUD no longer processes incoming MUD text while your script is executing. So the #PRIORITY command is no longer needed. It can still be used, but it is ignored." In other words, the priority effect is ignored but the commands still run.

### #PROMPT

**Syntax:** `#PR varname [caption EchoChar]`

- **Min. abbreviation (DB helpname):** `#PR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Variable to be set
  - p2 `String` — Optional prompt string to be displayed to the user
  - p3 `String` — If present, the value entered by the user is not echoed (password mode)
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Prompt the user for the value of a variable

**Semantics**

- Shows a dialog asking for the value of *varname*. The current value is the default.
  - *caption* is the question.
  - *EchoChar* is the echo character for typing; `*` gives a password prompt.
- No `@`.

**Examples:** `#PR tank`, `#PR tank "Enter the name of the tank"`, `#PR password "Enter a password" "*"`

**Notes:** Lua returns the Var object. Do not use it inside `#SECTION`.

### #PSUB

**Syntax:** `#PSUB text [XStart XEnd YStart YEnd]`

- **Min. abbreviation (DB helpname):** `#PS`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Text to substitute into line
  - p2 `Expression` — Start X value.  If omitted, beginning of line is used
  - p3 `Expression` — End X value.  If omitted, end of line is used.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Partial text substitution.  Arguments are: #psub text XStart XEnd YStart YEnd Y values are relative to current line.  0 is current line, 1 is previous line, etc.  If omitted, current line is used.

**Semantics**

- Replaces part of a line with *text*. An empty `""` text deletes the part.
- Omitted *XStart* is the line start; omitted *XEnd* is the line end.
- *YStart* and *YEnd* are relative lines, as for `#PCOL`.
- `%x1..%x99` supply matched positions.

**Example:** `#TRIGGER {(%w) tells you} {#PSUB {[%1]} %x1}` gives `[Someone] tells you`.

### #PUEBLO

**Syntax:** `#PUEBLO`

- **Min. abbreviation (DB helpname):** `#PUEBLO`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Send Pueblo acknowledgement to MUD

**Semantics**

- Sends the Pueblo emulation acknowledgement to the MUD.
- It is used internally by the trigger that responds to "This MUD is Pueblo Enhanced", and can be used manually.
- azMUD: sends `PUEBLOCLIENT 2.01 md5="…"` (cMUD's version) and turns Pueblo emulation on in the session (unless `DoPueblo` is off); the client's own detection (`PuebloDetect`) does the same without a trigger.

### #PW

**Syntax:** `#PW`

- **Min. abbreviation (DB helpname):** `#PW`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Send your password to the MUD

**Semantics:** Sends the current character's password to the MUD. The password is **not echoed**.

**Example:** `#TRIG {^Password:} {#PW}`

### #QUERY

**Syntax:** `#QUERY (expression) [view SupressOutput]`

- **Min. abbreviation (DB helpname):** `#QU`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Expression to be used to match records in the database
  - p2 `String` — View|Database to query.  Default is current view and database.
  - p3 `Expression` — Set to non-zero (true) to prevent display of results.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Perform a query of a database.  The current record is set to the first record of the result.

**Semantics**

- Filters the current (or given `View|Database`) database view to records matching the expression, and displays them unless *SupressOutput* is non-zero.
- Field references use `&Field`.
- "Always make sure there are parenthesis around the entire first expression."
- DB: the current record is set to the first result.

**Example:** `#QUERY "((&Hit>2) && (&Dam > 2))" Weapons`

**Notes:** The help example quotes the expression, which keeps `&Hit` from being expanded early.

### #QUEUE

**Syntax:** `#QUEUE [path]`

- **Min. abbreviation (DB helpname):** `#QUE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Optional speedwalk path to insert into the front of the mapper queue.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Inserts a speedwalk path into the queue and then recomputes the queue.

**Semantics:** Inserts the optional path at the **front** of the mapper queue and recomputes the rest of the queue from the current direction.

**Example:** in a room script, `#TELEPORT 100 noclear` then `#QUEUE`.

### #RAISEEVENT

**Syntax:** `#RAISE EventName [arguments]`

- **Min. abbreviation (DB helpname):** `#RAISE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Name of event to fire
  - p2 `String` — optional arguments for event
  - p3 `String` — optional arguments for event
- **DB flags:** `preexpand=0 full=0 repeat=2 app=0 pluginid=0`
- **DB summary:** Fire an event

**Semantics**

- Fires every handler for *EventName*, whether predefined or user-defined, in any package.
- Arguments are passed as `%1..%99` or named parameters.

**Examples:** `#RAISE MyEvent "test"`, `#RAISE OnKill lion`, `#TRIGGER {(%d)hp (%d)mana >} {#RAISE onPrompt %1 %2} "" {prompt}`

**Notes:** New in cMUD.

### #READ

**Syntax:** `#REA filename` or `#REA filenum [recnum arguments]`

- **Min. abbreviation (DB helpname):** `#REA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` (required) — If a number, then it represents the file number to be read from, otherwise it is the name of a script file to be opened and executed.
  - p2 `Expression` — If the first parameter was a file number, this is the line or record number to be read.  If missing, the next line in the file is read.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Read and execute a script from a file, or read a record from a file

**Semantics**

- **Script form:** reads the named file line by line and executes each line as if typed. An error in one line is reported and the next line runs (VERIFIED in cMUD 3.34).
  - cMUD itself skips lines whose first character is `;`, joins lines until their `{` and `}` balance (ignoring braces in quotes and after `~`), and runs each statement on its own. azMUD does this only with the cMUD Compatibility switch "#READ works statement by statement" (`CmudReadStatements`); by default each line runs by itself.
- **File-number form** (file opened with `#FILE`):
  - For slots 1-5 (text), *recnum* is a line number. 0 or omitted reads the next sequential line.
  - For slots 6-10 (structured), *recnum* is the record number. 0 or omitted reads the next record.
  - The line or record read is **executed**.
- **Argument substitution:** `%1`-style references in the file lines are replaced by the extra `#READ` arguments. If the third parameter is `_noexpand`, lines are executed without replacing arguments.
- `#READ file raw` replays a `#DEBUGFILE` raw capture (see `#DEBUGFILE`).
- A numeric first argument selects the file-number form (DB: "If a number, then it represents the file number").

**Examples:** `#REA mud.txt`, `#FILE 1 mudlist.txt;#READ 1 10`, `#READ 1 10 "zugg"`

### #RECALL

**Syntax:** `#RECALL`

- **Min. abbreviation (DB helpname):** `#RECALL`
- **DB params:** none
- **DB flags:** `preexpand=2 full=1 repeat=- app=1 pluginid=-1`
- **DB summary:** Teleport to start location of map

**Semantics:** Teleports the map position to the Start (recall) location. The MUD position is unaffected.

### #RECORD

**Syntax:** `#REC [aliasname]`

- **Min. abbreviation (DB helpname):** `#REC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` — The alias to save the recorded commands to.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Begin recording an alias.  Subsequent commands are recorded until the RECORD command is given again with the name of the alias to save the commands to.

**Semantics**

- Toggles alias recording.
  - The first `#RECORD` starts recording every command sent to the MUD.
  - `#RECORD` again, with no name, displays the recording so far (`Current alias: n;w;open door`).
  - `#RECORD name` saves the recording to alias *name* and stops.
  - `#RECORD off` stops without saving.

**Example:** `#REC`, then `n`, `w`, `open door`, then `#REC temple`.

### #REGEX

**Syntax:** `#REGEX [id] {pattern} {commands} [classname options]`

- **Min. abbreviation (DB helpname):** `#REG`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` (required) — Regular expression (not expanded)
  - p2 `CommandStore` (required) — Commands to execute
  - p3 `ClassName` — Class name
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Create a regular expression trigger

**Semantics**

- Creates a Perl regular-expression trigger (PCRE). It sets the trigger's `regex` option.
- The pattern **is expanded for `@var` references**. To match a literal `@`, escape it with the cMUD quote character `~`, not `\`.
- Documented syntax:
  - `.` `*` `+` `?` `(exp)`
  - `(?:exp)` groups without capturing.
  - `a|b`, `[abc]`, `[a-z]`, `[^a-z]`, `^`, `$`, `\` escape.
  - Non-standard escapes listed by the help: `\s` space, `\p` pipe, `\w` word char `[a-zA-Z0-9]`, `\a` letter, `\d` digit, `\h` hex, `\n` newline (multiline).
  - `(?Varname:exp)` saves the capture to a named cMUD variable, like `&Varname` in normal patterns.
- Captures go to `%1..%99`.

**Examples:** `#REGEX {a+} {#CW high,red}`, `#REGEX {(Zugg|Darker)} {#CW high,red}`

**Notes**

- The DB p1 kind is `Literal` ("Regular expression (not expanded)"), while the help says "It is expanded for @var variable references". Reconciliation: the pattern is not expanded when the command is parsed, but `@var` is substituted at match time.
- The help's definitions of `\a`, `\h`, `\p` differ from standard PCRE. PCRE's `\a` is BEL, `\h` is horizontal whitespace, and `\p` is a Unicode property. UNVERIFIED whether cMUD pre-translates these; a working cMUD regex trigger posted on the forum (`^.*M:(?:\a+ )?\a+ (\a+)`, references/extracted/forum-xml/t_0230d2d078.html) uses `\a` for letters, so azMUD follows the help.

### #RENAME

**Syntax:** `#REN oldname newname`

- **Min. abbreviation (DB helpname):** `#REN`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` (required) — Current name of alias, variable, path (variable must start with @, path with .)
  - p2 `Literal` (required) — New name (omit the @ or . they will be added automatically)
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Rename an alias, variable, path

**Semantics**

- Renames an alias, a variable (old name written as `@name`), or a path (old name written as `.name`).
- The new name is given **without** `@` or `.`.

**Examples:** `#RENAME drink dr`, `#RENAME @abc a`, `#RENAME .magicshop magic`

### #REPEAT

**Syntax:** `#REP expression {commands}`

- **Min. abbreviation (DB helpname):** `#REP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` (required) — Number of times to repeat
  - p2 `Command` (required) — Command(s) to repeat
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Repeat a series of commands a number of times.  Similar to #nnn command.

**Semantics**

- Evaluates the expression and executes the commands that many times.
- The counter is in `%i`.
- A boolean expression evaluates to 1.
- The shortcut for a constant count is `#nnn`.

**Example:** `#REPEAT 10 {kill mound}`

### #RESET

**Syntax:** `#RES filenum` or `#RES [classname]`

- **Min. abbreviation (DB helpname):** `#RES`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileNumber` — The file to be reset.  If its not a number then it represents the variable or class to reset.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Reset the specified file back to the beginning.  Or, without a parameter, this command resets all variables to their defaults and classes to their startup state.

**Semantics**

- `#RES filenum` rewinds a file opened with `#FILE`.
- No arguments: resets **all variables to their default values** (see `#VAR` defaultval) and **classes to their startup state**.
- `#RES classname` resets the variables and triggers in that class.
- A classname cannot be numeric, because it would be taken as a file number.

**Examples:** `#RES 1`, `#RESET`

### #RESULT

**Syntax:** `#RESULT value`

- **Min. abbreviation (DB helpname):** `#RESUL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` (required) — Value to return
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Sets the return result for a function.  Function continues to execute normally after this command.

**Semantics:** Must be used inside a `#FUNCTION`. It sets the function's return value **without exiting**.

**Examples:** `#FUNCTION MySum($a,$b) {#RESULT ($a+$b)}`, `#FUNCTION Example {#RESULT "a value";#SAY "a command"}` (the `#SAY` runs).

**Notes:** New in cMUD.

### #RESUME

**Syntax:** `#RESU [id]`

- **Min. abbreviation (DB helpname):** `#RESU`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — ID of trigger or thread to resume.  If missing, use last trigger suspended.
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Resume a suspended trigger or thread

**Semantics**

- Resumes timing of a suspended alarm or Wait-type trigger.
  - *id* may be the trigger id or its pattern.
  - With no id, the last suspended trigger is resumed.
- v2.0+: *id* may be a **thread** name or numeric ID. The help text says "to suspend" here, a copy-paste slip; it resumes.

**Example:** `#ALARM {+4} {#RESUME ex}`, `#ALARM "ex" {+5} {#ECHO 5 seconds elapsed}`, `#SUSPEND ex`. After 9 seconds the message is shown.

### #RETRACE

**Syntax:** `#RE [pathname]`

- **Min. abbreviation (DB helpname):** `#RE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` — The name of the path to be retraced.  If missing, the currently recorded path is retraced.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Retrace a speedwalk path.

**Semantics**

- Executes the path in reverse, which is valid only in "Euclidian" areas.
- With no name, the currently recorded path is reversed.
- Shortcut: `..pathname` (two movement characters).

**Example:** `#RE magic`: `.2s2wn` executes `.s2e2n`.

**Notes:** The "Introduction to Paths" help page calls this command `#REVERSE`. No `#REVERSE` command exists in the cMUD command table; `#RE`/`#RETRACE` is the command.

### #RETURN

**Syntax:** `#RET value`

- **Min. abbreviation (DB helpname):** `#RET`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — Value to return.  If omitted, then null is returned.
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Returns a value from a function and exits the function.

**Semantics**

- Must be used inside a `#FUNCTION`. It sets the return value and **exits** the function.
- DB: an omitted value returns null.

**Examples:** `#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}`, `#FUNCTION AnotherExample($a,$b) {#IF (!$a or !$b) {#RETURN 0};#RETURN 1}`

**Notes:** New in cMUD. `#RET` is the exact minimum abbreviation for `#RETURN`, not for `#RETRACE` (whose minimum is `#RE`); see 1.2.

### #SAVE

**Syntax:** `#SAV`

- **Min. abbreviation (DB helpname):** `#SAV`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileName` — The MUD file to be overwritten.  If omitted, the settings are saved to the current settings file
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Save the current settings to a MUD file.

**Semantics**

- Forces the session's `.pkg` package files and `.xly` layout file to be saved immediately. They are normally saved automatically in the background.
- The DB (zMUD wording) mentions an optional filename ("Save the current settings to a MUD file"). The cMUD help documents no argument.

### #SAY

**Syntax:** `#SA text`

- **Min. abbreviation (DB helpname):** `#SA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Text to be echoed
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Echo text to the zMUD screen without sending it to the MUD.

**Semantics**

- Displays the text without sending it to the MUD, with a newline added. Use `%cr` for embedded newlines.
- The text goes to the window that **originated the script** (the window whose trigger or alias ran). It is triggerable, but only display codes (MXP/ANSI) are recognized (1.8).
- The help's summary sentence "Same as the SH command" is loose. The Display Text Output page and the `#SHOW` article give the difference: `#SHOW` is processed as MUD input (telnet level), `#SAY` is not.

**Examples:** `#SA You have @gold coins`, `#TRIGGER {aura fades} {#SA SANC IS OUT!!!!;#COLOR red}`, `#TRIGGER {aura fades} {#SA %ansi(red)SANC IS OUT!!!!}`

**Notes:** Since v2, `<` and `>` are not special, so MXP tags may be written directly: `#say <color red>Hello, world!</color>`. zMUD required `~<`.

**cMUD Compatibility:** in cMUD 3.34 a braced argument that lists a key or item reference (`{X|@t.hp}`) also adds the other items to that member (VERIFIED with #WRITE, #SHOW and assignments). azMUD does so only when `CmudListInPlace` is on or the script is in a package that runs as cMUD (language reference §5.2).

### #SAYADD

**Syntax:** `#SAYADD text`

- **Min. abbreviation (DB helpname):** `#SAYA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — String to be added to end of line
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=0`
- **DB summary:** Adds the given string to the end of the current line

**Semantics:** Like `#SAY`, but the text is appended to the end of the **current line**.

**Notes:** New in cMUD.

### #SAYPROMPT

**Syntax:** `#SAYP text`

- **Min. abbreviation (DB helpname):** `#SAYP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Text to be echoed
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Same as #say but does not add a newline to the end of the string

**Semantics:** Like `#SAY`, without a trailing newline.

**Example:** `#SAYP test` then `#SAYP hello` gives `testhello`.

### #SCRIPT

**Syntax:** `#SCR [script language]`

- **Min. abbreviation (DB helpname):** `#SCR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Script to add
  - p2 `String` — Language of script (Defaults to VBScript)
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Add code to the Microsoft Script component.  Use the MSS command to run your script.

**Semantics**

- Adds code to the Microsoft Script Control (VBScript default). cMUD variables are expanded first.
- With no script, it displays the global functions, procedures, and subs of the active language.
- Only one language is active at a time. Using a non-VBScript language makes it the default for later script commands.

**Example:** `#SCRIPT {x=0:sub test:x=x+1:msgbox x:end sub}` then `#5 #MSS {test}`

**Notes:** Windows-only. `#SCR` is this command's exact minimum abbreviation; `#SC` is `#SCROLL`.

### #SCROLL

**Syntax:** `#SC pattern [lines direction]`

- **Min. abbreviation (DB helpname):** `#SC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` (required) — Pattern to be searched for in scrollback
  - p2 `Expression` — Number of matches to display (0 or omit to display all)
  - p3 `Expression` — If 0 or omitted, search from top of buffer, otherwise search from bottom and look backwards.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Display lines in scrollback that match pattern

**Semantics**

- Displays scrollback lines that match the pattern.
  - *lines* limits the count; 0 or omitted means all.
  - *direction* 0 or omitted starts at the oldest line. Non-zero starts at the most recent line and goes backwards.

**Examples:** `#SC Zugg`, `#SC Zugg 4`, `#SC Zugg 4 1`

### #SECTION

**Syntax:** `#SECTION name {commands}`

- **Min. abbreviation (DB helpname):** `#SECT`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Name of section
  - p2 `Command` (required) — Code to execute within critical section
- **DB flags:** `preexpand=4 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Create a named section of code.  Used to synchronize code across multiple threads.

**Semantics**

- Runs the commands inside a **named critical section**. Only one thread at a time can execute a section of a given name; others block until it is free.
- There is no timeout or abort. `%section(name)` reports how many threads are executing or waiting.
- Warnings:
  - Keep sections short.
  - Do not wait (`#WAIT...`) or prompt (`#PROMPT`, `#PICK`) inside them.
  - Nested sections with different names can deadlock.
- cMUD normally runs triggers sequentially. Sections matter only after thread-suspending commands.

**Example:** `#SECTION VarSection {#IF (@varname = 1) {#SHOW "Value is:" @varname}}` and `#SECTION VarSection {varname = 2}`

**Notes:** New in cMUD.

### #SEND

**Syntax:** `#SE filename [prefix suffix]` or `#SE text`

- **Min. abbreviation (DB helpname):** `#SE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The text to be sent, or the name of file to be sent to the MUD.
  - p2 `String` — Optional text to be added to the beginning of each line when sending the contents of a file.
  - p3 `String` — Optional text to be added to the end of each line when sending the contents of a file.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Send text or the contents of a file to the MUD.  When sending text, the text is echoed and processed as if it were entered into the command line.  A newline is added to the text.

**Semantics**

- **File form:** sends each line of *filename* to the MUD, with *prefix* before and *suffix* after each line.
- **Text form:** "if the first argument is not a valid filename, the text given is just sent". It is sent **as if typed**: echoed to the screen and available to `#ONINPUT` triggers, with a newline added.
- For unechoed, unparsed sending, see `#SENDRAW`.

**Examples:** `#SEND notes.txt {tell zugg}`, `#SEND "hello there"` (quotes are not sent), `#SEND recall`

**Notes**

- **zMUD compatibility:** zMUD's `#SEND` did not echo. cMUD's `#SENDRAW` "was added to perform the function that #SEND did in zMUD".
- UNVERIFIED: the rule for "valid filename" is probably that an existing file can be opened.

### #SENDGMCP

**Syntax:** `#SENDGMCP Module.Message Data`

- **Min. abbreviation (DB helpname):** `#SENDGMCP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Module.Package.Message string
  - p2 `ListRef` (required) — Table/List variable to return
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Send a GMCP package back to the server

**Semantics**

- Sends a GMCP message to the server. The name may include sub-modules (`Module.SubModule.Message`).
- *Data* is converted to JSON automatically: a string list becomes a JSON array, and a database variable or table becomes a JSON object.
- The `ListRef` kind means the variable is not created if it is missing.
- It is used with GMCP triggers. A "Trigger on Prompt" GMCP trigger on `core.hello` can override the handshake.

**Examples:** `#SENDGMCP Char.Items.Inv`, `#SENDGMCP Char.Skills.Get @dbvar`, `#SENDGMCP Char.Skills.Get {group=elemancy|name=firelash}`, `#SENDGMCP "core.supports.set" $list`

**Notes**

- New in v3.
- The DB marks p2 as required, but the first help example has no data. UNVERIFIED: send with no JSON payload when it is omitted.

### #SENDPROMPT

**Syntax:** `#SENDP text`

- **Min. abbreviation (DB helpname):** `#SENDP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — String to send to the MUD
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Send a command to the MUD but do not send a newline after it.  Same as the #sendraw command.

**Semantics**

- Sends the text **without a trailing newline**. It is **not echoed or parsed**. Useful for sending one character.
- "Same as the #SENDRAW command".

**Example:** `#SENDP c`

### #SENDRAW

**Syntax:** `#SENDRAW text`

- **Min. abbreviation (DB helpname):** `#SENDRAW`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Text to send
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Send raw text to the MUD.  The text is not echoed or processed in any way.

**Semantics**

- Sends raw text to the server with no echo and no parsing.
- "Same as the #SENDPROMPT command".

**Example:** `#SENDRAW %char(3)` sends Ctrl-C.

**Notes**

- New in cMUD.
- UNVERIFIED: whether a newline is appended. "Same as #SENDPROMPT" implies no newline. The zMUD-changes note says it replaces zMUD's `#SEND`, which did send a newline, and the "Start lines with commands" page suggests `#SENDRAW` as a way to send list items as MUD commands. Suggestion: follow the command article, with no newline; the help is internally inconsistent here.

### #SENDSB

**Syntax:** `#SENDSB number text`

- **Min. abbreviation (DB helpname):** `#SENDSB`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` (required) — Telnet option number
  - p2 `String` — Text value to send
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Sends raw telnet suboption text.

**Semantics**

- Sends raw telnet subnegotiation data: `IAC SB number text IAC SE`. The text is not echoed or parsed.
- When used inside a Telnet trigger to send anything, cMUD's normal automatic response for that option is suppressed.

**Example:** `#SENDSB 200 "test"` sends `IAC SB 200 test IAC SE`.

**Notes**

- New in cMUD.
- UNVERIFIED: whether IAC (255) bytes in *text* are doubled.

### #SESSION

**Syntax:** `#SES hostname|sessionid [port]`

- **Min. abbreviation (DB helpname):** `#SES`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The ID name of the character to be opened, or the hostname of the MUD.
  - p2 `Expression` — If the hostname is specified in the previous parameter, put the port number here.
  - p3 `String` — If present, use current window for new session, otherwise create new window.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Open a new MUD session

**Semantics**

- Opens a new window.
  - One argument: a session ID from the sessions database.
  - Two arguments: host (name or IP) and port.
- DB p3: "If present, use current window for new session, otherwise create new window." This is DB only.

**Examples:** `#SES Zugg`, `#SES jitter.rahul.net 6666`

### #SET

**Syntax:** `#SET [id] state [value]`

- **Min. abbreviation (DB helpname):** `#SET`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — ID of trigger to change
  - p2 `Expression` (required) — State number to set/reset. -1 indicates current state.
  - p3 `Expression` (required) — New state value (0 is false, non-zero is true)
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Set a trigger state to true or false

**Semantics**

- Sets or resets a trigger **state's condition flag**, used for Manual-type states.
  - Omitted *id* means the last trigger accessed.
  - Omitted *value* sets the state to true. `0` sets it to false.
- States are numbered from 0.
- DB: state `-1` means the current state. The DB marks all three params as required.
- UNVERIFIED how an optional leading id is distinguished from a numeric state. The likely rule: a non-numeric first argument is an id.

**Example:** `#SET 0` sets the first state of the last trigger to true.

### #SETPROMPT

**Syntax:** `#SETP "string" varname [varname...]`

- **Min. abbreviation (DB helpname):** `#SETP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Literal trigger text that indicates a MUD prompt.  The line from the MUD must start with this text in order to be a prompt
  - p2 `Name` (required) — Name of variable to hold first numeric value
  - p3 `Name` — Name of variable to hold second numeric value
- **DB flags:** `preexpand=0 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Set up an internal trigger to capture numeric values in the MUD prompt.  If your prompt cannot be simply captured using this command, then create a full patten trigger

**Semantics**

- Creates a fast internal trigger that captures **numeric values** from a MUD prompt that **starts with** *string*.
- Each numeric value in the prompt, in order, is stored in the next listed variable.
- Use a normal trigger if the prompt has no fixed leading text.

**Examples:** `#SETPROMPT "<" hp maxhp mana maxmana mv maxmv` for the prompt `<100/150hp 50/60ma 90/100mv>`. `#SETPROMPT "[" hp mana` for `[100 50]`.

### #SHOW

**Syntax:** `#SH text`

- **Min. abbreviation (DB helpname):** `#SH`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — String to be echoed to the screen
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Echo text to the zMUD screen.  Result is also treated as if it came from the MUD

**Semantics**

- Displays the text **processed exactly as if received from the MUD**, at the lowest (telnet) level. Triggers fire on it.
- Text must be in Telnet format: use `%crlf` for newlines, not `%cr`.
- Multiple arguments are expanded and displayed; the DB has `repeat=3`. UNVERIFIED: the separator between arguments, probably a single space (`#SHOW %key "=" %val` gives `Name = Zugg`).

**Example:** `#SH You have @gold coins`

**cMUD Compatibility:** in cMUD 3.34 a braced argument that lists a key or item reference (`{X|@t.hp}`) also adds the other items to that member (VERIFIED with #WRITE, #SHOW and assignments). azMUD does so only when `CmudListInPlace` is on or the script is in a package that runs as cMUD (language reference §5.2).

### #SHOWARR

**Syntax:** `#SHOWARR VarName`

- **Min. abbreviation (DB helpname):** `#SHOWARR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Name of array
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Display an array to the screen

**Semantics:** Displays an array variable (COM array type, from `%array`). No `@`.

**Example:** `Arr = %array("first","second")` then `#SHOWARR Arr`

### #SHOWDB

**Syntax:** `#SHOWDB database-rec`

- **Min. abbreviation (DB helpname):** `#SHOWDB`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Database record value list to be displayed, or database record number.  If missing or %rec, current database record is displayed.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Display the key-value pairs for a database record.

**Semantics**

- Displays the key/value pairs of a record, one `Key: Value` per line.
- **Unlike most commands, include the `@`** when passing a variable (`#SHOWDB @db`).
- DB: a record number is also accepted. Missing or `%rec` means the current record.

**Example:** `#SHOWDB @db`

### #SHOWPROMPT

**Syntax:** `#SHOWP text`

- **Min. abbreviation (DB helpname):** `#SHOWP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — String to be echoed to the screen
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Same as #show but does not add a newline to the end of the string

**Semantics:** Like `#SHOW`, without a newline. The text is processed as a MUD **prompt**.

### #SHOWTABLE

**Syntax:** `#SHOWTABLE expression`

- **Min. abbreviation (DB helpname):** `#SHOWT`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `ListRef` (required) — List/Table to display
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Displays a table/list with each element on a separate line.  Supports nested list structions.

**Semantics**

- Displays the internal JSON structure of a string list or table, one item per line, with nested lists shown as arrays.
- Output uses the JSON layout shown in the help (`{`, `"Level": 20,`, `"Attr": [ 20, 15, 6 ]`).

**Example:** `#ADDKEY dbvar Attr {20|15|6}` then `#SHOWTABLE @dbvar`

**Notes:** New in v3.

### #SIGNAL

**Syntax:** `#SIG name [value]`

- **Min. abbreviation (DB helpname):** `#SIG`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Name of the signal to set
  - p2 `Expression` — If omitted, the signal is set.  If this argument is present and is zero, then the signal is reset.
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Set a signal that another thread is waiting on for synchronization.  If no arguments are given, the current signal list is displayed.

**Semantics**

- Sets a named signal that threads may be waiting on (`#WAITSIGNAL`).
- If *value* is omitted, the signal is set. `0` resets it.
- DB: with no arguments, the signal list is displayed.

**Notes:** New in cMUD.

### #SLOW

**Syntax:** `#SL path`

- **Min. abbreviation (DB helpname):** `#SL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of path to be executed
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Execute a path in slow walk mode

**Semantics**

- Executes a path in **slow-walk** mode. One direction is sent, then the walk waits for `#OK`.
  - `#STOP` aborts.
  - `#STEP` resumes.
  - `#PAUSE` confirms and pauses.
- *path* is speedwalk directions or a stored path name.
- Preferences:
  - The timeout value.
  - "Timeout aborts walk": if enabled, a timeout aborts; otherwise it auto-confirms.
  - A list of `#OK` trigger strings.

**Example:** `#SL .n2es`

### #SORT

**Syntax:** `#SORT listname [flag]`

- **Min. abbreviation (DB helpname):** `#SOR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` (required) — Name of the string list variable to keep sorted (do not include the @ in the variable name)
  - p2 `Expression` — If omitted or non-zero, then sort the list, otherwise if this argument is zero, stop keeping the list sorted
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Sort the given string list variable

**Semantics**

- Marks the string list variable as **kept sorted**. It is sorted now, and later `#ADDITEM`s insert in order.
- `flag` = 0 stops keeping it sorted; existing order is kept, and new items are appended.
- No `@`.
- Sorted lists make `%ismember` much faster.

**Example:** `List = {Zugg|Darker|Chiara}`, `#SORT List` gives `Chiara|Darker|Zugg`. Then `#ADDITEM List Fang` gives `Chiara|Darker|Fang|Zugg`. Then `#SORT List 0`, `#ADDITEM List ABC` gives `...|Zugg|ABC`.

**Notes:** New in cMUD.

### #SQLCLOSE

**Syntax:** `#SQLCLOSE name`

- **Min. abbreviation (DB helpname):** `#SQLCLOSE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of SQL Connection
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Close an SQL database

**Semantics:** Closes a named SQL connection opened with `#SQLDB`. The Close method of the connection object does the same.

**Notes:** New in v3.

### #SQLDB

**Syntax:** `#SQLDB filename` or `#SQLDB name dbname protocol server port user pass`

- **Min. abbreviation (DB helpname):** `#SQLDB`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Unique name of connection
  - p2 `String` (required) — Database name (or local file name)
  - p3 `String` — Driver.  Default is SQLite3
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Define a SQL database connection. Arguments are:  Name, Database, Driver, Server, Port, Username, Password All but Name and Database are optional.

**Semantics**

- Creates **and opens** an SQL connection.
  - **Filename form:** SQLite. The connection name is the filename without its extension. The SQL Scripting page says `.db` is added by default.
  - **Full form:** an explicit name and protocol. Protocols other than SQLite are CMUDPro only.
- Protocols:
  - `ado` (OLE connection string)
  - `sqlite`, `sqlite-2.8`, `sqlite-3`
  - `firebird-1.5`, `firebird-2.0`, `firebirdd-1.5`, `firebirdd-2.0`
  - `interbase-5`, `interbase-6`
  - `mssql`
  - `mysql`, `mysql-4.1`, `mysql-5`, `mysqld`, `mysqld-4.1`, `mysqld-5`
  - `oracle`, `oracle-9i`
  - `postgresql`, `postgresql-7`, `postgresql-8`
  - `sybase`
- With no arguments, it lists the defined databases and their status (SQL Scripting page).
- Query with `%sql(name, "SELECT ...")`, which returns a row object with `Eof()`, `Next`, `Item("f")`, `Edit`, `Post`, and `List`. `%sqldb` creates an unopened connection.

**Examples:** `#SQLDB sessions.db`, `#SQLDB mydb dbname mysql hostname.com 3305 root passwd`

**Notes:** New in v3.

### #SS

**Syntax:** `#SS [language script]`

- **Min. abbreviation (DB helpname):** `#SS`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The script language.  If blank, use VBScript.
  - p2 `Literal` — The script.  No parsing or expansion is performed.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute a Microsoft Script.  This is an internal command used for triggers, aliases, etc that contain MS Scripts.

**Semantics**

- Defines and executes a script in a Microsoft Script Control language. **No expansion** is performed on the script, which "should not be encapsulated with quotes or braces". It is used internally for WSH-language triggers, aliases, and so on.
- With no arguments, the current language is reset.
- With only a language, that language becomes active and is cleared.
- A null language uses the active one.

**Example:** `#SS "VBScript" x=0:sub test:x=x+1:msgbox x:if x<5 then test:end if:end sub:test`

### #STATE

**Syntax:** `#STATE [id state]`

- **Min. abbreviation (DB helpname):** `#STA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of trigger
  - p2 `Expression` (required) — New State value
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Set the current state of a trigger

**Semantics**

- Sets the **current state** of a trigger. The state's condition value is set to false, so the trigger waits for that state to match.
- With no state number, the trigger is reset to its initial state.
- States are numbered from 0; `#STATE id 0` resets.

**Examples:** `#STATE 0`, `#TEMP {^$} {#STATE InvTrig 0}`

**Notes:** Exact minimum abbreviation `#STA`. See 1.2 for the `#STAT` ambiguity with `#STATUS`.

### #STATUS

**Syntax:** `#ST {string} [class id]`

- **Min. abbreviation (DB helpname):** `#ST`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `StringStore` — The new definition of the status bar
  - p2 `ClassName` — The class name that this status definition belongs to.
  - p3 `Name` — ID of status bar item
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Display or set the definition of the status bar

**Semantics**

- Defines a status-bar item.
  - The string can contain variables and functions, which are expanded and evaluated at display time.
  - It supports MXP and `%ansi`.
- The bar updates when a variable changes. Use `#UPDATE` for items that depend on functions.
- Multiple items are concatenated with a space, in priority order.
- With no arguments, the definition is displayed.
- **Unlike other setting commands,** the class argument must be present to give an ID: `#status {value} ./ id` or `#status {value} "" id`. The value must be in braces for the class and id to be recognized.
- Items can be enabled and disabled with `#T+`/`#T-`.

**Examples:** `#ST {Gold: @gold  Tank: @tank}`, `#ST {Room:%roomname() <color teal>Exits:</color>%expandlist(%roomexit(),", ")}`

**Notes:** Lua returns the Status object.

### #STEP

**Syntax:** `#STE [path]`

- **Min. abbreviation (DB helpname):** `#STE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — An optional path to set as the current path.  First step of this path is sent, and rest of path is saved as current path.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Execute the next step in a slow walk command

**Semantics**

- Resumes an aborted slow walk by sending the next step. The unconfirmed step is repeated.
- azMUD: with no path, a map walk paused in a "Pause when speedwalking" room, or waiting at a maze, goes on to its destination from the current room (`onWalkResume`).
- With a *path*, that path becomes the current path: its first step is sent and the rest is saved.

**Examples:** `#STEP`, `#STEP n2es`, `#TRIGGER {^Exits:} {#IF (%walkconfirm) {#STEP}}`

### #STOP

**Syntax:** `#STO` or `#STOP threadid`

- **Min. abbreviation (DB helpname):** `#STO`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — The name of the thread to terminate
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Stop a thread, or if no arguments are given, abort the processing of a slow walk command

**Semantics**

- With no argument, aborts the current slow walk. The previous step is **not** confirmed and is repeated by `#STEP`.
- v2.0+: with a thread name or ID, stops (terminates) that thread.

**Examples:** `#TRIGGER {The door is closed} {#STOP;open door;#STEP}`, `#STOP 3`

### #STWIN

**Syntax:** `#STW {string} [class id]`

- **Min. abbreviation (DB helpname):** `#STW`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `StringStore` (required) — The new definition of the status window.  Use %cr to insert a newline.
  - p2 `ClassName` — The class name that this status definition belongs to.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Display or set the definition of the status window

**Semantics**

- Defines the status **window**, which can be multi-line (`%cr`), use `%ansi` colors and MXP, and be moved and sized.
- `on` and `off` show or hide the window.
- A leading `+` adds to the existing contents.
- Multiple status-window items are shown with a newline between them.

**Examples:** `#STW { Hp: @hp %cr Exp: @exp %cr %ansi(red)Tank: @tank}`, `#STW + Amazing`

**Notes:** In zMUD this was `#STW`; the minimum abbreviation is still `#STW`.

### #STYLE

**Syntax:** `#STYLE name definition`

- **Min. abbreviation (DB helpname):** `#STY`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Name of style
  - p2 `String` — Style definition
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Define a new color/font style

**Semantics**

- Creates a user-defined style for `#CW`, `#COLOR`, and `#PCOL`.
- The definition is comma-separated phrases:
  - `fore:color`, `back:color`
  - `font:name`, `size:n`
  - `italic`, `underlined`, `bold`
  - `eolfilled` (background fills to the end of the line)
- Colors are `%colorname` names or `#RRGGBB`.
- A **number** instead of a name modifies a system style:
  - `0` default text
  - `1` information messages
  - `2` command echo
  - `3` timestamp
  - `4` URL

**Examples:** `#STYLE MyStyle fore:white,back:blue,italic` then `#TRIGGER {Status:} {#COLOR MyStyle}`. `#STYLE 0 back:red;#WAIT 100;#STYLE 0 back:black`

**Notes:** New in v3.

### #SUBSTITUTE

**Syntax:** `#SU string [newstring]`

- **Min. abbreviation (DB helpname):** `#SU`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Optional pattern to match (creates a trigger)
  - p2 `StringStore` (required) — Text to replace matched pattern with
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Substitute text for what was matched by last trigger pattern.

**Semantics**

- In a trigger: replaces the text matched by the last trigger pattern with *string*.
- With two arguments, it creates a substitution trigger: pattern *string*, replacement *newstring*.
- Substituted text is **not processed by further triggers**.
- The replacement may use `%1..%99` and functions, which are evaluated when the trigger fires.

**Examples**

- `#TRIGGER {(*) tells you,} {#SUB {%1:}}`
- `#SUB Zugg CMUD-Guru`. The help says this is "the same as the `#TRIGGER {Zugg} {CMUD-Guru}` command", which is presumably a help error for `{#SUB CMUD-Guru}`.
- `#SUB {lt(%w)} {%lower(%1)}`

### #SUSPEND

**Syntax:** `#SUS [id]`

- **Min. abbreviation (DB helpname):** `#SUS`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — ID of trigger or thread to suspend.  If missing, use last trigger created.
- **DB flags:** `preexpand=4 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Suspend a thread, alarm or wait trigger

**Semantics**

- Suspends timing of an alarm or Wait-type trigger. The pattern may be used as the id.
- With no id, the last trigger created is suspended.
- v2.0+: *id* may be a thread name or ID, which suspends that thread.
- It is listed among the commands that suspend the current thread (Threads page).

**Example:** see `#RESUME`.

### #SWITCH

**Syntax:** `#SW (expression) {command} [(expression) {command} ... {else_command}]`

- **Min. abbreviation (DB helpname):** `#SW`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` (required) — Expression to test
  - p2 `Command` (required) — Commands to execute if previous expression is true
  - p3 `Expression` — Expression to test
- **DB flags:** `preexpand=0 full=0 repeat=2 app=0 pluginid=0`
- **DB summary:** Execute commands based upon which expression is true.

**Semantics**

- Tests the expressions in order and executes the command of the **first** true one; the rest are ignored.
- A final block with no expression is the else branch. `(1)` works as an explicit else.
- **Multi-line form:** the first `(expr) {cmd}` goes on the `#SWITCH` line. Each further pair (and the else block) goes on its own line, **indented**.
- **Value shortcut:** if the first expression is followed directly by another parenthesized expression instead of a command block, it is a subject: `#switch (@a) (0) {...} ("blueberries") {...} ("") {...} {nothing matched}` is equivalent to `(@a=0) ... (@a="blueberries") ... (@a="")`.

**Example:** `#SWITCH (@a=1) {a is one} (@a < 0) {a is negative} (@a=10) {a is ten} (@a >= 10) {a is ge ten} {nothing matched}`

**Notes:** New in cMUD.

**cMUD Compatibility:** cMUD 3.34 tests only the low 32 bits of a whole-number condition (4294967296 is false; VERIFIED). azMUD tests all 64 bits unless `CmudTruth32` is on or the script is in a package that runs as cMUD (language reference §5.1).

**cMUD Compatibility:** with a subject, cMUD 3.34 matches text case-sensitively (as its `=` does, VERIFIED). azMUD ignores case unless `CmudCaseCompare` is on or the script is in a package that runs as cMUD.

### #T+

**Syntax:** `#T+ classname|id [type]`

- **Min. abbreviation (DB helpname):** (DB helpname `tplus` is a help-index key, not an abbreviation; type `#T+`)
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `ClassName` (required) — The class of triggers to be enabled, or the ID of a setting to be enabled
  - p2 `String` — The type of setting.  If omitted, all setting types are searched, starting with classes.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Enable all triggers belonging to the specified class

**Semantics**

- Enables all settings in the class, or enables the setting with that ID.
- *type* resolves name conflicts: alias, trigger, macro, button, path, variable, status, class, menu, event, module.
  - DB: when omitted, all types are searched, **starting with classes**.
  - **v3.01:** type `key` enables every class folder with a matching keyword.
- Arguments are expanded.
- A trigger with no ID can be targeted by its pattern in quotes. Inside quotes, `~` must itself be doubled: the pattern `...known~?` is referenced as `"...known~~?"`.
- **A class is never created** if no target is found; use `#CLASS`. This differs from zMUD.

**Examples:** `#T+ autosplit`, `#T+ "^By what name do you wish to be known~~?"`

### #T-

**Syntax:** `#T- classname|id [settingtype]`

- **Min. abbreviation (DB helpname):** (DB helpname `tminus` is a help-index key, not an abbreviation; type `#T-`)
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `ClassName` (required) — The name of the class to be disabled or the ID of a setting to be disabled
  - p2 `String` — The type of setting.  If omitted, all setting types are searched, starting with classes.
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Disable all triggers belonging to a specified class

**Semantics**

- Disables, the mirror of `#T+`.
- Its help lists types: alias, trigger, macro, button, path, variable, status, class, speed.
- v3.01: type `key`.
- Arguments are expanded.
- No class is created.

**Example:** `#T- autosplit`

**Notes:** `speed` presumably means speed-menu items, the same as `menu` in `#T+`. UNVERIFIED.

### #T?

**Syntax:** `#T?`

- **Min. abbreviation (DB helpname):** (DB helpname `tques` is a help-index key, not an abbreviation; type `#T?`)
- **DB params:** none
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** display time remaining in tick timer

**Semantics:** Displays the time remaining on the tick timer (for example `10 secs`).

### #TAB

**Syntax:** `#TA [word class]`

- **Min. abbreviation (DB helpname):** `#TA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Word to be added
  - p2 `String` — Optional value for tab word
  - p3 `ClassName` — The class name that this tab word belongs to.
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Add a word to the tab-completion list

**Semantics**

- Adds a word to the tab-completion list.
- With no arguments, lists the words.
- DB: p2 is an optional **value** for the tab word and p3 is the class. That differs from the help syntax, which has *word class*.
- A tab word's Value is substituted when the whole word is typed and Tab is pressed.

**Examples:** `#TA zugg`, `#TA`

**Notes:** Tab key behaviour changed from zMUD: Tab searches the output window and the dictionary, and Shift+Tab searches the output window only.

### #TAG

**Syntax:** `#TAG line-kind [parameters]`

- **Min. abbreviation (DB helpname):** `#TAG`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Type of line (name, desc, exit, prompt, vnum, descpara, exitpara)
  - p2 `String` — Optional value for tag
  - p3 `String`
- **DB flags:** `preexpand=0 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Set the type of line for the mapper.  See More Help for details

**Semantics**

- Tells the automapper what kind of line was just received.
- *line-kind* is one or more of the following, comma-separated with **no spaces**:
  - `name`, `desc`, `exit`, `vnum`, `flags`, `prompt`
  - `descpara` (the whole paragraph is the description)
  - `exitpara` (the whole paragraph is exit information)
- By default the whole line is the value. Optional parameters (one per kind, in order) override the value.
- Parameters are **not evaluated or expanded** (they are literal MUD text), except that a parameter that is a single variable reference is expanded.
- After creating tag triggers, reconfigure the mapper.

**Examples:** `#TAG Name`, `#TRIGGER {~[(*)~]} {#TAG name %1}`, `#TRIGGER {^~>} {#TAG prompt}`, `#TRIGGER {(*) ~[(*)~] ~#(%d)} {#TAG name,exit,vnum {%1} {%2} {%3}}`, `#TAG name {@RoomName}`

### #TELEPORT

**Syntax:** `#TE [vNum zone]`

- **Min. abbreviation (DB helpname):** `#TE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — ID of room to teleport to, or room number
  - p2 `String` — Name of zone
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Teleport to a location on the map

**Semantics**

- Moves the map location without moving the MUD character.
  - The target is a room short name or room number, optionally with a zone name or number.
  - The zone defaults to the current zone.
- Option `noclear` keeps the mapper queue (`#TELEPORT 100 noclear`).
- Inside `#WITHLOC`, it acts on that location.

**Examples:** `#TE temple Midgaard`, `#TE 0 "New Thalos"`

### #TEMP

**Syntax:** `#TEMP [id] {pattern} {commands} [classname options]`

- **Min. abbreviation (DB helpname):** `#TEMP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — The pattern to be tested
  - p2 `CommandStore` — The command(s) to be executed
  - p3 `ClassName` — The class name that the trigger belongs to
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Define a temporary trigger

**Semantics:** Creates a temporary trigger that **fires once and deletes itself**. It is otherwise like `#TRIGGER`.

**Example:** `#TEMP {You failed your cast} {cast @lastspell}`

### #TEMPVAR

**Syntax:** `#TEMPVAR varname value [classname]`

- **Min. abbreviation (DB helpname):** `#TEMPV`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` (required) — Name of variable
  - p2 `Expression` (required) — Value to assign
  - p3 `ClassName` — Optional class name
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Create a temporary variable.  This is a normal global variable, but is not saved across sessions.

**Semantics**

- Like `#VARIABLE`, but creates an in-memory global variable that is **never saved** to the session file (for example for passwords).
- The value is an `Expression` kind, evaluated like `#VAR`.

**Example:** `#TEMPVAR passwd "test"`

**Notes:** New in v3.

**cMUD Compatibility:** in cMUD 3.34 a braced argument that lists a key or item reference (`{X|@t.hp}`) also adds the other items to that member (VERIFIED with #WRITE, #SHOW and assignments). azMUD does so only when `CmudListInPlace` is on or the script is in a package that runs as cMUD (language reference §5.2).

**cMUD Compatibility:** cMUD 3.34 expands a stored function result again and trims its end (`#VAR zr %upper("@zv")` stores `@zv`'s value; VERIFIED). azMUD stores the result as returned unless `CmudReexpandResults` is on or the script is in a package that runs as cMUD (language reference §5.2).

### #TEST

**No help article (DB only).**

**Syntax:** UNVERIFIED. The DB lists one optional `Literal` parameter.

- **Min. abbreviation (DB helpname):** (none in DB; type the full name `#TEST`)
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` — test
- **DB flags:** `preexpand=2 full=1 repeat=- app=0 pluginid=0`

**Semantics:** None documented; the DB has no description and no abbreviation. It is presumably an internal developer test hook. Implementers can omit it or make it a no-op.

### #THREAD

**Syntax:** `#TH [name] [commands]`

- **Min. abbreviation (DB helpname):** `#TH`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Sets the name of the thread to this string.
  - p2 `Command` — Optional commands to execute in spawed thread
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Set the name of a thread.  If no argument is given, then display list of running threads.  Can also be used to spawn a new thread to execute commands.

**Semantics**

- With no arguments, lists active threads.
- With a name, sets the **current** thread's name.
- With a name and commands, **spawns a new background thread** with that name, running the commands.
- `%threadid` and `%threadname` read or set the current thread's ID and name.

**Examples:** `#THREAD`, `#THREAD "main"`, `#THREAD "abc" {#WAITFOR "abc";def}`

**Notes:** New in cMUD.

### #TIMER

**Syntax:** `#TI [timer-state {commands} message-flag margin]`

- **Min. abbreviation (DB helpname):** `#TI`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — If zero, the tick timer is stopped.  If non-zero, it is started.  If missing, the tick timer is toggled.
  - p2 `String` — Command to execute when timer expires
  - p3 `Expression` — If false, do not display message when timer is about to expire
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Set the state of the tick timer 4th argument is the tick margin amount

**Semantics**

- Toggles the tick timer; the remaining time is not affected.
  - *timer-state* forces on (non-zero) or off (0).
  - *commands* run when the timer is about to expire.
  - *message-flag* 0 suppresses the warning message. The default is true, or the preference setting.
  - *margin* is how many seconds before expiry the message and command occur.

### #TRACK

**Syntax:** `#TRACK location`

- **Min. abbreviation (DB helpname):** `#TRA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of location to track.
- **DB flags:** `preexpand=2 full=0 repeat=0 app=1 pluginid=0`
- **DB summary:** Set the location to track in the map window

**Semantics**

- Makes the map window track the named location marker. This is the location used for speedwalking from the map.
- It also sets the current scripting location.

**Example:** `#TRACK Dog`

**Notes:** New in v3.

### #TRIGGER

**Syntax:** `#TR [id] {pattern} {commands} [classname options]`

Synonym: `#ACTION`.

- **Min. abbreviation (DB helpname):** `#TR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` — The pattern to be tested
  - p2 `CommandStore` — The command(s) to be executed
  - p3 `ClassName` — The class name that the trigger belongs to
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute a command when text matching a pattern is received from the MUD

**Semantics**

- Defines commands to run when matching text is received from the MUD.
- **id:** if present, it is the trigger's short name. Otherwise the pattern is the name. IDs allow several triggers with the same pattern and are used by `#T+`, `#T-`, `#COND`, `#STATE`, `#SET`, `#UNTRIGGER`, and so on.
- **pattern:** "should always be enclosed in braces {}".
  - It uses cMUD pattern syntax (summary below) unless the `regex` option is set.
  - `@var` references in patterns are substituted before matching.
  - A pattern in parentheses, `#TRIGGER (@a=1) {...}`, creates an **Expression** trigger. It fires when variables in the expression change and the expression is true.
- **classname:** optional. The default is the current default class. It is created if missing.
- **options:** a string list:

  | Option | Meaning |
  |---|---|
  | `nocr` | do NOT test at end of each line (newline) |
  | `prompt` | test at end of each received buffer even without newline (prompts). Usually combine with `nocr`, or the trigger may fire twice. |
  | `case` | case-sensitive pattern |
  | `verbatim` | match pattern text literally, no wildcards |
  | `notrig` | other triggers cannot fire while this one runs (the inverse of the editor's "Trigger on Trigger") |
  | `color` | pattern contains ANSI color sequences (ANSI trigger; `%e` = ESC) |
  | `disable` | disabled on startup |
  | `stop` | stop processing lower-priority triggers after this one |
  | `pri=value` / `priority=value` | set priority (smaller runs first) |
  | `regex` | pattern is a PCRE regular expression |
  | `line=color` | the line's starting color must match |
  | type keyword `\|Param=n` | trigger type for the first state, e.g. `telnet\|param=200`, `LoopExp` (see `#CONDITION`) |

- Additional per-trigger properties exist only in the editor, not as documented option keywords. UNVERIFIED keywords:
  - "Repeat within line" (v2.0), which fires for every match on a line.
  - "Trigger on Newline" / "Trigger on Prompt".
- **Captures and variables available in the script:**
  - `%1..%99` for `()` sub-patterns (and `&var` captures).
  - `%t1..%t99` for sub-patterns from any state.
  - `%x1..%x99` for start/end positions.
  - `%0` for the matched text in some trigger kinds.
  - `%line`, `%trigger`.
- **Pattern syntax** (Help, Pattern Matching):
  - `*` any characters, including none.
  - `?` one character.
  - `%d` digits.
  - `%n` a number with an optional leading sign.
  - `%w` alpha characters (a word).
  - `%a` alphanumerics.
  - `%s` whitespace.
  - `%x` non-whitespace. `%y` is the same but matches line start/end.
  - `%p` punctuation. `%q` is the same but matches line start/end.
  - `%t` a direction command.
  - `%e` ESC.
  - `[range]` characters in the range.
  - `^` start of line; `$` end of line. `$` alone matches a blank line; `$` in the middle spans lines.
  - `(pattern)` captures to `%n`.
  - `~` quotes the next character; `~~` is a literal `~`.
  - `{a|b|c}` alternatives (no wildcards inside).
  - `@listvar` matches any string-list item or record key.
  - `{^string}` does not match the string.
  - `&nn` is exactly nn characters.
  - `&VarName` assigns to a variable, with `*` by default.
    - Other wildcards: `&%dGold`.
    - Delimit the name with braces: `&%d{Gold}gp`.
    - Record and database targets: `&char.Gold`, `&7.Gold`, `&.Gold`.
    - `&` captures also count toward `%1..%99`.
  - `%/regex/%` embeds a regex (v2.0).
  - `%%function()` calls a function (v2.06).
- **Trigger types:** see `#CONDITION`, "Trigger Types", and "Multistate triggers".
  - Pattern
  - Alarm
  - Command Input
  - Expression
  - GSL
  - Loop Expression
  - MCP
  - MXP
  - Telnet
  - Substate-only: Duration, Loop Lines, Loop Pattern, Manual, ReParse, Skip Lines, Wait, Within Lines

**Examples**

- `#TRIG {chats} {#COLOR red}`
- `#TRIG {^Username:} {#CH}` and `#TRIG {^Password:} {#PW}`
- `#TRIG {^You get (%d) coins} {split %1} autosplit`
- `#TRIG {^~[&hp/&{maxhp}hp &mana/&{maxmana}ma~]} {#IF (@hp < @maxhp/10) {cast 'heal'}} "" "prompt"`
- `#trig {Char.Name (%w)} {#var CharName %1} "" {telnet|param=200}`
- `#TRIGGER (@a=1) {Hello!} "" "LoopExp"`

**Notes**

- Lua returns the Trigger object.
- Trigger scripts have no auto-quoting of `%1`: do not write `"%1"` (see 1.4).

### #TSET

**Syntax:** `#TS [value]`

- **Min. abbreviation (DB helpname):** `#TS`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — The interval (in seconds) of the tick command.  If missing, the timer is reset and the interval is recomputed automatically
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Synchronize the tick timer, or set its interval

**Semantics**

- Sets the tick timer interval to *value* seconds and starts the countdown.
- 5 seconds before zero, `TICK IN 5 SECONDS.` is displayed; triggers can match it.
- With no value, it resets the timer origin and refines the interval (use it when a tick actually arrives).

**Examples:** `#TS 60`, `#TS`

### #TYPE

**Syntax:** `#TY filenum [pattern]`

- **Min. abbreviation (DB helpname):** `#TY`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileNumber` (required) — The file to be displayed
  - p2 `String` — The pattern of lines to be displayed
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Display the contents of a file

**Semantics:** Displays a `#FILE`-opened file from its current position. With a pattern (full pattern syntax), only matching lines are displayed.

**Examples:** `#TYPE 1`, `#TYPE 1 castle`

### #TZERO

**Syntax:** `#TZ`

- **Min. abbreviation (DB helpname):** `#TZ`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Zero the tick timer

**Semantics:** Resets the tick timer to zero without changing its duration.

**Example:** `#TRIGGER {The sun rises} {#TZ}`

### #UNALIAS

**Syntax:** `#UNA aliasname [classname]`

- **Min. abbreviation (DB helpname):** `#UNA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — The alias to be removed
  - p2 `String` — Name of class containing alias.  If blank, search all classes and remove the first found
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Delete the specified alias

**Semantics**

- Deletes the alias irrecoverably.
- With *classname*, only the alias in that class is deleted.
- DB: if the class is blank, all classes are searched and the first match is removed.

**Example:** `#UNA kk`

### #UNBUTTON

**Syntax:** `#UNB number|id`

- **Min. abbreviation (DB helpname):** `#UNB`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` (required) — Button number to be removed
  - p2 `String` — Name of class containing alias.  If blank, search all classes and remove the first found
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Remove a button definition

**Semantics:** Deletes a button by position number or ID.

**Example:** `#UNB 2`

### #UNCLASS

**Syntax:** `#UNC classname`

- **Min. abbreviation (DB helpname):** `#UNC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Name of class to delete
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Remove a class.  Settings assigned to the class are NOT deleted, they are moved to the <None> class.  To delete all settings in a class, see #DELCLASS

**Semantics**

- Deletes the class. Its settings are **moved** to the top level of the window or module (DB: "the <None> class"), not deleted.
- Compare `#DELCLASS`.

### #UNDIR

**Syntax:** `#UND direction [classname]`

- **Min. abbreviation (DB helpname):** `#UND`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — The direction character to remove
  - p2 `String` — Name of class containing alias.  If blank, search all classes and remove the first found
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Remove a direction setting

**Semantics:** Deletes a direction setting, optionally only in the given class.

**Example:** `#UND n`

### #UNEVENT

**Syntax:** `#UNEVENT id`

- **Min. abbreviation (DB helpname):** `#UNE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — ID name of event to remove
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Remove an event id

**Semantics:** Removes the event handler with that ID.

**Notes:** New in v3.

### #UNGAG

**Syntax:** `#UNG`

- **Min. abbreviation (DB helpname):** `#UNG`
- **DB params:** none
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Undo the result of a previous GAG command

**Semantics:** Prevents the current line from being gagged. It undoes an earlier trigger's `#GAG` on the same line.

**Example:** `#TRIGGER {Zugg} {#GAG}` plus `#TRIGGER {tells you} {#UNGAG}` keeps "Zugg tells you".

### #UNKEY

**Syntax:** `#UNK key [classname]`

- **Min. abbreviation (DB helpname):** `#UNK`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — The key to be deleted
  - p2 `String` — Name of class containing alias.  If blank, search all classes and remove the first found
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Delete a macro key definition

**Semantics:** Deletes a macro key.

**Example:** `#UNK <F1>`. The help example writes the key in angle brackets.

### #UNLOAD

**Syntax:** `#UNLOAD name`

- **Min. abbreviation (DB helpname):** `#UNLOAD`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of package to remove
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Remove a package from the current session

**Semantics:** Unloads the named package from memory.

**Example:** `#UNLOAD "English Keypad"`

**Notes:** New in v3.

### #UNLOC

**Syntax:** `#UNLOC name`

- **Min. abbreviation (DB helpname):** `#UNLOC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of location object to remove
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Remove a named location object

**Semantics:** Removes a map location marker from the map and the session.

**Example:** `#UNLOC Dog`

**Notes:** New in v3.

### #UNMENU

**Syntax:** `#UNM menuname [classname]`

- **Min. abbreviation (DB helpname):** `#UNM`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — The caption or number of the menu item to remove
  - p2 `String` — Name of class containing alias.  If blank, search all classes and remove the first found
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Remove a menu item

**Semantics:** Deletes a right-click menu item by caption. DB: by caption or number.

**Example:** `#UNM Kill`

### #UNPATH

**Syntax:** `#UNPATH name`

- **Min. abbreviation (DB helpname):** `#UNPA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of path to remove
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Remove a named path

**Semantics:** Removes a named path.

**Notes:** New in v3.

### #UNPORTAL

**Syntax:** `#UNP portalname`

- **Min. abbreviation (DB helpname):** `#UNP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Name of portal command to remove
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Remove a mapper portal

**Semantics:** Deletes a mapper portal.

**Example:** `#UNP "cast recall"`

### #UNSTYLE

**Syntax:** `#UNSTYLE name`

- **Min. abbreviation (DB helpname):** `#UNSTY`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of style
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Remove a user-defined style

**Semantics:** Removes a user-defined style.

**Notes:** New in v3.

### #UNTAB

**Syntax:** `#UNTA tabword`

- **Min. abbreviation (DB helpname):** `#UNTA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Word to remove
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Remove a tab word

**Semantics:** Deletes a word from the tab-completion list.

**Example:** `#UNTAB zugg`

### #UNTIL

**Syntax:** `#UNTIL (expression) {commands}`

- **Min. abbreviation (DB helpname):** `#UN`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Boolean` (required) — Expression to be tested
  - p2 `Command` (required) — Command(s) to be executed.  <ESC> aborts loop
- **DB flags:** `preexpand=0 full=1 repeat=- app=0 pluginid=-1`
- **DB summary:** Execute commands until an expression is true

**Semantics**

- Executes the commands, then evaluates the expression. It repeats **until** the expression is true (non-zero).
- The body always runs at least once.
- DB: `<ESC>` aborts the loop.

**Example:** `#VAR A 10` then `#UNTIL (@A = 0) {#SHOW @A;#ADD A -1}` counts down 10..1.

**Notes:** Minimum abbreviation `#UN`. `#UNT` is `#UNTRIGGER` (1.2).

**cMUD Compatibility:** cMUD 3.34 tests only the low 32 bits of a whole-number condition (4294967296 is false; VERIFIED). azMUD tests all 64 bits unless `CmudTruth32` is on or the script is in a package that runs as cMUD (language reference §5.1).

### #UNTRIGGER

**Syntax:** `#UNT pattern|id [classname]`

- **Min. abbreviation (DB helpname):** `#UNT`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` (required) — Pattern of trigger to be removed
  - p2 `String` — Name of class containing alias.  If blank, search all classes and remove the first found
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Delete a trigger definition

**Semantics:** Deletes the trigger with that pattern or ID, optionally only in the given class.

**Example:** `#UNT {tells you}`

### #UNVAR

**Syntax:** `#UNV varname [classname]`

- **Min. abbreviation (DB helpname):** `#UNV`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — The variable to be deleted
  - p2 `String` — Name of class containing alias.  If blank, search all classes and remove the first found
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Delete a variable

**Semantics**

- Deletes a variable. With *classname*, only the variable in that class is deleted.
- The name argument **is expanded** (one level), so normally omit `@`. `@b` deletes the variable named by `@b`'s value.

**Examples:** `#UNV tank`. `#VAR a 123;#VAR b a;#UNVAR @b` removes `@a`.

### #UNWAIT

**azMUD extension — not a command in cMUD 3.34.** Its minimum abbreviation is `#UNWAIT` (no shorter form).

**Syntax:** `#UNWAIT`

**Semantics**

- Cancels **every** `#WAIT` currently in progress and abandons the rest of each waiting script — the commands after the `#WAIT` do not run. This is the missing "unwait": an in-flight `#WAIT` cannot otherwise be cut short from another script.
- The wait is skipped (its full delay is not awaited), but the killed script is abandoned just as if it had been stopped: use `#STOP` to target one named/numbered thread, `#ABORT` to stop everything, `#UNWAIT` to stop just the plain `#WAIT`s.
- Only `#WAIT` is affected. `#WAITFOR`, `#WAITSIGNAL`, `#SECTION` and suspended threads keep waiting as before; `#UNWAIT` with no waits in progress is harmless.
- A new `#WAIT` started afterwards works normally.

**Examples:** `#UNWAIT`

**See also:** `#WAIT`, `#STOP`, `#ABORT`, `#SUSPEND`/`#RESUME`.

### #UNWATCH

**No help article (DB only).**

**Syntax:** `#UNW expression` (by DB)

- **Min. abbreviation (DB helpname):** `#UNW`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` (required) — Expression to remove
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Remove an expression from the watch list

**Semantics**

- DB: "Remove an expression from the watch list". This is the debugger Watch List, from zMUD's debugger ("UNWATCH removes an expression from the debugger Watch List").
- The cMUD help's Script Debugger page does not describe a watch list. UNVERIFIED whether it does anything in cMUD 3.34.

### #UPDATE

**Syntax:** `#UPDATE id`

- **Min. abbreviation (DB helpname):** `#UP`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — ID Name of item to update
  - p2 `String` — Optional type of item (button, status, etc)
- **DB flags:** `preexpand=2 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Update a button or status bar item

**Semantics**

- Recalculates and redisplays a button caption or status item, or all such items in a class with that name.
- It is for items that depend on function calls, which do not auto-update.
- DB: an optional 2nd argument gives the type (button, status, ...).

**Notes:** New in v3.

### #URL

**Syntax:** `#URL url`

- **Min. abbreviation (DB helpname):** `#URL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — URL to open
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=1 repeat=- app=0 pluginid=-1`
- **DB summary:** Open a URL in your Web Browser

**Semantics:** Opens the URL in the default web browser.

**Example:** `#URL "http://www.zuggsoft.com/"`

### #VARFUNC

**Syntax:** `#VARF varname {value} [classname]`

- **Min. abbreviation (DB helpname):** `#VARF`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` (required) — Name of the function variable
  - p2 `ExpressionStore` — The expression to store
  - p3 `ClassName` — optional class name
- **DB flags:** `preexpand=0 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Create an inline function stored in a variable

**Semantics**

- Creates an **inline** user function: a variable whose value is an expression, called as `@name(args)`. No `@` in the name.
- Arguments are `%1..%99` or named parameters (`#VARFUNC MySum($a,$b) {$a+$b}`).
- The value's delimiters set the variable's type (cMUD source): `{...}` is a String (expanded) variable, expanded but not evaluated when read as text (`#VARFUNC D {%1+20}`, `@D(2)` is `2+20`; use `%eval` for arithmetic); `"..."` is a literal; `(...)` is a number, evaluated when read; no delimiter is Auto, which is evaluated when read if it looks like an expression (`#VARFUNC B @A+1` reads as 2).
- **Auto variables** (every untyped variable, not just #VARFUNC) are read by cMUD's rule: numbers and plain text are used as they are; text starting with `@ % ( - { &` is evaluated (unless it is a record); a number followed by an operator (`5-3`, `100/@temp`) is evaluated; other text holding `@` or `%` is expanded.

**Examples:** `#VARFUNC fact {%if(%1<=1,1,%1*@fact(%eval(%1-1)))}`, then `#EVAL @fact(5)` gives 120 and `#SHOW @fact(5)` gives `5*4*3*2*1`.

**Notes:** New in cMUD 2.0. It is **the zMUD `#FUNCTION` command renamed**, so imported zMUD `#FUNC` definitions map here. Lua returns the Var object.

### #VARIABLE

**Syntax:** `#VA varname value [defaultval classname]`

Alternatives: `varname = value`, `varname := value`.

- **Min. abbreviation (DB helpname):** `#VA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `VarName` — Name of variable
  - p2 `Expression` — Value to assign
  - p3 `Expression` — Default value of variable
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Assign a value to a variable

**Semantics**

- Assigns *value* to the variable. Omit `@` from the name.
- **The value is evaluated as an expression** in cMUD:
  - `#VAR b @a+1` stores 3.
  - `{@a+1}` stores the expanded string `2+1` (Expanded String type).
  - `"@a+1"` stores the literal `@a+1` (Literal String type).
  - `(@a+1)` stores 3.
  - Bare and parenthesized values are Auto-typed.
- *defaultval* is the value restored at load or `#RESET`. `_nodef` or omitting it means no default.
- *classname* is the class to create the variable in. Class `0` means no class, as in `#CLASS 0`.
- An argument that is only an operator does not compile, so the line does not run: `#VAR zr 1 = yes`, `#VAR zr not 1`, `#VAR zr 0 || 3` (VERIFIED in cMUD 3.34; `#VAR zr 1 > 9` and `#VAR zr 1 && 2` set `zr` to 1).
- Extra words after a bare value are these arguments, not part of the value: `#VAR zr 1 and 0` sets `zr` to 1 (default `and`, class `0`), and `#VAR zr2 hello world foo` sets `zr2` to `hello` and creates class `foo` (VERIFIED in cMUD 3.34).
- A function call as the bare value keeps the spaces of its unquoted arguments: `#VAR zr %upper(a b)` is `A B`, where `zr = %upper(a b)` is `AB` (VERIFIED; language reference §4).
- With no arguments, all variables are listed. With only a name, its value is shown; v3 shows the JSON form for lists and tables.
- **Existing-variable search:** `#VAR` modifies an existing variable of that name, found by search, rather than creating a new one. `#VAR ./name value` (or `#NEWVAR`) forces creation in the current class.
- **Class paths in names:**
  - `class1/varname` targets a class.
  - `./name` is the current class.
  - `/name` is the root class. This is **reversed from zMUD**, where `./` was root and `/` was current.
- **Indirection:** a name beginning with `@` is expanded. `#VA @simple def` sets the variable whose name is the value of `@simple`.
- **Locals:** `#VA $name cool` sets local `$name`. `#VA %eval($name) cool` sets the global whose name is `$name`'s value.
- Variable types: Auto, Integer, Expanded string, Literal string, String list, Database variable, Array, Floating point, COM object. Set them with `%vartype` or the editor.

**Examples:** `#VA coins 1000`, `coins = 1000`, `#VA people john mary joseph` (value john, default mary, class joseph), `#VA people {john mary joseph}`

**Notes**

- **zMUD compatibility:** zMUD `#VAR` expanded but did **not** evaluate (`#VAR b @a+1` stored `2+1`). Scripts that relied on that need `{}`.
- zMUD's `[expr]` and `<expr>` are gone.
- `@name = value` assignment is invalid in cMUD.
- `#GVAR`/`#GVARIABLE` do not exist.
- Lua returns the Var object.

**cMUD Compatibility:** in cMUD 3.34 a braced argument that lists a key or item reference (`{X|@t.hp}`) also adds the other items to that member (VERIFIED with #WRITE, #SHOW and assignments). azMUD does so only when `CmudListInPlace` is on or the script is in a package that runs as cMUD (language reference §5.2).

**cMUD Compatibility:** cMUD 3.34 expands a stored function result again and trims its end (`#VAR zr %upper("@zv")` stores `@zv`'s value; VERIFIED). azMUD stores the result as returned unless `CmudReexpandResults` is on or the script is in a package that runs as cMUD (language reference §5.2).

### #VERBATIM

**Syntax:** `#VERB [value]`

- **Min. abbreviation (DB helpname):** `#VERB`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — 0 to disable parsing, 1 to enable parsing.  If missing, parsing is toggled
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Toggle the parsing flag

**Semantics:** Toggles command-line parsing (Options > Parse). A *value* sets it: non-zero means parsing on.

### #VERSION

**Syntax:** `#VE`

- **Min. abbreviation (DB helpname):** `#VE`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Display the current zMUD version

**Semantics:** Displays the cMUD version and date. `%version` returns it numerically (v5.30 gives 530).

### #VIEW

**Syntax:** `#VIEW Viewname [SortOrder Columns]` or `#VIEW [SupressOutput]`

- **Min. abbreviation (DB helpname):** `#VI`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Name of View|database.  Use a new name to define a new view.  Or, when refreshing the view, set this to 1 to prevent display of result
  - p2 `String` — String list of field sort order.  A minus in front of the field name reverses order.  A Null list unsorts the view
  - p3 `String` — String list of fields to display in view.  Null list causes all fields to be included.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Select a database view.  If no parameters are given, the current view is refreshed displayed in the MUD window (in this case, set the first parameter to 1 to prevent the display)

**Semantics**

- Modifies or creates a database view. The name matches by **prefix** (`Weap` matches `Weapons`).
  - *SortOrder* is a string list of columns. A leading `-` reverses a column. A score formula may be included. A lone `-` removes all sorting.
  - *Columns* is a string list of displayed columns.
- **Second form:** re-sorts and re-filters the current view, and displays it unless *SupressOutput* is non-zero.

**Examples:** `#VIEW Weapons {-Hit|Name}`, `#VIEW NewView {Name} {Name|Hit|Dam|Damage}`, `#VIEW Weapons %literal(&Hit+&Dam)`, `#VIEW`, `#VIEW 1`

### #WAIT

**Syntax:** `#WA time`

- **Min. abbreviation (DB helpname):** `#WA`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — Number of milliseconds to delay.  If omitted, the delay is until the next buffer is received from the MUD.
- **DB flags:** `preexpand=4 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Wait a specified time until finishing the execution of the current line.

**Semantics**

- Suspends the **current thread** for *time* milliseconds, then continues.
- **Threading:** "Any script containing the #WAIT command (or any of the new similar commands, such as #WAITSIGNAL and #WAITFOR) will execute in a new thread." The remainder runs in parallel with other scripts, so protect shared state with `#SECTION`.
- `#WAIT` with no parameter "will still cause the script to run in a new thread but without causing any waiting."
- Prefer `#ALARM` to avoid thread-synchronization issues.
- If a trigger without "Trigger on Trigger" (`notrig`) uses `#WAIT`, other triggers stay disabled during the wait while MUD text still arrives.

**Examples:** `#WA 2000;kill citizen`, `#LOOP 10 {kill %{i}.bear;#WAIT 5000}`

**Notes**

- **zMUD compatibility:** zMUD's `#WAIT` used a message loop and misbehaved when several waits were active. The DB text still has zMUD's meaning for no argument ("If omitted, the delay is until the next buffer is received from the MUD"), which conflicts with the cMUD help. Follow the help.
- Two triggers that both `#WAIT` and then assign the same variable have nondeterministic ordering.
- azMUD adds `#UNWAIT` to cancel in-progress `#WAIT`s from another script (the rest of each waiting script is abandoned).

### #WAITFOR

**Syntax:** `#WAITFOR {pattern} [timeout {match-commands} {timeout-commands}]`

- **Min. abbreviation (DB helpname):** `#WAITFOR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Pattern` (required) — Pattern of text from the MUD
  - p2 `Expression` — Optional timeout in milliseconds.  If pattern is not received within this time, the rest of the script will abort.  If not specified, wait forever.
  - p3 `Command` — Optional commands to execute when pattern is matched.  The 4th argument is the optional commands to execute when a timeout occurs.
- **DB flags:** `preexpand=4 full=0 repeat=3 app=0 pluginid=0`
- **DB summary:** Wait for the specified pattern to be recieved from the MUD.

**Semantics**

- Suspends the current thread until a server line matches the pattern.
  - *timeout* is in milliseconds.
  - When the pattern is received, the optional *match-commands* run. If they are omitted, the script continues with the next statement.
  - On timeout, the optional *timeout-commands* run. If they are omitted, **the rest of the script is aborted**.
- The help recommends triggers for complex cases.

**Examples:** `#WAITFOR {^Username:};#CHAR;#WAITFOR {^Password:} 1000;#PW`, `#WAITFOR {The Temple Square} 3000 {#RECALL} {#SAY Recall failed!}`

**Notes:** New in cMUD.

### #WAITSIGNAL

**Syntax:** `#WAITSIG signal [timeout {match-commands} {timeout-commands}]`

- **Min. abbreviation (DB helpname):** `#WAITSIG`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of signal to wait for.
  - p2 `Expression` — Optional timeout in milliseconds.  If signal is not fired within this time, the rest of the script will abort.  If not specified, wait forever.
  - p3 `Command` — Optional commands to execute when pattern is matched.  The 4th argument is the optional commands to execute when a timeout occurs.
- **DB flags:** `preexpand=4 full=0 repeat=3 app=0 pluginid=0`
- **DB summary:** Wait for a signal to be set by the #SIGNAL command in another thread.

**Semantics:** Suspends until `#SIGNAL` fires *signal*. Timeout, match, and timeout-commands behave as for `#WAITFOR`.

**Notes:** New in cMUD.

### #WAITTHREAD

**Syntax:** `#WAITTH threadid [flag] [timeout]`

- **Min. abbreviation (DB helpname):** `#WAITTH`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name or ID of the thread to wait on.
  - p2 `String` — If equal to suspend, then wait for the thread to be suspended.  If equal to finish or omitted, then wait for the thread to finish.
  - p3 `Expression` — Optional timeout value in ms.  If omitted, it waits forever.  If the timeout expires, the rest of the thread script is skipped.
- **DB flags:** `preexpand=4 full=0 repeat=0 app=0 pluginid=0`
- **DB summary:** Wait for another thread to suspend or terminate

**Semantics**

- Suspends until thread *threadid* (name or numeric ID) finishes. With *flag* `finish` (or omitted) it waits for the thread to finish; with `suspend` it waits for the thread to suspend.
- On timeout, the rest of the script is aborted.

**Notes:** New in cMUD. The help's New Commands list misspells it "#WAITHREAD".

### #WALK

**Syntax:** `#WAL vNum [zoneName]`

- **Min. abbreviation (DB helpname):** `#WAL`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Name` (required) — Name (ID) of room to walk to, or room number.
  - p2 `String` — Name of zone.  If omitted, look in current zone first.  If -1, ONLY look in current zone.
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Walk to the specified room on the current map

**Semantics**

- Speedwalks to the room (short name or number) on the map.
- *zoneName* `-1` means only the current zone is checked. DB: if omitted, the current zone is looked in first.
- v3: `:locname` walks to a location marker (`#WALK :Party`).
- `OnWalkEnd` and `OnRoomWalk` events fire.
- azMUD: a room marked "Pause when speedwalking" (Room Properties › Other) on the way pauses the walk there: `onWalkPause` (the room, the destination) is raised and `%walkactive` is 0 until `#STEP` (or Resume in the map's queue, or `%walkactive(1)`) goes on, raising `onWalkResume` (the destination). The destination itself never pauses.
- azMUD: a path through a maze (rooms marked Maze) stops at the maze (Map Preferences › Speedwalking › Walks stop at a maze: in its first room, or before entering it), raises `onWalkMaze` (the destination) instead of `onWalkEnd`, and goes on to the destination once the player is out of the maze (`onWalkResume`); `#STEP` goes on at once, from wherever the mapper has you. `#STOP` or another walk forgets it.

**Example:** `#WALK temple`

### #WATCH

**No help article (DB only).**

**Syntax:** `#WAT expression` (by DB)

- **Min. abbreviation (DB helpname):** `#WAT`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Literal` (required) — Expression to add to list
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Add an expression to the debugger Watch list

**Semantics**

- DB: "Add an expression to the debugger Watch list". This comes from zMUD's debugger ("WATCH adds an expression to the debugger Watch List").
- The cMUD Script Debugger page does not mention a watch list. UNVERIFIED whether it is functional in 3.34.

### #WHILE

**Syntax:** `#WH (expression) {commands}`

- **Min. abbreviation (DB helpname):** `#WH`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Boolean` (required) — Expression to be tested
  - p2 `Command` (required) — Commands to be executed while the expression is true.  <ESC> aborts loop
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Perform commands while an expression is true.

**Semantics**

- Evaluates the expression before each iteration and runs the commands while it is true (non-zero).
- DB: `<ESC>` aborts the loop.

**Example:** `#WHILE (@A <> 0) {#SHOW @A;#ADD A -1}`

**cMUD Compatibility:** cMUD 3.34 tests only the low 32 bits of a whole-number condition (4294967296 is false; VERIFIED). azMUD tests all 64 bits unless `CmudTruth32` is on or the script is in a package that runs as cMUD (language reference §5.1).

### #WINDOW

**Syntax:** `#WIN name [string]`

- **Min. abbreviation (DB helpname):** `#WIN`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `WindowName` (required) — The name of the window to send text to (window is create as needed)
  - p2 `String` — String to send to the window.  If not specified, the window is simply opened.
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Send a string to a specified window.  If the window with the given name doesn't exist, it is created.  The string to send is optional, and if missing, the window is just created.

**Semantics**

- Creates the named window if it does not exist.
- If text is given, the text is displayed in it. It is not executed, and keyboard focus stays in the current window.
- The Multiplaying page also says `#WINDOW name` switches to an existing window. UNVERIFIED whether it changes focus.
- The name may come from a variable; this is the cMUD replacement for zMUD variable window names in `name:` syntax.

**Examples:** `#WIN tell`, `#FORALL @eqlist {#WIN status %i}`, `#WINDOW Zugg "Hello Zugg"`

### #WITHLOC

**Syntax:** `#WITHLOC location {commands}`

- **Min. abbreviation (DB helpname):** `#WITHLOC`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Name of location to use
  - p2 `Command` — Commands to execute.  If omitted then this just sets the current location as with the #location command.
- **DB flags:** `preexpand=0 full=0 repeat=0 app=1 pluginid=0`
- **DB summary:** Executes given commands from a different map location

**Semantics**

- Runs the commands with the given map location as the scripting location. `%roomXXX` functions and mapper commands such as `#TELEPORT` use it.
- DB: without commands, it just sets the current location, as `#LOCATION` does.

**Example:** `#WITHLOC Dog {#TELEPORT 123;#SHOW %roomname()}`

**Notes:** New in v3.

### #WIZLIST

**Syntax:** `#WI`

- **Min. abbreviation (DB helpname):** `#WI`
- **DB params:** none
- **DB flags:** `preexpand=2 full=0 repeat=- app=1 pluginid=-1`
- **DB summary:** Display the zMUD wizards

**Semantics:** Displays the cMUD credits.

### #WRAP

**Syntax:** `#WR [column]`

- **Min. abbreviation (DB helpname):** `#WR`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `Expression` — Column to wrap at.  If omitted, the wrap is set for the width of the current window
- **DB flags:** `preexpand=0 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Set word wrap

**Semantics**

- Toggles auto word-wrap.
- With *column*, wraps at that column.
- DB: an omitted column means the window width.

### #WRITE

**Syntax:** `#WRI filenum value [recnum]`

- **Min. abbreviation (DB helpname):** `#WRI`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `FileNumber` (required) — The file to be written to
  - p2 `String` (required) — The string value to be written
  - p3 `Expression` — The record or line number.  If omitted, the string is appended to the file.  Note that for file numbers 1-5, the value is always appended
- **DB flags:** `preexpand=2 full=0 repeat=- app=0 pluginid=-1`
- **DB summary:** Write a record to a file

**Semantics**

- Slots 1-5 (text): the value is **appended**; *recnum* is ignored.
- Slots 6-10 (structured): the value is written to record *recnum*. 0 or omitted appends.

**Examples:** `#FILE 1 log.txt;#WRI 1 {logged onto Dark Castle}`, `#FILE 6 rec.fil;#WRI 6 {this is record 3} 3`

**cMUD Compatibility:** in cMUD 3.34 a braced argument that lists a key or item reference (`{X|@t.hp}`) also adds the other items to that member (VERIFIED with #WRITE, #SHOW and assignments). azMUD does so only when `CmudListInPlace` is on or the script is in a package that runs as cMUD (language reference §5.2).

### #WRITELOG

**Syntax:** `#WRITELOG [text]`

- **Min. abbreviation (DB helpname):** `#WRITELOG`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` — Text to write
  - p2 `String`
  - p3 `String`
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=0`
- **DB summary:** Write a line to the log file

**Semantics:** Writes a line of text to the current log file.

**Example:** `#WRITELOG "This is a test"`

**Notes:** Not in the zMUD 7 command list; a cMUD addition.

### #YESNO

**Syntax:** `#YE question {commands} [{commands}]`

- **Min. abbreviation (DB helpname):** `#YE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Question to be displayed in dialog
  - p2 `StringStore` — Caption:Command where Caption is the title of the button, and Command is the command to execute. Yes is default caption
  - p3 `StringStore` — Caption:Command of second button. If Caption is omitted, No is used.
- **DB flags:** `preexpand=2 full=0 repeat=3 app=0 pluginid=-1`
- **DB summary:** Display a dialog with a Yes/No button.  Execute the Yes or No command.  If multiple buttons are used, execute the command corresponding to the button pressed.  Caption starting with * is default button (Yes is normal default).

**Semantics**

- Shows a Yes/No dialog.
  - Yes runs the first command block, No runs the second, and Escape runs neither.
  - **Custom buttons:** `{Caption:command}`, any number of them. A leading `*` on a caption marks the default button (Yes is the normal default).
- Local variables cannot be used directly in the command blocks, because `#YESNO` predates locals. Use `%yesno()` with `#IF`.

**Examples**

- `#YESNO "Do you want to sac the corpse?" {sac corpse}`
- `#YESNO "Where to you want to go today?" {Temple:.temple} {Guild:.guild} {*Microsoft:#URL http://www.microsoft.com}`
- `#if (%yesno("Yes or no?")) {$tmp = 1} {$tmp = 2}`

### #ZONE

**No help article (DB only).**

**Syntax:** `#ZONE name` (by DB)

- **Min. abbreviation (DB helpname):** `#ZONE`
- **DB params** (kinds per section 1.6; only the first three are described in the DB):
  - p1 `String` (required) — Zone name
- **DB flags:** `preexpand=2 full=1 repeat=0 app=0 pluginid=0`
- **DB summary:** Switch to the named zone.  If the name doesnt exist, create the zone and switch to it.

**Semantics**

- DB: "Switch to the named zone. If the name doesnt exist, create the zone and switch to it."
- It is an automapper zone command. It is not listed in the Automapper category page.

### #nnn

**Repeat prefix. Help article "Repeating Commands"; not in the DB command table.**

**Syntax:** `#number command`

**Semantics**

- Sends or executes *command* *number* times.
  - *number* must be a **constant**. For variables or expressions, use `#LOOP` or `#REPEAT`.
  - The counter is in `%repeatnum`, which `%i` also returns.
- The `#REPEAT` article also shows `#nnn {commands}` with a brace block.

**Examples:** `#10 kill mound`, `#5 #MSS {test}`

**Notes:** Parse it as `#` followed by digits, then a single command. UNVERIFIED whether the rest of a `;`-separated line belongs to the repeated command. The most natural reading: the command extends to the next separator, and `{}` groups multiple commands.

---

## 4. zMUD compatibility notes affecting commands

This is a summary of the cMUD help's "Changes for zMUD users" articles, plus the zMUD 7 command summary where it matters for imported scripts. The goal of cMUD was "as compatible with zMUD as possible", but with "a stricter script syntax". Imported `.MUD` settings are converted to `.pkg`, and the Package Editor's Compatibility Report flags problems. cMUD cannot import zMUD *text* exports.

**Commands removed or renamed**

- `#GALIAS` and `#GVAR`/`#GVARIABLE` (global alias/variable) do not exist. Packages replace them.
- zMUD `#FUNCTION`/`#FUNC` (inline expression function) is renamed `#VARFUNC`. cMUD `#FUNCTION` creates a script function that needs `#RETURN`/`#RESULT`.
- zMUD `#SEND` did not echo. cMUD `#SEND` echoes and is processed like typed input. `#SENDRAW` provides the old behaviour.
- zMUD `#BREAK` was a debugger breakpoint. cMUD `#BREAK` exits a loop.
- zMUD `#WATCH`/`#UNWATCH` (debugger watch list) still exist in the DB but are undocumented in cMUD.
- `#DEBUG` (raw/trace file logging) was renamed `#DEBUGFILE` in cMUD 2.11. `#DEBUG` is now the Script Debugger command.
- `#PRIORITY` is accepted, but its "don't process MUD input" effect is ignored: cMUD never processes incoming text during script execution. The enclosed commands still run.
- `#FTP` and `#PLUGIN` are documented but "Not currently implemented in CMUD".
- The Paths introduction mentions `#REVERSE`. The command is `#RETRACE` (`#RE`), or the `..path` shortcut.

**Changed command semantics**

- **`#VAR` evaluates expressions.** `#VAR b @a+1` stores 3; zMUD stored `2+1`. Use `{}` for expand-only and `""` for literal. `#MATH` is unchanged.
- **Aliases no longer auto-append** unused arguments. Use `%params`, or the per-alias "Auto Append" option, which is on for imported zMUD aliases.
- **`#GAG` in `#ONINPUT`** only suppresses the echo. Use `#NOINPUT` to stop sending.
- **`#T+`/`#T-` never create classes.** `#CLASS` always creates. `#CLASS name 1` creates and enables without changing the current class. `#CLASS name` sets the default class.
- **`#MENU {path}`:** many menu captions moved. Use `#CMD Name`.
- **`#WAIT`** now suspends a real thread, and the whole script containing it runs in a new thread. This affects ordering of shared-variable updates; use `#SECTION` or `#ALARM`. In zMUD, `#WAIT` without an argument waited for the next line (zMUD manual: "delay further processing until next line is received"). In cMUD it just forces a thread with no delay.
- **`#PLAY`:** multiple files can play simultaneously in cMUD.
- **`%btncol`** colour argument order is reversed when both colours are given (a function, but it affects button-related scripts).

**Syntax changes that affect command arguments**

- **`[]` and `<>` removed.** zMUD immediate evaluation `[expr]` and immediate expansion `<expr>` are not supported.
  - Remove them, or use `()` or local variables: `$spell="heal";#ALIAS $spell {cast $spell}`.
  - Because `<` and `>` are no longer special, MXP tags in `#SAY`/`#SHOW` no longer need `~<`.
- **`@@var` removed; `%%1` changed meaning.** `%%1` now reaches one parameter level up (section 1.4). Named parameters `name($p)` and locals are clearer.
- **`%1..%99` are runtime references,** not text substitution. Do not wrap them in `""`, where they would not expand. `{}` and `""` "protection" of arguments is unnecessary.
- **`|` and `&` are no longer OR and AND.** Use `||`/`OR` and `&&`/`AND`.
- **Class path specifiers are reversed.** `./name` is the current class and `/name` is the root class (zMUD: `./` root, `/` current).
  - Caveat: the "Introduction to Classes" page says `"/Class2"` refers to a subclass of the *current* class. That contradicts this change note. UNVERIFIED; follow the change note for variable-name paths.
- **`@VarName = value` is an error.** Write `VarName = value`.
- **Lines must start with a command.** A zMUD body such as `#forall @list {%i}` no longer sends the item. Use `#exec %i`, `#send`, `#sendraw`, or `#call`.
- **Multiplaying.**
  - zMUD's `:` to all windows, window numbers, and partial or variable window names in `name:cmd` are not supported. Use `#ALL`, `#WINDOW`, and `#EXECWIN`.
  - Caveat: the "Introduction to Multiplaying" page still describes `*` for all windows, unique-prefix window names, and comma lists (`z,a:hi`), plus `:name:` and `::`. That conflicts with the change note. UNVERIFIED; the change note is the more specific statement.
- **Special aliases** (`atconnect`, `atexit`, ...) are replaced by events (`onConnect`, ...; see `#EVENT`).
- **Numbers.** Integers are 64-bit and floats are double precision, which affects `#ADD`, `#MATH`, and so on.
- **`%lastcom`** is set only by text sent to the MUD. Use `%lastinput` for the last command line.
- **Tab completion.** Tab searches the output window and the dictionary; Shift+Tab searches the output window only.

**Commands new in cMUD (not in zMUD)**

- Per the help's "New Commands" list (cMUD 1.x/2.x):
  - Flow control: `#SWITCH`, `#BREAK` (as loop control), `#CONTINUE`, `#EXIT`
  - Variables and settings: `#LOCAL`, `#NEWVAR`, `#MODULE`, `#SORT`, `#NOSAVE`
  - Events: `#EVENT`, `#RAISEEVENT`
  - Threads: `#THREAD`, `#WAITFOR`, `#WAITTHREAD`, `#WAITSIGNAL`, `#SIGNAL`, `#SECTION`
  - Functions: `#FUNCTION` (new meaning), `#RESULT`, `#RETURN`, `#VARFUNC`
  - Other: `#CMD`, `#LUA`, `#SENDRAW`, `#SENDSB`, `#GAGSPACE`, `#SAYADD`, `#DEBUG`, `#EXECWIN`
- Per "Whats new in v3 / New commands": `#HISTLOAD`, `#HISTSAVE`, `#LOCATION`, `#SENDGMCP`, `#SHOWTABLE`, `#SQLCLOSE`, `#SQLDB`, `#STYLE`, `#TEMPVAR`, `#TRACK`, `#UNEVENT`, `#UNLOAD`, `#UNLOC`, `#UNPATH`, `#UNSTYLE`, `#UPDATE`, `#WITHLOC`.
- Also absent from the zMUD 7 command summary, but not listed as new by the help: `#FIRE`, `#PRINT`, `#WRITELOG`, `#GAGLOG`, `#NOINPUT`, `#DEBUGFILE`, `#PUEBLO`, `#QUEUE`, and DB-only `#ZONE`, `#DUMP`, `#EXPAND`, `#TEST`. The DB marks most of them `pluginid=0`, as it does the known-new commands.

---

## 5. Appendix: DB and help discrepancies worth knowing

These are cases where the syntax-checker DB, which still carries zMUD-era text, disagrees with or extends the cMUD help. Help wording is authoritative for cMUD 3.34.

| Command | DB says | Help says |
|---|---|---|
| `#ADD` | string variable: value appended | non-numeric amount is an error |
| `#CAPTURE` | count `0` captures a block ending at a blank line | (not mentioned) |
| `#CLR` | clears screen **and empties scrollback**; optional window arg | scrollback unaffected |
| `#CONDITION` | optional state-number argument after the id | (not mentioned) |
| `#DEFAULT` | 8-char string (zMUD order) | 11-char string; "must be enclosed in quotes" but example uses `{}` |
| `#OK` | p1=1 means continue after pause/stop | `#OK 1` takes the next step without waiting for the prompt |
| `#REGEX` | pattern `Literal` "(not expanded)" | pattern "expanded for @var variable references" |
| `#SAVE` | optional filename (zMUD "MUD file") | no argument; saves `.pkg` and `.xly` |
| `#SESSION` | p3 present means use current window | (not mentioned) |
| `#SET` | state `-1` means current state; all args required | id and value optional |
| `#TAB` | p2 = tab word value, p3 = class | `#TA word class` |
| `#WAIT` | no arg means wait for next MUD buffer (zMUD) | no arg means start a new thread, no delay |
| `#BUTTON` | p2 = on/off/toggle state for triggering | (not mentioned) |
| `#MODULE` | 2nd arg enables/disables; no arg lists modules | name only |
| `#SIGNAL` | no args lists signals | (not mentioned) |
| `#WITHLOC` | commands optional | commands shown as required |
| `#LOOK` | optional look command argument | no arguments |
| `#MAKEROOM`, `#DESCRIBE`, `#SENDGMCP` | p1/p2 marked required | help shows optional/no-arg forms |

---

## 6. azMUD extensions

Commands azMUD adds; cMUD 3.34 does not have them.

### #CLAUDE

**Syntax:** `#CLAUDE [text]`

- **Min. abbreviation:** `#CLAUDE`
- **Params:** p1 `String` (optional) — a message for Claude

**Semantics**

- Brings the Claude assistant's pane to the front, with the keyboard in its message box. With *text*, sends it to Claude as the next message of the conversation (while Claude is still answering, it waits in the message box).
- Needs the Claude Code command-line tool (`claude`). Without it, the command prints that Claude is not available and does nothing.
- It only opens the conversation. Whatever Claude then wants to send to the MUD or run in the session (an alias, a macro, a script…) still waits for the user's Allow in the pane; a script calling `#CLAUDE` cannot approve anything.

**Examples:** `#CLAUDE`, `#CLAUDE write a trigger that eats bread when I'm hungry`

### #RUN

**Syntax:** `#RUN roomkey [zone]` or `#RUN path`

- **Min. abbreviation:** `#RUN`
- **Params:** p1 `Name` — a room (as `#WALK`) or a speedwalk path; p2 `String` (optional) — the zone

**Semantics**

- As `#WALK`, but the path goes to the MUD with its own speedwalk command: the session's run command (Map Preferences › Speedwalking, the mapper configuration wizard, or Preferences › Scripting › General Scripting › Speedwalk run command), e.g. `run` makes `#RUN temple` send `run 3en`. Runs of two or more directions go as one command; doors, portals and other commands are sent between them as themselves.
- `%1` in the run command marks where the path goes (`#%1` sends `#3en`); without it the path follows a space.
- A path that is not a room (`#RUN 2n3s6e`, or a stored path's name) is sent the same way.
- Without a run command it is `#WALK` (for a path: a speedwalk, a line per step). `#WALK` and speedwalks (`.2n3e`) never use the run command.
- The mapper follows every step, as with `#WALK`, and a maze on the way stops the run as it stops `#WALK` (the walk goes on with `#RUN` once the player is out). In Slow walk mode `#RUN` walks as a Safe walk when a run command is set (the MUD walks the whole run at once).

**Examples:** `#RUN temple`, `#RUN 2n3s6e`

### #ROOMKIND

**Syntax:** `#ROOMKIND [name [color] [number]]`

- **Min. abbreviation:** `#ROOMKIND`
- **Params:** p1 `String` (optional) — the room type's name; p2 `String` (optional) — its fill colour (a name, `#RRGGBB` or a number); p3 `Expression` (optional) — its number

**Semantics**

- Adds a room type to the map (`KindTbl`), or changes the one of that name: its colour, and with a number, its number (the type's rooms move with it). A number already used, or below 1, is refused (0 is the default type). Without a number a new type gets the next free one.
- With no arguments, lists the map's types (number: name).
- Changing types needs Edit map, as every change to the map does. Edit › Room Types is the same in a dialog; `%roomkinds()`, `%roomkindname`, `%roomkindnum`, `%roomkindcolor` and `%roomkinddesc` read and change them.

**Examples:** `#ROOMKIND shop red 64`, `#ROOMKIND inside`

### #UNROOMKIND

**Syntax:** `#UNROOMKIND type`

- **Min. abbreviation:** `#UNROOMKIND`
- **Params:** p1 `String` — the room type, by number or name

**Semantics**

- Removes the room type; its rooms become type 0. Type 0 cannot be removed. Needs Edit map.

**Example:** `#UNROOMKIND shop`

### #CSLOAD

**Syntax:** `#CSLOAD <dll-path> [alias]`

- **Min. abbreviation:** `#CSLOAD`
- **Params:** p1 `String` — path of the DLL; p2 `String` (optional) — alias (defaults to the file name without `.dll`)

**Semantics**

- Loads an external C# DLL into the current session and creates an instance of every public class in it that implements `IAzMudPlugin` and has a parameterless constructor. See [`docs/guide/csharp-plugins.md`](../guide/csharp-plugins.md) for the SDK and the security model.
- Relative paths are resolved from the application folder, then from its `plugins/` subfolder, then from the current directory.
- Loading the same path under the same alias twice is a no-op; a different path under an existing alias is refused until `#CSUNLOAD`.
- Plugins register functions that are called with `%cs("name", args...)`. Plugins can also push zScript events with `IAzMudApi.RaiseEvent`.
- This command reports success or failure in the session output; a bad path or a DLL without plugin classes does not load anything.

**Examples:** `#CSLOAD plugins/qq.dll`, `#CSLOAD C:/my plugins/py.dll py`

### #CSUNLOAD

**Syntax:** `#CSUNLOAD <alias>`

- **Min. abbreviation:** `#CSUNLOAD`
- **Params:** p1 `String` — the alias used by `#CSLOAD`

**Semantics**

- Calls `Shutdown()` on every plugin instance in that DLL, removes all of its registered `%cs` functions and unloads its load context. Session shutdown does the same for every loaded DLL.

**Example:** `#CSUNLOAD qq`

### #CSLIST

**Syntax:** `#CSLIST`

- **Min. abbreviation:** `#CSLIST`
- **Params:** none

**Semantics**

- Lists the aliases of the DLLs currently loaded in this session.

**Example:** `#CSLIST`

