# zScript Function and Predefined Variable Reference (cMUD 3.34)

Reference for implementers of a cMUD-compatible zScript interpreter. It covers every built-in `%function`, every predefined `%variable`, and how function arguments are handled.

**Sources.** Everything here comes from the offline help database in the official cMUD 3.34 installer (function articles, general articles, and the "Changes for zMUD users" and "Whats new in v3" sections) and from cMUD's internal syntax table (`commanddb`, the `kind=2` rows, plus the parameter-kind table). The zMUD 7 manual was used only to find zMUD functions or variables that cMUD lacks. When this document says "the help", it means the cMUD 3.34 help. "DB" means the `commanddb` syntax table.

**Conventions.**

- Syntax lines are copied from the help. The help marks optional arguments in italics, which the extraction turned into `_underscores_`. The extraction often put the underscores in the wrong place, so `%case(n,s1_,s2,s3..._)` really means that `s1, s2, s3...` are optional. Use the **DB params** line (required/optional) together with the prose to find out which arguments are optional.
- `UNVERIFIED:` marks anything the help does not state outright: inferences, contradictions between sources, and behaviour an implementer has to decide.
- Tags: **[v3]** marks a function listed under "Whats new in v3 / New functions". **[new in cMUD]** marks a function listed under "Changes for zMUD users / New Functions", which means it did not exist in zMUD. **[zMUD compat]** and **[deprecated]** are used only when the help itself says so.
- "True" and "false" mean 1 and 0 unless stated otherwise. The expression constants are `true` = 1 and `false` = 0; cMUD 3.34 has no `yes`/`no`/`on`/`off` constants (language reference §5.1).

**Contents.**
1. Function call syntax: built-in calls, argument parsing, user-defined functions, parameter kinds, DB columns
2. Predefined variables
3. Category index
4. Alphabetical function reference (all 231 DB functions)
5. zMUD compatibility notes affecting functions
6. Summary of notable ambiguities

---

## 1. Function call syntax

### 1.1 Built-in functions

- **Prefix character.** A built-in function name starts with the *Parameter Char*, which defaults to `%`. The help describes it as the "Character used to start a CMUD function or alias parameter number". Users can change the special characters in Preferences > Special Characters, but "These changes only effect the scripts entered on the command line. Stored scripts should always use the default values." `%char()` can be used to translate the special characters (`#;:@%!.>&/`) to their current values if they have been changed.
- **Arguments.** Arguments go inside parentheses, separated by commas: `%copy("abcdef",2,3)`. The same form is used everywhere in the help.
- **No-argument calls.** The parentheses may be left off when no arguments are passed. The help uses both forms: `%numparam()` / `%numparam`, `%roomdesc()`, `%params`, `%exp`, `%inwalk`, `%ddeclose`, `%walkroom`, `%nextdir`, `%mapfilter` (in `#ECHO %mapfilter`), `%maplocked`, `%charcomment` (in `#SHOW %charcomment`), `%numrooms`, `%numzones`, `%zonenum()`.
- **Predefined variables with the same name as a function.** Predefined variables also start with `%`. The help says: "They are very similar to functions (which also start with %) except that the system variables do not take any arguments and never have parenthesis after them. For example, the %char system-variable contains your character name ... This is very different than the %char function which returns an ascii character value." The names that are both a predefined variable and a function are `%char`, `%class`, `%line`, `%null`, `%trigger` and `%window`. So `%name(` is a function call, and a bare `%name` is the predefined variable when one exists by that name.
  - UNVERIFIED: whether a bare `%name` with no predefined variable of that name (such as `%numparam`) is always a zero-argument function call. The help examples imply that it is.
  - UNVERIFIED: how `%name()` with empty parentheses resolves for the six clashing names. The help shows only `%char(10)` (the function) and bare `%char` (the variable). Treating `(` as always meaning a function call is consistent with every example.
- **Nesting.** Calls can be nested to any depth. Examples: `%case(%random(1,4),"Hi","Hello","Hiya","Hail")`, `%comget(%comget(InBox,"Items"),"Count")`, `%mapfilter(%concat("ZoneID = ",%zonenum()))`, `%dbkey(@dbvar, %isvalue(@dbvar,"Dwarf"))`.
- **Results inside text.** When a command argument is expanded, each function call is replaced by its result right where it appears, with no separator added: `#SHOW %ansi(high,red)Hello %ansi(blink,blue,white)World`, `#SHOW |%trim(@row)|`, `#SHOW hours:%eval(@seconds/3600) mins:%mod(@seconds/60,60)`, `#SHOW ID:%alarm(example) Pattern:%alarm("+3")`.
- **Calling for side effects.** Use `#CALL %func(...)` to evaluate a function and discard its result: "Use instead of #NOOP for executing functions." Examples: `#CALL %btncol(1,blue,green)`, `#CALL %roomcol(1,%rgb(255,0,0))`.
- **Dot notation on results and variables.** Record fields can be read with `@rec.key`, `%rec.key`, `&key` (the Database Char, default `&`), `%gmcp.Room.Info.name`, `%mxp.fore`, `%mud.hp`, and `@list.2` (nested list item, v3). A predefined variable name can be delimited with braces: `#LOOP 1,4 {get coins %{i}.corpse}`. Without the braces, `%i.corpse` would be read as the "corpse" field of the "i" record.
- **Object results.** `%comcreate`, `%comactive`, `%comget`, `%sqldb`, `%sql` and `%url` return objects. Their properties and methods are used with dot syntax: `@u.Get`, `@row.Item("Title")`, `#CALL @row.Next`, `row.Item("field") = "New value"`, `@u.PostParams.name = zugg`.

### 1.2 How arguments are parsed

The help does not describe argument parsing in full. These rules are stated or clearly shown:

1. **Arguments are pre-processed according to their parameter kind** (section 1.4). For example, `%abs(7-3)` evaluates `7-3` because p1 is an *Expression*. `%left(string,len)` expands `string` (a *String*) and evaluates `len` (an *Expression*). `%pop(List)` takes a bare *VarName*, and "the argument is the name of the list variable, not the @var reference".
2. **Double quotes make a literal string.** "variable references are not expanded within quotes in CMUD" (article "Quotes around %1..%99"). `%stripq` explains that older cMUD versions removed quotes inside function arguments automatically, but "In newer versions, only the outside quotes are removed". Given `#FUNC test {%literal(%1)}` and `a=123`:
   - `@test("@a"@a"@a")` returns `@a"@a"@a`, "because the newer version treats this entire argument as a string, so no variable expansion is performed".
   - `@test(%stripq("@a"@a"@a"))` returns `@a123@a`.
3. **A doubled quote inside a quoted string is one literal `"`.** The help shows this for `%json`: `db = %json("{""Level"":20,""Name"":""Zugg""}")`. It notes that "the " quotes within the string need to be doubled so that they are properly passed to the %json function".
4. **Quoting delays evaluation.** In `%subregex("100 gold, 200 silver", "(\d+)", "%eval(\1+10)")`, "The quotes "" around the %eval function are needed to prevent %eval from being executed immediately when %subregex is parsed. With the quotes, it is executed each time a string is replaced." So a quoted argument reaches the function unexpanded, and `%subregex` expands its substitution string itself on every match.
5. **Commas inside quotes or nested calls do not split arguments.** For example, `%ansi(%if(%i\2=0,green,"blue,bold"))` passes `blue,bold` as a single value.
6. **Unquoted spaces may be trimmed.** In the `%mapquery` article: "Spaces in the argument may be stripped if they aren't quoted." The `notrim` column of the parameter-kind table (section 1.4) is presumably what controls this. UNVERIFIED: the exact trimming rule for each kind.
7. **Braces `{}`.** For variable assignment the help says: "{} works similar to "" quotes. The difference is that variables are expanded within {}, but not expanded within """. Examples of brace arguments to functions: `%numitems(Athos|Bertrand|Caesar)`, `#VAR ToDo {kill orc|kill goblin}`. UNVERIFIED: how `{...}` is treated when it appears directly as a function argument. The safest implementation expands variables but does not evaluate expressions, as in assignment.
8. **Old internal-quote behaviour.** Older cMUD versions stripped quotes inside arguments. `%stripq` exists to emulate that (see its entry).
9. **List and table arguments.** Since v3, string lists and tables are JSON-backed structures. Functions that take a List, ListRef or Record argument (for example `%additem`, `%item`, `%db`) work on that structure. When the argument is only a string such as `"a|b|c"`, it is converted, which "is much less efficient". "Certain stringlist/table syntax was made more strict, such as requiring {} around a string list value instead of " quotes" (v3).

### 1.3 User-defined functions

- **`#FUNCTION name {script} _classname_`** (cMUD v2.0 and later) creates a function whose body is a full script. Call it like a variable: `@name(arg1,arg2,...)`. The help says: "A Function is called like a variable, using the @ character, with an optional list of arguments separated by commas and enclosed in parenthesis."
  - **Named parameters:** `#FUNCTION MySum($a,$b) {#RETURN ($a+$b)}`, called as `@MySum(1,3)`, returns 4. Named parameters are local variables and must start with `$`. The alias help adds: "There must NOT be any space between the alias name and the ( parenthesis that begins the argument list."
  - **Positional parameters:** "If no argument list is given, then you can access the arguments passed to the function using the %1..%99 variables." `%numparam` and `%param(n)` also work, for example `#FUNCTION MySum {$val=0;#LOOP %numparam {$val = $val + %param(%i)};#RETURN $val}` handles "any number of arguments (up to 99)".
  - **`#RETURN value`** sets the result and exits the function. **`#RESULT value`** sets the result without exiting. Both "Must be used within a function".
- **`#VARFUNC varname {value} _classname_`** creates an *inline* function whose body is a single expression, with no `#RETURN`. It uses `%1..%99` for arguments. The help notes: "arguments to functions are normally just expanded and not evaluated, so we need the %eval function to force the subtraction of one". Example: `#VARFUNC fact {%if(%1<=1,1,%1*@fact(%eval(%1-1)))}`. With that definition, `#EVAL @fact(5)` displays 120 and `#SHOW @fact(5)` displays `5*4*3*2*1`, because an inline function's value is expanded text that is evaluated only in an expression context.
- **zMUD compatibility:** "The old zMUD #function command has been renamed #varfunc." zMUD's `#FUNC` is equivalent to cMUD's `#VARFUNC`. UNVERIFIED: whether the zMUD `.MUD` importer rewrites `#FUNC` calls to `#VARFUNC` automatically. The help does not say.
- **Local and named arguments in triggers and aliases:** `($name:pattern)` in a trigger pattern and `alias($a,$b)` in an alias create local variables. `%param($arg1)` is the same as `$arg1` or `%1`, and `%params($arg1)` is the same as `%-1` (article "Aliases").
- **Lua:** `zs.func.name(args)` calls a built-in function. `zs.execfunc(funcname, args)` calls a user zScript function. `zs.sys.name` reads a predefined variable. `zs.name(...)` looks names up in this order: command, then function, then predefined variable. Lua calls always need `()`, even with no arguments.

### 1.4 Parameter kinds (commanddb_params)

Every DB function row gives up to three parameters (`p1..p3`). Each has a *kind*, a required flag and a description. The kind says how the interpreter pre-processes the argument before the function sees it. The column meanings below are inferred from the column names and the `desc` text. The `desc` text is quoted verbatim.

| id | Kind | islit | expand | expandnum | expr | notrim | quote | Description (verbatim) |
|---:|------|:-:|:-:|:-:|:-:|:-:|:-:|---|
| 0 | None | 0 | 0 | 0 | 0 | 0 | 0 | (unused parameter slot) |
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

Only these kinds are used by functions: String, Expression, Pattern, WindowName, Color, FileNumber, FileName, Direction, Name, Literal, Boolean, Record, ExpressionStore, VarName, List and ListRef. Implementation notes:

- **String / Color / Direction / Record / List / ListRef**: variables and functions are expanded fully (the equivalent of `%expand` level 0). They are not evaluated as expressions, and one outer layer of quotes is removed (quote=1).
- **Expression / FileNumber**: evaluated as an expression (expr=1).
- **Name / WindowName / FileName** (expandnum=1): "variables only expanded one level for indirection". A bare word passes through unchanged, and `@x` becomes the value of `x` without being expanded again. `%arrget(a,2)`, `%comget(Outlook,...)`, `%getglobal(name)` and `%setglobal(name,...)` all take a Name.
- **VarName** (islit=1): the literal name of a variable or `$local`, not its value. It is used by `%pop`, `%ref` and the capture-target arguments of `%match`/`%regex`. `%match` and `%regex` "implicitly declare the local variables" when given `$names`.
- **Pattern** (islit=1, notrim=1): passed untouched and compiled by the function as a zScript trigger pattern (`%match`) or a regular expression (`%regex`, `%subregex`).
- **Literal** (islit=1): passed completely unparsed (`%literal`, and p1 of `%expand`).
- **Boolean** (islit=1): parsed and evaluated by the function itself (`%eval`).
- **ExpressionStore** (islit=1, expandnum=-1): used by `%if`, `%case` and `%switch`. UNVERIFIED: the argument is stored unevaluated and evaluated by the function when needed, so the branches that are not chosen are never evaluated (lazy evaluation). This follows from the kind's description and matches `%switch` being described as "Evaluates each expression until one is found that is true".
- **ListRef**: like List, but "if the variable doesnt exist it is NOT created". Implied: List and Record arguments given a variable reference may auto-create the variable.
- UNVERIFIED: the exact meaning of `expandnum=-1` ("Only perform the immediate <> and [] expansions" / "%1..%99 are expanded"). In zMUD, `<>` and `[]` meant immediate expansion and evaluation. cMUD's help says this syntax was removed. The `%expand` level `-1` mode still expands them, though, and the `%eval` article says "In CMUD, evaluating an expression is as simple as surrounding it in brackets."

### 1.5 Other DB columns (undocumented)

Each function entry also shows three raw DB columns. Their meaning is not documented anywhere in the help. The patterns below are observations, all UNVERIFIED:

- **preexpand** is a bit set (values 0, 1, 2, 3, 8, 10).
  - 1 appears on the variadic string/number functions (`%concat`, `%format`, `%max`, `%min`, and `%pick`=3).
  - 2 appears on functions with side effects or user-interface/OS access (`%clip`, `%com*`, `%dde*`, `%btn*`, `%read`, `%write`, `%filesize`, `%prompt`, `%yesno`, `%getglobal`, `%setglobal`, `%exec`, `%mss`, `%pref`, `%iconstate`, and some `%room*`).
  - 8 appears on the list/table functions (`%additem`, `%item`, `%db`, `%json`, `%list`, `%sort`, `%pop`, `%ref`...).
  - 10 = 8+2 (`%sql`, `%sqldb`, `%url`).
- **repeat**: 3 on variadic functions whose third parameter repeats (`%concat`, `%max`, `%min`, `%case`, `%match`, `%regex`, `%exec`, `%format`, `%pick`, `%yesno`, `%array`, `%addkey`). 2 on `%switch` (expression/value pairs). Blank or 0 otherwise. Treat a function with repeat set as taking an unlimited number of trailing arguments of the last listed kind.
- **app**: 1 on functions that belong to a module (mapper, database, protocol functions such as `%gsl` and `%mcp`, `%destroom`, `%walk`...). Possibly "requires an application module".
- The **full** column is omitted. It is 1 for most older functions and 0 for many newer ones, and its meaning is unknown.

Where the DB descriptions contradict the help articles, the entry says so. The help article is treated as the more authoritative source for cMUD 3.34 behaviour. Some DB descriptions still carry zMUD wording, for example references to "zmud.ini" and "zMUD variable".

---

## 2. Predefined variables

Predefined ("system") variables start with `%`, take no arguments, and are never followed by parentheses (section 1.1). The main list comes from the help article "Predefined Variables" (`index=cmud_predef`); descriptions are quoted from it and expanded where other articles add detail. The variables in 2.2 are documented in other articles.

### 2.1 From the "Predefined Variables" article

| Variable | Meaning |
|---|---|
| `%action` | "the action executed from the last trigger" |
| `%caption` | "returns menu caption for speedmenus created by list format" |
| `%char` | "the character name of the current session". Not the same as the `%char(i)` function. |
| `%class` | "name of current default class". Not the same as the `%class(name)` function. |
| `%cr` | "a carrige return character". `#SAY`: "To put a newline in the middle of the text, use the %cr predefined variable"; `#STWIN`: "The %cr variable can be used to insert a newline for multiline status items". |
| `%crlf` | "a carrige return and a linefeed character, together they are called newline". Example: `%expanddb(@Char,%crlf,": ")`. |
| `%lf` | "a linefeed character" |
| `%cmud` | "the global CMUDApplication COM object". zMUD equivalent: `%zmud` (zMUDApplication). |
| `%context` | "retrieve the name of the class executing the script (added in v2.12)" |
| `%ctime` | "the number of seconds you have been connected to the MUD" |
| `%curwin` | "the name of the active MUD window with the keyboard focus". Example: `%packages(%curwin)`. |
| `%curwinid` | "the unique id of the active MUD window with the keyboard focus" |
| `%def` | "current list of special characters" |
| `%host` | "the host name of the current MUD" |
| `%i` | "same as %repeatnum". It is the loop variable of `#LOOP` ("The current value of the loop variable is stored into the %i variable"), `#FORALL` ("assigning each element in turn to the %i variable") and `#nnn`/`#REPEAT`. Write `%{i}` to separate it from text that follows (`%{i}.corpse`). In nested loops `%i` is the **outermost** loop's counter and `%j` the next one in: `#LOOP 2 {#LOOP 3 {#SHOW %i %j}}` shows i=1 with j=1,2,3, then i=2 with j=1,2,3, and `#FORALL` nests the same way (VERIFIED in cMUD 3.34). The help documents no `%j`/`%k`. |
| `%ioresult` | "the result of the last I/O command, 0 if it was successful" |
| `%ip` | "the current IP address of your computer" |
| `%key` | "the current key value of a record variable within the #LOOPDB command" |
| `%lastcom` | "the last command executed". **Changed from zMUD** (article "%lastcom"): "In CMUD, %lastcom is only set when text is sent to the MUD. Use %lastinput to get the previous command line entered." |
| `%lastcom2` | "the command before the last command executed" |
| `%lastcom3` | "the command before %lastcom2" |
| `%lastinput` | "the last line of commands executed" |
| `%lastin2` | "the line before the last line of commands executed" |
| `%line` | "the last line received from the MUD". Outside a trigger cMUD 3.34 gives the last line shown, a local echo such as `#SAY` text or a `#FILE` message included (VERIFIED). Not the same as the `%line(num)` function (cMUD-only). |
| `%line2` | "the line before the last line received". cMUD 3.34 counts local lines too (after `#FILE` and `#CLOSE`, `%line2` is the "Opened ..." message) (VERIFIED). |
| `%line3` | "the line before the line before the last line received" |
| `%linecol` | "color attribute of the first character in the current line" |
| `%module` | "retrieve the name of the current module executing the script (added in v2.12)". Lua: `zs.sys.module`. |
| `%mud` | "retrieve an MXP entity (variable). For example %mud.hp would retrieve the entity called "hp"" |
| `%mxp` | "retrieve arguments from MXP tag within an MXP Trigger. For example, <COLOR red> results in %mxp.fore="red"". Also `%mxp.data`, the text between the opening and closing tags including embedded tags (`#MXPTRIG`). In a "Prompt\|NoCr" MXP trigger the fields can be assigned (`%mxp.fore=Blue`) to change the tag arguments. |
| `%names` | "returns a string list of all open window names" |
| `%null` | "an empty variable value". Also a function `%null(s)`. |
| `%param1..%param99` | "the parameters from the last trigger match" |
| `%pass` | "the password of the current session. Only works within a script. Returns a blank value if used from the command line." |
| `%port` | "the current port connected to" |
| `%rec` | "the current database record". It supports `%rec.Field` and `%db(%rec,Field)`, and `&Field` is shorthand. It is null when #DBNEXT/#DBPREV move past the end of the view. "#DELKEY and %delkey do not function for %rec". Real database records also always have a `Num` field ("record number ... with the two-character database name appended", for example `20eq`). |
| `%repeatnum` | "the current index during repeating commands, or loop command". `#nnn`: "The current value of the repeat counter is saved in the predefined variable %repeatnum". |
| `%secs` | "a millisecond precision timer". The help benchmark scripts use it for elapsed time: `StartTime=%secs; ... (%secs-@StartTime)`. zMUD defined it as "the number of milliseconds since midnight". UNVERIFIED: cMUD's zero point. Only differences between readings are safe to rely on. |
| `%selected` | "returns the text currently selected in the output or command buffer" |
| `%selline` | "returns line that was right-clicked on" |
| `%selpos` | "returns column number that was right-clicked on" |
| `%selword` | "returns word that was right-clicked on". Example: `#MENU kill {kill %selword}`. |
| `%session` | "the current CMUDSession COM object for the current window" |
| `%sessionnum` | "returns the unique session number". 0 for the first session in cMUD 3.34 (VERIFIED). |
| `%tick` | "returns the number of seconds on the tick timer"; "" while the tick timer is off (VERIFIED in cMUD 3.34). |
| `%title` | "the title of the current MUD" |
| `%trigger` | "the line that caused the last trigger". Not the same as the `%trigger(name)` function. |
| `%val` | "the current value of a record variable key within the #LOOPDB command" |
| `%version` | "current version of CMUD. For example, v5.30 is returned as 530" (so cMUD 3.34 returns 334) |
| `%window` | "the name of the current window (the window that caused the trigger)". Not the same as the `%window(name)` function. |
| `%windowid` | "the id of the current window (the window that caused the trigger)" |
| `%zmap` | "returns whether the zMapper program is active as a plugin" |
| `%1..%99` | "the patterns enclosed in () saved by the trigger or parameters passed to an alias". Also the arguments of `#FUNCTION`/`#VARFUNC` functions without a named argument list, and of events (`#RAISE`). In triggers: "CMUD counts the ( parenthesis to determine the %1..%99 number". `&VarName` captures count as if they were parenthesised. **Changed from zMUD:** "%1..%99 are expanded at runtime as normal variable references and cannot cause parsing problems ... you need to be careful *not* to put %1..%99 within "" quotes because variable references are not expanded within quotes in CMUD." |
| `%t1..%t99` | "the patterns enclosed in () from any trigger state saved by the trigger" (multi-state triggers, `#CONDITION`) |
| `%x1..%x99` | "the XStart and XEnd positions of patterns matched in the trigger". Used with `#PCOL color %x1` ("XStart and XEnd given by %x1 variable"). UNVERIFIED: the internal format of one value holding both positions. |

### 2.2 Documented in other articles

| Variable | Source | Meaning |
|---|---|---|
| `%-1..%-99` | `#ALIAS`, "Aliases", "Introduction to Aliases/Events" | "Special parameters %-1 through %-99 are also defined which represent the parameter plus all text following it. Thus, %-1 contains all text following the alias. %-2 contains everything past the first parameter". Equivalent to `%params(n)`. They also work in events. |
| `%0` | `#MXPTRIG`, "GMCP Support" | In an MXP trigger that fires on the closing tag, "%0 can be used to reference text between the opening and closing tags" (without embedded tags, unlike `%mxp.data`). In a GMCP trigger, "the raw string value received with the message. Should normally be a JSON string". In an ordinary (pattern) trigger, cMUD 3.34 gives the captured text: empty for a pattern without parentheses, `%1` for `^PT2 (*)$` (VERIFIED; with several captures azMUD joins them with spaces, UNVERIFIED). In an alias, the whole argument string. |
| `%gmcp` | "GMCP Support" (v3) | One large table that holds all received GMCP data: `%gmcp.package.message.key`, for example `%gmcp.Room.Info.name`. Inside GMCP triggers these are also set: `%gmcp.module` (main package name), `%gmcp.package` ("actually the subpackage"), `%gmcp.message`, `%gmcp.data` ("the data received for this package as a database variable/string list") and `%gmcp.olddata` ("the previous data for this message"). |
| `%gmcp_errors` | "GMCP Support" (v3) | "If the data sent by the MUD does not parse as proper JSON, the raw string is stored within the %gmcp_errors.package.subpackage.message array." |
| `$name` | Local variables, named arguments | Not a `%` variable, but created by `alias($a,...)`, `#FUNCTION f($a,...)`, `#EVENT e($a,...)`, trigger patterns `($name:wildcard)` and `%match`/`%regex` capture targets. |
| `&Field` | "Database Variables" | Field of the current database record (`%rec`). `&` is the Database Char. Do not confuse it with `&VarName` in trigger patterns, which captures into a variable. |

### 2.3 zMUD predefined variables and cMUD

The zMUD 7 list is identical to cMUD's except for these differences:

- `%zmud` (zMUDApplication COM object) is replaced by `%cmud` (CMUDApplication).
- `%random` is a zMUD predefined variable, "a random number from 0 to 99". cMUD's predefined list does not include it, but `%random` called as a function with no arguments "returns a random integer between 0 and 99 (inclusive)", so a bare `%random` still behaves the same.
- `%%1..%%99`: cMUD's help says these are removed, but its source counts parameter levels: in a stored block `%%1` is the creating script's `%1` (see zscript-commands.md section 1.4). For `=~` captures use `%pat(n)`.
- `%secs` changed from "milliseconds since midnight" to "a millisecond precision timer".
- `%lastcom` semantics changed (see 2.1).
- These exist only in cMUD: `%context`, `%module`, `%curwinid`, `%windowid`, `%sessionnum`, `%pass`, `%cmud`, `%gmcp`, `%gmcp_errors`.

---

## 3. Category index

Merged from two sources in the help database: the `categories=` tag on each function article, and the function lists on the "Scripting Reference" category pages (`index=cmud_ref_*`). A function marked with `(ref)` is listed on the reference page but not tagged with that category in its own article; `(tag)` means tagged in its article but not listed on the reference page. Unmarked functions appear in both.

**Arrays** (4): `%array`, `%arrget`, `%arrhigh`, `%arrset`

**AutoMapper** (15): `%destroom`, `%inwalk`, `%lastdir`, `%look`, `%mapfilter`, `%maplocked`, `%mapquery`, `%parsemode`, `%portal`, `%portalenabled`, `%roommode`, `%walkactive`, `%walkconfirm`, `%walkmode`, `%walkroom`

**Comparison** (6): `%begins`, `%ends`, `%len`, `%match`, `%pos`, `%regex`

**Conditionals** (1): `%pat`

**Control** (1): `%state`

**Conversion** (18): `%ascii`, `%char`, `%crtonl`, `%float`, `%format`, `%int`, `%lower`, `%nltocr`, `%norm`, `%number`, `%proper`, `%quote`, `%repeat`, `%round`, `%string`, `%stripansi`, `%stripq`, `%upper`

**Database** (14): `%average`, `%count`, `%dbget`, `%dblist`, `%dbmax`, `%dbmin`, `%find`, `%iskey`, `%numkeys`, `%numrec`, `%query`, `%stdev`, `%sum`, `%viewrec`

**DDE/COM** (9): `%comactive`, `%comcreate`, `%comget`, `%comset`, `%dde`, `%ddeclose`, `%ddemacro`, `%ddeopen`, `%ddepoke`

**Dice** (5): `%dice`, `%diceavg`, `%dicedev`, `%dicemax`, `%dicemin`

**Exits** (4): `%doorname`, `%roomexit`, `%roomlink`, `%roomportal`

**Extraction** (7): `%copy`, `%left`, `%leftback`, `%numwords`, `%right`, `%rightback`, `%word`

**Files** (4): `%filesize`, `%grep`, `%read`, `%write`

**Lists** (13): `%additem`, `%countlist`, `%delitem`, `%delnitem`, `%dups`, `%expandlist`, `%ismember`, `%item`, `%numitems`, `%pop`, `%push`, `%replaceitem`, `%sort`

**Logic** (12): `%bitand`, `%bitnot`, `%bitor`, `%bitshift` (tag), `%bitxor`, `%case`, `%if`, `%isfloat`, `%iskey`, `%ismember`, `%isnumber`, `%switch`

**Math** (6): `%abs`, `%eval`, `%max`, `%min`, `%mod`, `%sqrt`

**Miscellaneous** (17): `%ansi`, `%clip`, `%color`, `%colorname`, `%exec`, `%exp`, `%expand`, `%gsl`, `%literal`, `%mcp`, `%mss`, `%null`, `%numparam`, `%param`, `%params`, `%random`, `%time`

**Modification** (10): `%concat`, `%delete`, `%insert`, `%remove`, `%replace`, `%subchar`, `%subregex`, `%trim`, `%trimleft`, `%trimright`

**MultiWindow** (2): `%handle`, `%window`

**Packages** (1): `%packages`

**Paths** (7): `%nextdir`, `%pathcompress`, `%pathexpand`, `%pathfrom`, `%pathreverse`, `%reversedir`, `%walk`

**Records** (10): `%addkey`, `%db`, `%dbitems` (tag), `%dbkeys` (tag), `%dbvalues` (tag), `%delkey`, `%expanddb`, `%iskey`, `%isvalue` (tag), `%numkeys`

**Room Numbers** (7): `%mapvnum`, `%numrooms`, `%roomkey`, `%roommode`, `%roomnum`, `%roomvnum`, `%roomzone`

**Rooms** (13): `%numrooms`, `%roomcol`, `%roomcom` (tag), `%roomcontents`, `%roomcost`, `%roomdesc`, `%roomflags`, `%roomid`, `%roomint` (tag), `%roomkind`, `%roomload`, `%roomname`, `%roomnote`

**Session** (3): `%charcomment`, `%charnotes`, `%handle`

**Settings** (14): `%alarm`, `%alias`, `%btncol`, `%btnenable`, `%btnimage` (tag), `%class`, `%defined`, `%getglobal`, `%numbuttons`, `%pref`, `%setglobal`, `%state`, `%trigger`, `%vartype`

**Threads** (3): `%section`, `%threadid`, `%threadname`

**Triggers** (2): `%alarm`, `%state` (tag)

**User Interface I/O** (3): `%pick`, `%prompt`, `%yesno`

**Zones** (5): `%numzones`, `%roomzone`, `%zonename`, `%zonenum`, `%zonevnum`

**Not assigned to any category by the help** (26): `%autohide`, `%bitset`, `%bittest`, `%colorsyntax`, `%dbkey`, `%hexcolor`, `%hexnum`, `%hexstr`, `%htmldecode`, `%htmlencode`, `%iconstate`, `%json`, `%line`, `%list`, `%nextroom`, `%parsenumbers`, `%portalenable`, `%priority`, `%quoteregex`, `%ref`, `%rgb`, `%roommob`, `%roomobj`, `%sql`, `%sqldb`, `%url`

---

## 4. Alphabetical function reference

The DB lists 231 functions. 225 of them have help articles. The other six (`%autohide`, `%nextroom`, `%portalenable`, `%quoteregex`, `%roommob`, `%roomobj`) are documented only by their DB description and are marked **[no help article]**. Entries follow the order of the DB name list.

### %abs
**Syntax:** `%abs(i)`

**DB params:** p1 Expression (required) - "Number to return absolute value of". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the absolute value of `i`.

Example: `#SHOW %abs(7-3) equals %abs(3-7)` displays `4 equals 4`. The argument is evaluated as an expression.

### %additem
**Syntax:** `%additem(s,list)`

**DB params:** p1 String (required) - "The item to add to the list"; p2 List (required) - "The list to be appended to. Items in the list are seperated by \|". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** the list with string `s` added to the end.

"Duplicate items are allowed." It is a pure function: "The variable is not changed when referenced with @. To change the variable holding the list, assign the result of this function to the variable using the #VAR command." Use the `#ADDITEM` command to add an item without allowing duplicates.
Example: with `#VAR ToDo {kill orc|kill goblin}`, `#SHOW %addItem("kill orc",@ToDo)` displays `kill orc|kill goblin|kill orc`, and `@ToDo` is unchanged.
Function names are case-insensitive: the help writes `%addItem`, `%delItem` and `%numParam`.

### %addkey
**Syntax:** `%addkey(rec,key,value)`

**DB params:** p1 Record (required) - "Database record to be modified"; p2 String (required) - "Key to be added"; p3 String (required) - "Value to be added for key". DB flags: preexpand=8, repeat=3, app=0.

**Returns:** the modified record (database variable/table).

"Add a key-value pair to a record variable and return the modified record." The DB marks p3 as repeating (repeat=3), but cMUD 3.34 uses only the first pair: `%addkey("",Name,Zugg,Race,Dwarf)` is `Name=Zugg`, and `%addkey("A=1","B=2|C=3")` is `A=1` (VERIFIED). azMUD adds every pair, an azMUD extension (§5.1).

### %alarm
**Syntax:** `%alarm(pattern|id_, setTime_)`

**DB params:** p1 String (required) - "ID of alarm to test"; p2 Expression (optional) - "Optional new value for alarm time". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the time in milliseconds left until an existing alarm trigger fires.

"Set or returns the time in milliseconds left until an existing alarm trigger fires." The alarm can be identified by its ID or by its pattern:
- `#ALARM "example" {+3} {#ECHO Fired.}`
- `#ALARM {+2} {#SHOW ID:%alarm(example) Pattern:%alarm("+3")}`: after 2 seconds, both calls show about 1000.

With `setTime`, the remaining time is changed: `#ALARM "adjust" {*4} {...}` then `#CALL %alarm(adjust,1000)` makes it fire in 1 second. "This changes only affects the alarm until it fires, then the pattern is back in full affect. To permanently change an alarm's pattern use the #ALARM command."

### %alias
**Syntax:** `%alias(name_,arguments_)`

**DB params:** p1 String (required) - "Name of alias". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the expanded text of the alias.

"Expand the value of the named alias with the given arguments. If arguments are supplied they will replace %nn in the alias text." With `#ALIAS bs {backstab %1 %2}`:
- `%alias(bs)` gives `backstab  ` (unused `%n` become empty).
- `%alias(bs, cat, dagger)` gives `backstab cat dagger`.

The DB defines only p1. The extra arguments are positional values for `%1..%n`. UNVERIFIED: whether leading spaces are trimmed from those arguments (the example passes ` cat`).

### %ansi
**Syntax:** `%ansi(fore,back)`

**DB params:** p1 String (required) - "Foreground color text, such as red, blue, green."; p2 String (required) - "Background color text". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the ANSI escape code string for the given colours.
- "Can use a numeric value such as generated by the %color function."
- Attribute modifier words: `high` (highlight/bright colour), `bold`, `rev` (reverse video), `blink`, `under` (underline).
- Colour names: black, blue, green, cyan, red, magenta, brown, gray, yellow, white.
- "The words "default" and "reset" will reset the colour to its default value, as in the code ESC[0m." The DB description adds: "Special values norm or def to return to default color. Color can be prefixed with bold or high to highlight color."

Examples:
- `#SHOW %ansi(high,red)Hello %ansi(blink,blue,white)World` shows bright red "Hello", then blinking blue on white "World". Here three words are passed (`blink,blue,white`), so a modifier can come before the foreground colour and then the background colour.
- `%ansi(%if(%i\2=0,green,"blue,bold"))` passes a comma-separated combination as one quoted argument.

UNVERIFIED: the exact escape sequences emitted (standard SGR codes 30-37/40-47 plus 1, 4, 5, 7 are the natural mapping).

### %array
**Syntax:** `%array(values)`

**DB params:** p1 String (optional) - "first element"; p2 String (optional) - "second element"; p3 String (optional) - "third element...etc". DB flags: preexpand=0, repeat=3, app=0.

**Returns:** a COM-style array (variant array) filled with the arguments. cMUD 3.34 shows the array as `<Array>`, and the list functions see it as one item: `%numitems(%array(a,b,c))` is 1, `%item(%array(a,b,c),2)` is "" (VERIFIED).

"Only the #VAR command can store an array. You can also pass an array to any of the COM/OLE functions." Indexes start at 0. Numbers and strings can be mixed: `#VAR a %array(1,"hello",3)`. Arrays are variable type 6 ("This is a special type reserved for storing COM-based arrays. These arrays are not stored between sessions."). COM example: `#COM ss "CMUDCommand" 216 %array("varname","value")`.

### %arrget
**Syntax:** `%arrget(arrayname,index)`

**DB params:** p1 Name (required) - "Name of array variable. Must have been created with %array function"; p2 Expression (required) - "Element number to retrieve. All arrays start with element number zero (0)". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** element `index` of the array stored in variable `arrayname`. "If you ask for an element that is not in the array, a null string is returned. Index values start at ZERO." The argument is the variable's name: `%arrget(@za,1)` reads the variable named by `@za`'s value (`<Array>`), so it is "". A variable that does not exist gives "" (VERIFIED in cMUD 3.34).

UNVERIFIED (help inconsistency): the help example `#VAR a %array(1,"test","hello")` then `#SHOW %arrget(a,2)` claims it displays `test`. With zero-based indexing, index 2 is `hello`. Follow the stated zero-based rule.

### %arrhigh
**Syntax:** `%arrhigh(arrayname)`

**DB params:** p1 Name (required) - "Name of array". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the index value of the last element in the array". `%arrhigh(a)` for `%array(1,2,3)` gives `2`. A variable that does not exist gives "" (VERIFIED in cMUD 3.34).

### %arrset
**Syntax:** `%arrset(arrayname,index,value)`

**DB params:** p1 Name (required) - "Name of array variable. Must have been created with %array function"; p2 Expression (required) - "Element number to set. All arrays start with element number zero (0)"; p3 String (required) - "Value to store in array". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** UNVERIFIED (not stated). It is used with `#CALL`. A variable that does not exist gives "" and is not created (VERIFIED in cMUD 3.34).

"sets an element in an array to a value. If the element doesn't exist yet in the array, the array is resized to hold the element." Index values start at 0. After `#VAR a %array(1,"test","hello")` and `#CALL %arrset(a,5,"new")`, `#VAR a` shows `a   <Array: 1, "test", "hello", "", "", "new">`.

### %ascii
**Syntax:** `%ascii(s)`

**DB params:** p1 String (required) - "String argument.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the ascii value of the first character of the string s". `%ascii("A")` gives 65 and `%ascii("a")` gives 97. Related: `%char`. `%ascii("")` is empty (VERIFIED in cMUD 3.34).

### %autohide
**[no help article]**

**Syntax (from DB):** `%autohide(window, newstate_)`

**DB params:** p1 String (required) - "Name of window."; p2 Expression (optional) - "Optional new autohide state for window. -1 shows window temporarily for a few seconds, 0 hides the window, 1 shows the window.". DB flags: preexpand=2, repeat=0, app=0.

**Returns:** the autohide state of a window.

DB description: "Retrieves the autohide state of a window." p2 is the "Optional new autohide state for window. -1 shows window temporarily for a few seconds, 0 hides the window, 1 shows the window." UNVERIFIED: what a query returns and what it returns after a set.

### %average
**Syntax:** `%average(column_,view_)`

**DB params:** p1 String (required) - "Database column to average"; p2 String (optional) - "The View\|Database to search". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the average value of the specified column times 100". "If view is specified, it is a string list whose first item is the View to query, and whose optional second item is the name of the database." Works in database offline mode. Example: `%average(Hit,Weapons)`.

### %begins
**Syntax:** `%begins(s1,s2)`

**DB params:** p1 String (required) - "Source string"; p2 String (required) - "Pattern". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** true if `s1` starts with `s2`. Related: `%ends`, `%left`, `%leftback`. Example: `#IF %begins(@row,"---=") {#SAY separator}`. Case-sensitive: `%begins("Hello","he")` is 0, and `%begins(x,"")` is 0 (VERIFIED in cMUD 3.34).

**cMUD Compatibility:** the cMUD 3.34 behaviour above is a quirk azMUD copies only with the switch `CmudStringQuirks` on (or in a package that runs as cMUD). Otherwise an empty prefix matches (`%begins(x,"")` is 1).

### %bitand
**Syntax:** `%bitand(v1,v2)`

**DB params:** p1 Expression (required) - "Value 1"; p2 Expression (required) - "Value 2". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the bitwise AND. `%bitand(7,1)` = 1 and `%bitand(4,2)` = 0. Note from Expressions: "the AND, OR, XOR, and NOT operators are _logical_ operators and not bitwise operation": `(2 AND 4)` is true but `%bitand(2,4)` is 0.

### %bitnot
**Syntax:** `%bitnot(v1)`

**DB params:** p1 Expression (required) - "Value". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the bitwise inverse of the given number". UNVERIFIED: the width. cMUD integers are 64-bit, so presumably `%bitnot(0)` = -1.

### %bitor
**Syntax:** `%bitor(v1,v2)`

**DB params:** p1 Expression (required) - "Value 1"; p2 Expression (required) - "Value 2". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the bitwise OR. `%bitor(1,2)` = 3.

### %bitset
**Syntax:** `%bitset(i,bitnum_,value_)`

**DB params:** p1 Expression (required) - "Integer value to change."; p2 Expression (required) - "Bit number to set/reset"; p3 Expression (optional) - "1 or 0 to set or reset the bit. If omitted, set (1) is used.". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** the new numeric value.

"Set or reset a bit within a numeric value and return the new numeric value. If value is omitted, 1 (true) is used to set the bit. To reset a bit, the value must be zero." Bits are numbered from 1 (see `%bittest`). `%bitset(0,3)` = 4 and `%bitset(255,3,0)` = 251. The DB marks bitnum as required.

### %bitshift
**Syntax:** `%bitshift(value,num)`

**DB params:** p1 Expression (required) - "Value to shift"; p2 Expression (required) - "Number of bits to shift (positive is SHL, negative is SHR)". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** `value` shifted left by `num` bits. "If num is negative, then the value is shifted to the right." `%bitshift(2,1)` = 4 and `%bitshift(2,-1)` = 1. **[new in cMUD]** A right shift is logical: `%bitshift(-1,-60)` is 15 and `%bitshift(-8,-1)` is 9223372036854775804 (VERIFIED in cMUD 3.34, which prints that number as `9223372036854772G00`).

UNVERIFIED: whether a right shift is arithmetic or logical for negative values.

### %bittest
**Syntax:** `%bittest(i,bitnum)`

**DB params:** p1 Expression (required) - "Integer value"; p2 Expression (required) - "Bit number (starting at 1)". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** "true if it is set, false if it is not set. bitnum starts at 1". `%bittest(4,3)` = 1 and `%bittest(0,3)` = 0.

### %bitxor
**Syntax:** `%bitxor(v1,v2)`

**DB params:** p1 Expression (required) - "Value 1"; p2 Expression (required) - "Value 2". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the bitwise XOR.

### %btncol
**Syntax:** `%btncol(number|id_,color1,color2_)`

**DB params:** p1 Expression (required) - "Button number"; p2 Color (optional) - "Background color of button, or attribute number"; p3 Color (optional) - "Text color of button". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the current button colour, "(background) attribute".

"Changes and returns the color of a button. The button can be identified with the button number or button id. If the colors are not specified, the current button color (background) attribute is returned."
- One colour given: `color1` is the background colour.
- Both colours given: `color1` is the text colour and `color2` is the background colour.
- "You can also use %btncol to change the color of a gauge."

Examples:
- `#CALL %btncol(1,blue,green)` gives blue text on green.
- `#SHOW %btncol(1)` shows the numeric colour.
- `newcol = %color(green)+%color(hi)+%color(0,blue)` then `#CALL %btncol(1,@newcol)` sets the colour from a numeric attribute.

**zMUD compat (behaviour change):** in zMUD the syntax was `%btncol(button, background-color, text-color)`. "In CMUD, this is reversed if you specify both colors". With a single colour it is still `%btncol(button, background-color)`, as in zMUD. The DB parameter descriptions still use the zMUD order (p2 background, p3 text). Follow the help article.

### %btnenable
**Syntax:** `%btnenable(number|id_,value_)`

**DB params:** p1 Expression (required) - "Button number"; p2 Expression (optional) - "True to enable, false to disable, If omitted, return current button status.". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the enabled state of the button. A button that does not exist gives "" (VERIFIED in cMUD 3.34).

"Sets or returns the enabled state of a button. Disabled buttons are greyed out. This is different than disabling the class which will remove the buttons... If value is zero, then the button is disabled, else it is enabled." Examples: `#CALL %btnenable(1,0)`, `#ECHO %btnenable(North)` (by id).

### %btnimage
**Syntax:** `%btnimage(button[,filename])`

**DB params:** p1 Expression (required) - "Button number"; p2 FileName (optional) - "Name of BMP file containing image". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the current bitmap filename when `filename` is absent.

"Change the image assigned to a button to the given filename. The button parameter can be number or id." `#CALL %btnimage(1,"protect.bmp")` sets the image, and `#CALL %btnimage(1,"")` removes it.

### %case
**Syntax:** `%case(n,s1_,s2,s3..._)`

**DB params:** p1 ExpressionStore (required) - "Indicates which string to return"; p2 ExpressionStore (required) - "First string"; p3 ExpressionStore (optional) - "Second string". DB flags: preexpand=0, repeat=3, app=0.

**Returns:** the nth string. "If n=1, return s1, if n=2, return s2, etc."

Example: `%case(%random(1,4),"Hi","Hello","Hiya","Hail")`. zMUD limited this to "Up to 8 strings"; the cMUD help states no limit (DB repeat=3). UNVERIFIED: the result when `n` is out of range (presumably empty). All arguments are ExpressionStore (section 1.4).

### %char
**Syntax:** `%char(i)`

**DB params:** p1 Expression (required) - "ASCII value of character desired, or one of the special zmud system characters". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the ASCII character associated with the number I."

"This function is also used to translate the special characters (#;:@%!.>&/) to their current values if they have been changed." In that form the argument is one of those special characters instead of a number. cMUD maps exactly those ten (`!` the history character, `&` the database character, `/` the class character...); any other character comes back unchanged. Example: `#SENDP %char(10)` sends a LF.
Do not confuse it with the `%char` predefined variable (character name).

### %charcomment
**Syntax:** `%charcomment(_text_)`

**DB params:** p1 String (optional) - "If present, the text to set the comments to.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the current session Notes (when called without text).

"If text is not given, then the current Notes are returned. If text is specified, but blank ("") then the Notes field is cleared. Otherwise the text is appended as a new line to the current Notes field." After `#CALL %charcomment("This is my first comment")` and `#CALL %charcomment("This is the second line")`, `#SHOW %charcomment` shows both lines.

### %charnotes
**Syntax:** `%charnotes(_text_)`

**DB params:** p1 String (optional) - "If present, the value to set the character notes to.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the notes field.

"Returns or sets the notes field for the current session. If the text argument is present, the notes field is set to that value. Unlike %charcomment, this function sets the entire Notes field rather than just adding a new line entry."

### %class
**Syntax:** `%class(name)`

**DB params:** p1 String (required) - "Class to test or ID of setting to test"; p2 String (optional) - "The type of setting. If omitted, all setting types are searched, starting with classes.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** true (1) if the named class is enabled, 0 if it is disabled, and -1 if it does not exist. With a type, a setting that does not exist gives "" instead: `%class(nosuch,window)` is "" (VERIFIED in cMUD 3.34).

"(Same as the %trigger function). This function is not restricted to class names or trigger names. It can be used to determine the enabled/disabled state of any named setting including windows and modules." The DB adds an optional p2 type: "The type of setting. If omitted, all setting types are searched, starting with classes." Type names are presumably those of `#T+`: alias, trigger, macro, button, path, variable, status, class, menu, event, module.
Do not confuse it with the `%class` predefined variable (current default class).

### %clip
**Syntax:** `%clip(_string_)`

**DB params:** p1 String (optional) - "Optional data to place into clipboard". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the clipboard text.

"return or set the text in the clipboard". Examples: `#STW + %nltocr(%clip())`, `%stripansi(%clip())`.

### %color
**Syntax:** `%color(fore,back)`

**DB params:** p1 String (required) - "Foreground color"; p2 String (optional) - "Background color". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** a numeric colour attribute.

"converts a descriptive color into an attribute value." The special strings are `hi` (highlight), `bold`, `rev`, `blink` and `under`. Colour names: black, blue, green, cyan, red, magenta, brown, gray, yellow, white.
- `%color(red,magenta)` outputs 84. That is 0x54: fore 4 (red) + 16 x back 5 (magenta), which matches the DOS text-mode attribute layout `#COLOR` refers to.
- `#COLOR %eval(%color(hi)+%color(blink)+%color(rev)+%color(blue,grey))`: "You need the %eval in order to add up the colors into a single number."
- `%color(0,blue)` gives a blue background only.

UNVERIFIED: the numeric values of the `hi`/`bold`/`rev`/`blink`/`under` flags, and whether `grey` is accepted as a synonym of `gray` (the example uses `grey`).

### %colorname
**Syntax:** `%colorname(string)`

**DB params:** p1 String (required) - "Name of color to convert. Can be #RRGGBB to specify numeric color". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** a Windows colour value in `#00BBGGRR` (BGR) order.

"Converts the HTML color name in string to an RGB color value. Actually returns a value in #00BBGGRR format since that is what is required by the Windows API. The returned color is compatible with routines that can use any Windows color such as %roomcol. If the color does not exist, the clNone color is returned which has a value of 536870911." The argument may also be `#RRGGBB`, which "will be converted to the BGR color used by Windows".
- `%colorname(red)` = 255 and `%colorname(#FF0000)` = 255.
- `%colorname(gold)` = 55295 (see `%hexcolor`).

Supported names (the 140 standard HTML/CSS names): aliceblue, antiquewhite, aqua, aquamarine, azure, beige, bisque, black, blanchedalmond, blue, blueviolet, brown, burlywood, cadetblue, chartreuse, chocolate, coral, cornflowerblue, cornsilk, crimson, cyan, darkblue, darkcyan, darkgoldenrod, darkgray, darkgreen, darkkhaki, darkmagenta, darkolivegreen, darkorange, darkorchid, darkred, darksalmon, darkseagreen, darkslateblue, darkslategray, darkturquoise, darkviolet, deeppink, deepskyblue, dimgray, dodgerblue, firebrick, floralwhite, forestgreen, fuchsia, gainsboro, ghostwhite, gold, goldenrod, gray, green, greenyellow, honeydew, hotpink, indianred, indigo, ivory, khaki, lavender, lavenderblush, lawngreen, lemonchiffon, lightblue, lightcoral, lightcyan, lightgoldenrodyellow, lightgreen, lightgrey, lightpink, lightsalmon, lightseagreen, lightskyblue, lightslategray, lightsteelblue, lightyellow, lime, limegreen, linen, magenta, maroon, mediumaquamarine, mediumblue, mediumorchid, mediumpurple, mediumseagreen, mediumslateblue, mediumspringgreen, mediumturquoise, mediumvioletred, midnightblue, mintcream, mistyrose, moccasin, navajowhite, navy, oldlace, olive, olivedrab, orange, orangered, orchid, palegoldenrod, palegreen, paleturquoise, palevioletred, papayawhip, peachpuff, peru, pink, plum, powderblue, purple, red, rosybrown, royalblue, saddlebrown, salmon, sandybrown, seagreen, seashell, sienna, silver, skyblue, slateblue, slategray, snow, springgreen, steelblue, tan, teal, thistle, tomato, turquoise, violet, wheat, white, whitesmoke, yellow, yellowgreen.
Note that the list spells `lightgrey` but `darkgray`, `dimgray`, `lightslategray` and so on. UNVERIFIED: whether both spellings are accepted. Colour values follow the standard HTML definitions (for example red = #FF0000, gold = #FFD700).

### %colorsyntax
**Syntax:** `%colorsyntax(s)`

**DB params:** p1 String (required) - "String containing ANSI codes". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** `s` with ANSI colour codes converted to the user's Color Syntax notation. **[v3]**

Example: "Assuming you have the Color Syntax set to represent ANSI red as ^FR", `%colorsyntax(%concat(%ansi(red), "Red text"))` gives `^FRRed text`. The Color Syntax is a preference (`%pref` ids `ColorSyntax`, `colsyx*`). UNVERIFIED: the default syntax characters. cMUD 3.34 as installed returns the text without colour codes (`Red text`), so azMUD's conversion is an extension (§5.1).

### %comactive
**Syntax:** `%comactive(objectname)`

**DB params:** p1 String (required) - "Name of OLE Automation (COM) Server". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** a link to an existing running COM (OLE Automation) object.

"You can ONLY use this function as an argument of the #VAR command. Only #VAR understands how to store a link to a COM object." Example: `#VAR MSWord %comactive("Word.Application")`. Windows-specific. A cross-platform implementation will probably have to report it as unsupported.

### %comcreate
**Syntax:** `%comcreate(objectname)`

**DB params:** p1 String (required) - "Name of OLE automation (COM) server". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** a link to a new COM object. As with `%comactive`, it can only be stored with `#VAR` (or assignment: `ComVar = %comcreate(...)` also appears in the help). Example: `#VAR Outlook %comcreate("Outlook.Application")`. To release the object, assign a new value (`#VAR Outlook ""`). Variables that hold COM objects are type 8 and are not saved between sessions.

### %comget
**Syntax:** `%comget(comvariable,propertyname_,arguments_)`

**DB params:** p1 Name (required) - "Name of zMUD variable containing the link to the COM object (create with COMCREATE)"; p2 String (required) - "Property Name"; p3 String (optional) - "Optional parameters to be sent to com object.". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the property value. If the property returns another COM object, "you must store it using #VAR, or use it as the first argument of another %comget or %comset function (nested objects)". "COM Properties are CASE SENSITIVE."

Optional property arguments follow the name: `%comget(Outlook, "GetNamespace", "MAPI")`. The same thing can be written with dot syntax: `@Outlook.GetNamespace("MAPI")`, `@Inbox.Items.Count`.

### %comset
**Syntax:** `%comset(comvariable,propertyname,newvalue_,arguments_)`

**DB params:** p1 Name (required) - "Name of zMUD variable containing the link to the COM object (create with COMCREATE)"; p2 String (required) - "Property Name to set"; p3 String (required) - "Value of Property to set. Strings after this one can be used to send option parameters to the COM object.". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** UNVERIFIED (not stated). It is used with `#CALL`.

"Sets the specified property of a COM object... If the property requires optional arguments, list them after the new value." Example: `#CALL %comset(Msg,"Subject","This is a test")`. The equivalent assignment is `#VAR Msg.Subject "This is a test"`.

### %concat
**Syntax:** `%concat(s1,s2_,s3.._)`

**DB params:** p1 String (required) - "First string to concatenate"; p2 String (required) - "Second string to concatenate"; p3 String (optional) - "Third string to concatenate". DB flags: preexpand=1, repeat=3, app=0.

**Returns:** "all strings concatenated together". The help says `%concat("00",@str)` with `str=5678` gives `005678`, but cMUD 3.34 gives `5678`: a result that reads as a whole number is a number (VERIFIED). zMUD allowed "up to nine parameters"; the cMUD help states no limit.

v3 warning: building a list string with `%concat("{","item1","|","item2","}")` "will create @list as a string variable and not as a stringlist". Use `%list` to convert. Also "Do NOT attempt to create a database variable using the concat function".

**cMUD Compatibility:** the cMUD 3.34 behaviour above is a quirk azMUD copies only with the switch `CmudStringQuirks` on (or in a package that runs as cMUD). Otherwise the result is always text (`%concat("00",5678)` is `005678`; cMUD 3.34 gives the number 5678, VERIFIED).

### %copy
**Syntax:** `%copy(string,start,len)`

**DB params:** p1 String (required) - "The source string S"; p2 Expression (required) - "The starting position of the substring I"; p3 Expression (required) - "The number of characters to return N". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the substring of `len` characters starting at 1-based position `start`.

"If len is missing, then the rest of the characters in the string are returned. If start is less than zero, then the start position is relative to the end of the string instead of the beginning. Note: This is like the PHP substr function, except that CMUD string positions start at one instead of zero."
- `%copy("abcdef",2,3)` = `bcd`
- `%copy("abcdef",2)` = `bcdef`
- `%copy("abcdef",-1)` = `f`

The DB marks len as required, but the help says it may be omitted.

### %count
**Syntax:** `%count(column_,view_)`

**DB params:** p1 String (required) - "The name of the database column to count"; p2 String (optional) - "The View\|Database to search". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the number of values in the specified column that are not null". View argument as for `%average`. Works in database offline mode.

### %countlist
**Syntax:** `%countlist(list)`

**DB params:** p1 String (required) - "String list to be counted". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** a record (table) whose keys are the distinct items of the list and whose values are the number of times each occurs.

Example: with `ToDo = {kill orc|kill goblin|kill orc}`, `#LOOPDB %countlist(@ToDo) {#SHOW %key %val}` displays `kill orc 2` then `kill goblin 1`.

### %crtonl
**Syntax:** `%crtonl(s)`

**DB params:** p1 String (required) - "String to process". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` with "the single CR characters" converted to newlines (CR/LF).

### %db
**Syntax:** `%db(rec,key)`

**DB params:** p1 ListRef (required) - "Database record value list to be searched, or database record number. Leave blank to use current database record"; p2 String (required) - "Key to be searched"; p3 Expression (optional) - "For database records, if missing or 0 (false) then return raw strings, otherwise return formatted strings". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** "the value of the key property of the given record variable". The DB description adds: "Returns null string if key not found in record."

Shortcut forms:
- `@rec.key` returns the key value of record variable `rec`.
- For the current database record (`%rec`), "you can either use %db(%rec,key), or %rec.key, or the shortcut &key". `%db(,Name)` (empty p1) also means the current record ("Leave blank to use current database record").
- p1 may be a database record number such as `20eq`.
- The DB gives an optional p3: "For database records, if missing or 0 (false) then return raw strings, otherwise return formatted strings".

`%db` is useful when the field name is held in a variable (`%db(@VarName,@FieldName)`), because "`@VarName.@FieldName` WILL NOT WORK!". It is "specially optimized". Example: `#ADDKEY MyChar Name Zugg` then `%db(@MyChar,Name)` gives `Zugg`.

### %dbget
**Syntax:** `%dbget(rec_,format_)`

**DB params:** p1 String (required) - "Record to retrieve"; p2 Expression (optional) - "if missing or 0 (false) then return raw strings, otherwise return formatted strings". DB flags: preexpand=2, repeat=-, app=1.

**Returns:** "the database record rec in standard database variable format".

"Rec is the record number, with the optional two-letter database name appended to it. If format is present and is non-zero, the values returned are formatted (for Number fields) otherwise raw data is returned." Example: `#SHOWDB %dbget(20eq)`. It can be combined with `#DBPUT 20eq %dbget(21eq)`.

### %dbitems
**Syntax:** `%dbitems(rec)`

**DB params:** p1 ListRef (required) - "Database variable". DB flags: preexpand=8, repeat=0, app=0.

**Returns:** "a string list of both keys and values in the given database variable", alternating key and value: `Name|Zugg|Race|Dwarf|Level|10`. **[new in cMUD]**

### %dbkey
**Syntax:** `%dbkey(dbvar,n)`

**DB params:** p1 ListRef (required) - "The database variable to access"; p2 Expression (required) - "The index N of the key to retrieve". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** "the key of nth item of the given database variable". The index starts at 1. `%item(dbvar,n)` returns the corresponding value. Example: `%dbkey(@dbvar,1)` = `Name`. **[v3]**

### %dbkeys
**Syntax:** `%dbkeys(rec)`

**DB params:** p1 ListRef (required) - "Database variable". DB flags: preexpand=8, repeat=0, app=0.

**Returns:** "a string list of keys in the given database variable": `Name|Race|Level`, in insertion order in the example. **[new in cMUD]**

UNVERIFIED: key order in general. The `%json` example output `{"Level":20,"Name":"Zugg"}` is sorted by key even though Name was added first, while the `%dbkeys`, `%dbitems` and `%expanddb` examples show insertion order. An implementation has to pick one. Insertion order matches most examples.

### %dblist
**Syntax:** `%dblist(column_,view_)`

**DB params:** p1 String (required) - "Name of database column to return."; p2 String (optional) - "The View\|Database to search". DB flags: preexpand=2, repeat=-, app=1.

**Returns:** "the values in the specified column as a string list". DB: "Blank values are not included, but duplicates are returned. Use %dups to remove duplicates if needed." View argument as for `%average`.

### %dbmax
**Syntax:** `%dbmax(column_,view_)`

**DB params:** p1 String (required) - "Name of column to look for maximum in"; p2 String (optional) - "The View\|Database to search". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the maximum value of the specified column". "The current database record is also set to this record" (`%rec`).

### %dbmin
**Syntax:** `%dbmin(column_,view_)`

**DB params:** p1 String (required) - "Name of column to look for minimum in"; p2 String (optional) - "The View\|Database to search". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** the minimum value of the column. It also sets the current record (`%rec`) to that record.

### %dbvalues
**Syntax:** `%dbvalues(rec)`

**DB params:** p1 ListRef (required) - "Database variable". DB flags: preexpand=8, repeat=0, app=0.

**Returns:** "a string list of values in the given database variable": `Zugg|Dwarf|10`. **[new in cMUD]**

### %dde
**Syntax:** `%dde(_server,topic,_item)`

**DB params:** p1 String (optional) - "The DDE server name"; p2 String (optional) - "The DDE topic name"; p3 String (optional) - "The DDE item name to be fetched". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** data fetched from a DDE server. "Server and Topic are optional if a connection was opened using %ddopen" (sic; the function is `%ddeopen`). Windows-only.

### %ddeclose
**Syntax:** `%ddeclose`

**DB params:** no parameters. DB flags: preexpand=2, repeat=-, app=0.

**Returns:** UNVERIFIED (not stated).

"Close active DDE connection that was opened with %ddeopen." Windows-only.

### %ddemacro
**Syntax:** `%ddemacro(_server,topic,_s)`

**DB params:** p1 String (optional) - "DDE server name"; p2 String (optional) - "DDE topic name"; p3 String (optional) - "DDE macro to execute". DB flags: preexpand=2, repeat=-, app=0.

"Tell the specified dde server to execute the macro in s. Server and Topic are optional if a connection was opened using %ddopen." Windows-only. **Returns:** UNVERIFIED.

### %ddeopen
**Syntax:** `%ddeopen(server,topic)`

**DB params:** p1 String (required) - "DDE server name"; p2 String (required) - "DDE topic name". DB flags: preexpand=2, repeat=-, app=0.

"Open a DDE connection to the specified server and topic. Only one dde connection may be open at a time." Windows-only. **Returns:** UNVERIFIED.

### %ddepoke
**Syntax:** `%ddepoke(_server,topic,_s)`

**DB params:** p1 String (optional) - "DDE server name"; p2 String (optional) - "DDE topic name"; p3 String (optional) - "DDE item name. The fourth parameter is the value of the item being sent.". DB flags: preexpand=2, repeat=-, app=0.

"Send string s to the specified dde server. Server and Topic are optional if a connection was opened using %ddopen." The DB describes p3 as "DDE item name. The fourth parameter is the value of the item being sent", which implies a signature `(server,topic,item,value)`. The help and DB disagree here (UNVERIFIED). Windows-only.

### %defined
**Syntax:** `%defined(s_,type_)`

**DB params:** p1 String (required) - "Name of setting to test"; p2 String (optional) - "Optional setting type to test". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** true if `s` is a defined alias, variable, macro or path.

"The optional type argument can be used to specify the type of setting to test. The type names are the same as used in the #T+ command" (alias, trigger, macro, button, path, variable, status, class, menu, event, module).
Example: `#VAR a {}`, `#VAR b { }`, `#UNVAR c`, then `a:%defined(a) b:%defined(b) c:%defined(c)` gives `a:1 b:1 c:0`. A variable with an empty value is still defined.

### %delete
**Syntax:** `%delete(string,start,n)`

**DB params:** p1 String (required) - "The source string being modified"; p2 Expression (required) - "The starting position for deleting"; p3 Expression (required) - "The number of characters to delete". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the string with n characters starting at position start removed". Positions are 1-based. `%delete("abcdef",2,3)` = `aef`.

### %delitem
**Syntax:** `%delitem(s,list)`

**DB params:** p1 String (required) - "Element to be deleted"; p2 List (required) - "List that element is to be deleted from.". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** the list with item `s` removed. "If there are duplicate items, only the first is removed". `%delItem("kill orc",@ToDo)` on `kill orc|kill goblin|kill orc` gives `kill goblin|kill orc`. It does not modify the variable; assign the result back.

### %delkey
**Syntax:** `%delkey(rec,key)`

**DB params:** p1 Record (required) - "Database record to be modified"; p2 String (required) - "Key to be deleted". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** the modified record with the key property removed. It does not work on `%rec` ("you can't delete fields under program control").

### %delnitem
**Syntax:** `%delnitem(list,n)`

**DB params:** p1 List (required) - "String list"; p2 Expression (required) - "Item number to remove". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** the new list without the nth item. DB: "Does not alter the original list". `%delnitem("a|b|c", 2)` = `a|c`. Note the argument order (list first), which is the reverse of `%delitem`.

### %destroom
**Syntax:** `%destroom()`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the key value of the current speedwalk destination. If the destination has already been reached, -1 is returned." The DB description says "room ID". UNVERIFIED: whether the result depends on `%roommode`.

### %dice
**Syntax:** `%dice(d)`

**DB params:** p1 String (required) - "The dice type in the form xdy where x is the number of rolls, and y is the number of dice sides. An option +/- n can be added to the end.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** a random roll of dice `d`.

"Dice have the format xdy where x is the number of times to roll and y is the number of sides on the dice. An optional +n or -n may be appended to the dice." Example: `%dice(2d6+2)`, and `%dice(6d12+22)` is the "short version" of looping `%random(1,12)` six times and adding 22. The argument is a String kind, so `2d6+2` is not evaluated as an arithmetic expression. Text that is not a dice roll gives 1 for `%dice`, `%diceavg`, `%dicemin` and `%dicemax` (VERIFIED in cMUD 3.34: `%dice(junk)` is 1).

### %diceavg
**Syntax:** `%diceavg(d)`

**DB params:** p1 String (required) - "The dice type in the form xdy where x is the number of rolls, and y is the number of dice sides. An option +/- n can be added to the end.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the average dice roll from the dice d (floating point result)". `%diceavg(2d6+2)` displays 9.0.

UNVERIFIED (conflict): the DB description says "multiplied by 100", a zMUD-era integer convention. The cMUD help and example give a floating result.

### %dicedev
**Syntax:** `%dicedev(d)`

**DB params:** p1 String (required) - "The dice type in the form xdy where x is the number of rolls, and y is the number of dice sides. An option +/- n can be added to the end.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the standard deviation of a dice roll from the dice d (floating point value)". `%dicedev(2d6+2)` displays 2.04: "66% of the time, the dice roll will be within the average (9) plus or minus 2.04". The DB says "multiplied by 100", which conflicts in the same way as `%diceavg`.

The displayed 2.04 is not the exact standard deviation of 2d6, which is sqrt(70/12) = 2.415. cMUD 3.34 computes sqrt(x*(y-1)^2/12) in single precision and does not round: `%dicedev(2d6)` and `%dicedev(2d6+2)` are 2.04124140739441, `%dicedev(1d20)` is 5.48482751846313 (VERIFIED).

### %dicemax
**Syntax:** `%dicemax(d)`

**DB params:** p1 String (required) - "The dice type in the form xdy where x is the number of rolls, and y is the number of dice sides. An option +/- n can be added to the end.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the maximum possible roll. `%dicemax(2d6+2)` = 14.

### %dicemin
**Syntax:** `%dicemin(d)`

**DB params:** p1 String (required) - "The dice type in the form xdy where x is the number of rolls, and y is the number of dice sides. An option +/- n can be added to the end.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the minimum possible roll. `%dicemin(2d6+2)` = 4.

### %doorname
**Syntax:** `%doorname(vNum, direction)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 Direction (required) - "The direction to check for a door". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the name of the door in the specified direction for the specified room". A blank vNum means the current room (DB). The direction may be a non-standard exit name: `%doorname(1, n)`, `%doorname(265, portal)`. The Exits reference page lists it as `%doorname(direction)`.

### %dups
**Syntax:** `%dups(list)`

**DB params:** p1 String (required) - "String list to process". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** "the list with duplicate items removed". The first occurrence is kept and order is preserved: `%dups(Athos|Bertrand|Caesar|Bertrand|Caesar|Bertrand)` = `Athos|Bertrand|Caesar`.

### %ends
**Syntax:** `%ends(s1,s2)`

**DB params:** p1 String (required) - "The primary string S1"; p2 String (required) - "The substring S2". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** true if `s1` ends with `s2`. Example: `%ends(@LineFromMud,".")`. Case-sensitive: `%ends("HELLO","lo")` is 0; `%ends("Hello","")` is 1 (VERIFIED in cMUD 3.34).

### %eval
**Syntax:** `%eval(expression)`

**DB params:** p1 Boolean (required) - "The expression to be evaluated". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the result of evaluating the expression. **[deprecated usage]**

"NB: Do not use this function unless you're sure you have to. While it was used very often in zMUD, most of its uses have been deprecated in CMUD. In CMUD, evaluating an expression is as simple as surrounding it in brackets. Use of this function is inadvisable because its argument is treated as a string and only compiled at runtime, which is slower than simply using brackets." `%eval(10-1)` = 9 and `%eval(10!=1)` = 1.
The help still uses it where it is needed:
- Summing `%color` values.
- Inside `%subregex` replacement strings, where `\1` has to be substituted before evaluation.
- In `#VARFUNC` bodies, because inline function arguments are "just expanded and not evaluated".

UNVERIFIED: whether "brackets" in that text means `(...)` or the zMUD `[...]` syntax, which another help article says was removed. The examples use `(...)`.

**cMUD Compatibility:** cMUD 3.34 works out whole-number `+`, `-` and `*` in floating point past 2^53 and gives 0 past 2^63 (VERIFIED). azMUD is exact unless `CmudBigNumbers` is on or the script is in a package that runs as cMUD (language reference §5).

### %exec
**Syntax:** `%exec(string)`

**DB params:** p1 String (optional) - "Command 1"; p2 String (optional) - "Command 2"; p3 String (optional) - "Command 3". DB flags: preexpand=2, repeat=3, app=0.

**Returns:** "executes string as commands and returns results separated by | character". DB: "Any results normally sent to the MUD are returned separated by the | character".

Example: `%exec("#LOOP 10 {#IF (%mod(%i,2)) {odd} {even}}")` = `odd|even|odd|...`. So text that would be sent to the MUD is captured instead of sent. The DB lists up to three command parameters and marks them as repeating. The string is compiled at runtime ("bypassing the normal compile procedure ... usually slower").

### %exp
**Syntax:** `%exp(n_,level_)`

**DB params:** p1 Expression (required) - "Subexpression number to return. Starts at 0 and gets incremented with each left paren ("; p2 Expression (optional) - "Stack level to return result from. If omitted, current expression stack is used. 0 refers to current stack, 1 refers to next outer stack, etc.". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** "the nth sub-expression value from the previous expression that was evaluated. If no argument is specified, then the value of the entire previous expression is returned (same as n=0)." **[new in cMUD]**
- "Parenthesis are used to indicate sub-expressions." DB: "Starts at 0 and gets incremented with each left paren (".
- `level`: "the stack level to return results from. If omitted, the default value of 0 is used to access the current stack level. 1 would return subexpressions from the previous stack level, 2 from the stack level above that, etc."
- Example: `a=123`, `b=999`, then `#IF ((@a) AND (@b)) {#SHOW %exp %exp(1) %exp(2)}` displays `1 123 999`.
- Short-circuit: "In the case of AND, once a subexpression evaluates to False (0), then the remaining subexpressions are not evaluated. In the case of OR, once a subexpression evaluates to True (1), then the remaining subexpressions are not evaluated." So `#IF ((@a) OR (@b)) {...}` displays `123 123`, and `%exp(2)` is null.

Note that for OR the whole expression's value is `123` (the value of the first true operand), not `1`. UNVERIFIED: whether `OR` generally returns the operand value rather than a boolean 1.

### %expand
**Syntax:** `%expand(s_,level_)`

**DB params:** p1 Literal (required) - "String to expand"; p2 Expression (optional) - "Number of levels to expand. 0 is normal and is used if parameter is missing. -1 only expands [] and <>". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` with variables and functions expanded. cMUD 3.34 no longer has zMUD's `<...>` and `[...]` expansions: with level -1 or -3, in an expression the references are expanded once and the brackets stay (`%expand("v <@a> [@a+1]",-1)` is `v <5> [5+1]` for a = 5), and in text nothing changes (VERIFIED).

"The optional level parameter specifies how much to expand. If omitted or zero, the argument is recursively expanded until it doesn't contain anything left to expand. To expand the string N times, use the number N as the level." Special levels:
- `-1`: "the <> and [] syntax is expanded only"
- `-2`: "the string is expanded as a trigger pattern (which changes the meaning of the [] characters for example)"
- `-3`: "the <> syntax is expanded for a trigger pattern"

cMUD source (checked 2026-11-30): N counts **variable lookups**, not passes. Each lookup uses one; the last gives the variable's stored text. With `a=1;#VARFUNC b @a;#VARFUNC c @b`, `%expand(@c,1)` is `@b`, `%expand(@c,2)` is `@a`, and `%expand(@c)` is 1.

Example: with `#VAR zuggsoft "Zugg's virtual home."` and `#VAR email "zugg@zuggsoft"`, `#SHOW w/o expand: @email` displays `zuggZugg's virtual home.`, while `%expand(@email,1)` displays `zugg@zuggsoft`. The example appears to show that `#SHOW` of plain text re-expands `@zuggsoft` inside the variable's value, while level 1 stops after one expansion. UNVERIFIED: the exact recursive-expansion semantics of `#SHOW`. p1 is a Literal kind, so `%expand` itself controls all expansion of its argument.

### %expanddb
**Syntax:** `%expanddb(dbvar,delim_,valuedelim_)`

**DB params:** p1 String (required) - "database string to process"; p2 String (optional) - "String to put between each key/value pair. If omitted, a \| is used"; p3 String (optional) - "String to put between keys and values. If omitted, a = is used.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the record formatted as text: "puts the delim string between each key/value pair. The optional valuedelim is used to put a string between each key name and value (default is = if omitted)." The DB gives `|` as the default for `delim`.
- `%expanddb(@Char,",")` = `Name=Zugg,Class=Warrior,Level=27`
- `%expanddb(@Char,%crlf,": ")` puts one `Key: value` per line.

### %expandlist
**Syntax:** `%expandlist(list,delim)`

**DB params:** p1 String (required) - "The string list to process"; p2 String (optional) - "The delimiter to put between each element. If omitted, a space is used". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the given list and replaces the normal | delimiter with the delim string given". `%expandlist(@List," ")` = `a b c` and `%expandlist(@List," , ")` = `a , b , c`. The DB gives a space as the default delimiter.

### %filesize
**Syntax:** `%filesize(filenum)`

**DB params:** p1 FileNumber (required) - "File number to return size of". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** "the number of lines or number of records in the filenum file (opened with the #FILE command)". A slot that is not open gives "" (VERIFIED in cMUD 3.34).

### %find
**Syntax:** `%find(s_,view,column_)`

**DB params:** p1 String (required) - "String to search database for. By default, the first column of the current view is searched for records containing this substring"; p2 String (optional) - "Name of view\|database to search. If missing or null, current view and database is used."; p3 String (optional) - "Name of column to search. Default is first column. Can also be a number representing the column to search". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "a list of records in a database whose first column contains the string s". "If view is specified, it is a string list whose first value is the name of the View to search, and optional second item is the two-character database name. Column is the name of the column to search instead of the first column and is optional. The string list that is returned is a list of record numbers with the database name attached."
- DB: the column "Can also be a number representing the column to search".
- Example: `%find("blue",Potions)` gives `8eq|20eq`.
- With no database open, cMUD 3.34 returns "" and the script goes on (VERIFIED: `%find(b,"a|b")`). The other database functions (`%query`, `%numrec`, `%viewrec`, `%count`, `%dblist`, `%average`, `%stdev`, `%dbmax`, `%dbmin`) do the same in azMUD.
- Works in database offline mode. The equivalent command is `#FIND`: "If the first column is a number field, the number must match the #FIND argument exactly."

### %float
**Syntax:** `%float(value)`

**DB params:** p1 Expression (required) - "Value to convert". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the value as a floating-point number (double precision in cMUD). Example: `%float(@a)/2` forces a floating-point division.

### %format
**Syntax:** `%format(f_,a,b,c..._)`

**DB params:** p1 String (required) - "The format string. Format syntax is %w.dx where w is the width of the field, .d is the number of decimal places for numeric fields, and x is the format specifier. Specifiers include:g - general, s - string, n - number (with commas), f - fixed number, m"; p2 String (optional) - "First parameter to be formatted"; p3 String (optional) - "Second parameter to be formatted". DB flags: preexpand=1, repeat=3, app=0.

**Returns:** a formatted string. cMUD 3.34 also has `&x` (hexadecimal, upper case: `%format("&5x",42)` is `   2A`), drops a `&` that ends the format (`%format("&d &",7)` is `7 `) and gives "" for any other `&` that does not start a field (`%format("&d & more",7)` and `%format("a & b")`) (VERIFIED).

"Format strings consist of a string of characters, with special format specifiers of the type `&w.dx` where `w` is the width of the field, `d` is the number of decimal places, and `x` is the format type." Types:

| x | meaning |
|---|---|
| `e` | scientific notation (full format) |
| `f` | floating point (defaults to 2 decimal places) |
| `g` | scientific notation (abbreviated) |
| `m` | money (defaults to 2 decimal places) |
| `n` | number (commas every 3 digits, defaults to 2 decimal places) |
| `s` | string |
| `d` | integer (decimal). "Same as n but without the commas" |

- "You can also use the syntax %format(n,x) to format a floating point number x with only n decimal points."
- "Special width modifier - switches from right justification to left." The modifier character was lost in the extracted help. UNVERIFIED: it is presumably `-` (as in `&-10s`).
- "Any error in the format parameters will cause format to return null."
- The DB description writes the specifier as `%w.dx`, but the help examples use `&`.

Examples:
- `%format("&10.0n",123456)` gives `123,456` padded with 3 leading spaces.
- `%format("&3.0f &s",123,"coins")` gives `123 coins`.
- `%format(2,1.23456)` gives `1.23`.

UNVERIFIED: the currency symbol for `m` (probably locale-dependent), and whether `d` with no `.d` has zero decimals.

### %getglobal
**Syntax:** `%getglobal(name)`

**DB params:** p1 Name (required) - "The name of the global variable". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the value of a global variable stored in the INI file (`CMUD.INI`, section `[User]`).

"A variable stored with %getglobal can only be set with %setglobal and has no relationship with other variables stored in your package files. This is different to the #GVAR command, which has been removed."

### %grep
**Syntax:** `%grep(filenum,pattern)`

**DB params:** p1 FileNumber (required) - "The file number to search"; p2 String (required) - "The pattern to be tested". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** a string list of the lines in file `filenum` that match `pattern`.

cMUD source: the search runs from the current read position to the end, then rewinds; the result is expanded with the call's own arguments as `%1..%n`, so a line `Passed: %3 %4` comes back from `%grep(1,"3",abc,def)` as `Passed: abc def`.

Example: with a file holding 1..99, one per line, `%grep(1,"[35]$")` = `3|5|13|15|...|95`. The pattern uses zScript trigger-pattern syntax (`[range]`, `$`).

### %gsl
**Syntax:** `%gsl(character)`

**DB params:** p1 String (required) - "GSL variable to return ('A'..'Z','a'..'z')". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the value last assigned to this GSL code character". For example, `%gsl(X)` returns current hit points on a GSL-enabled MUD (Simutronics). DB: "GSL variable to return ('A'..'Z','a'..'z')".

### %handle
**Syntax:** `%handle(name)`

**DB params:** p1 WindowName (required) - "Name of window to return handle of, or the window number". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the numeric window handle of the named window. "Used by plugins... System windows such as AutoMapper and Database are not detected by this function." DB: the argument may also be "the window number". OS-specific. azMUD has no window handles and gives 0, as cMUD 3.34 does for a window name it does not know.

### %hexcolor
**Syntax:** `%hexcolor(n)`

**DB params:** p1 Expression (required) - "Color value". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** an HTML `#RRGGBB` string for a Windows colour value (`#BBGGRR`). It can be used to set an MXP colour. Example: `%hexcolor(%colorname(gold))` = `#FFD700`. **[v3]**

### %hexnum
**Syntax:** `%hexnum(s)`

**DB params:** p1 String (required) - "Hex string to convert". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** the decimal value of a hex string. `%hexnum("FF")` = 255. **[v3]** cMUD 3.34 counts a character that is not a hex digit as -1 and gives the low 32 bits, unsigned: `%hexnum(g)` is 4294967295, `%hexnum(xyz)` 4294967023, `%hexnum(12g)` 287, `%hexnum(1ffffffff)` 4294967295 (VERIFIED).

**cMUD Compatibility:** the cMUD 3.34 behaviour above is a quirk azMUD copies only with the switch `CmudStringQuirks` on (or in a package that runs as cMUD). Otherwise text that is not hex gives 0, and a `0x`, `$` or `#` prefix is allowed (cMUD 3.34 counts a non-hex character as -1 in 32 bits: `%hexnum(12g)` is 287, VERIFIED).

### %hexstr
**Syntax:** `%hexstr(i)`

**DB params:** p1 Expression (required) - "Decimal number to convert to hex"; p2 Expression (optional) - "Optional number of hex digits to return". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** the hex string for a number. `%hexstr(255)` = `FF`. The DB adds an optional p2, the "number of hex digits to return". **[v3]** UNVERIFIED: upper case and no padding by default (the example shows `FF`).

### %htmldecode
**Syntax:** `%htmldecode(s)`

**DB params:** p1 String (required) - "String to decode". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** `s` with HTML entities decoded. It is the reverse of `%htmlencode`. **[new in cMUD]**

### %htmlencode
**Syntax:** `%htmlencode(s)`

**DB params:** p1 String (required) - "String to encode". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** `s` with "any < > & characters" encoded as HTML entities. **[new in cMUD]** Note that `#SHOW` of the result displays `<` and `>` again, "because the CMUD window recognizes many HTML tags".

### %iconstate
**Syntax:** `%iconstate(_value_)`

**DB params:** p1 Expression (optional) - "If present, a value from 1 to 5 specifying the new application icon. If missing, simply return the current value. 1=normal, 2=green, 3=red, 4=yellow, 5=connecting.". DB flags: preexpand=2, repeat=0, app=0.

**Returns:** the current icon state.

"Set or return the state color of the main application icon." Values: 1 normal, 2 green, 3 red, 4 yellow. The DB adds 5 = connecting. **[new in cMUD]**

### %if
**Syntax:** `%if(expression,true-value,false-value)`

**DB params:** p1 ExpressionStore (required) - "Expression to be tested"; p2 ExpressionStore (optional) - "True-value"; p3 ExpressionStore (optional) - "False value". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `true-value` if the expression is true, otherwise `false-value`. The Logic reference page shows both values as optional. UNVERIFIED: an omitted value presumably gives an empty result.

Examples:
- `#ALIAS ccc {cast %if("%1"="darker",sanct,fireball) %1}`
- `%if(%i\2=0,green,"blue,bold")`
- `#LOOP 40 {%if(%i<=20,n,s)%if((%i>15) AND (%i<=30),w,o)}` shows two function results joined into one command word.

All parameters are ExpressionStore. UNVERIFIED: whether only the chosen branch is evaluated (section 1.4).
Note: in `"%1"="darker"`, `%1` inside quotes is expanded in the help's own example, even though the help elsewhere says variable references are not expanded within quotes. UNVERIFIED: `%1..%99` inside quoted strings within expressions may be a special case, or the example predates the change.

**cMUD Compatibility:** cMUD 3.34 tests only the low 32 bits of a whole-number condition (4294967296 is false; VERIFIED). azMUD tests all 64 bits unless `CmudTruth32` is on or the script is in a package that runs as cMUD (language reference §5.1).

### %insert
**Syntax:** `%insert(item,string,start)`

**DB params:** p1 String (required) - "Substring P"; p2 String (required) - "Source string S"; p3 Expression (required) - "Position I to insert substring". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `string` with `item` inserted at 1-based position `start`. `%insert(",",1234,2)` = `1,234`.

### %int
**Syntax:** `%int(value)`

**DB params:** p1 Expression (required) - "Value to convert to integer.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the value as an integer. "Floating point values are truncated."

### %inwalk
**Syntax:** `%inwalk`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** true "if there are still directions to be processed by the mapper during a speedwalk".

### %isfloat
**Syntax:** `%isfloat(value)`

**DB params:** p1 Expression (required) - "Value to test.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** true if the value is a valid floating-point number. UNVERIFIED: whether integers count as floats.

### %iskey
**Syntax:** `%iskey(rec,key)`

**DB params:** p1 ListRef (required) - "Database record to query"; p2 String (required) - "Key to search for". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the key number if the key exists in the record, otherwise returns zero (false)". "This function is not case-sensitive." Examples: `%iskey("1sa","Level")` (a database record number), `%iskey(@RecordVar,"abc")`. The key number is its 1-based position. In cMUD 3.34 it is the key's place in SuperObject's hash order instead (`%iskey("Name=Zugg|Level=20",level)` is 1; VERIFIED): a bug azMUD copies only with the cMUD Compatibility switch `CmudTableOrder` on (which also stores tables in that order), or in a package that runs as cMUD.

### %ismember
**Syntax:** `%ismember(s,list)`

**DB params:** p1 String (required) - "The element to be tested for"; p2 ListRef (required) - "The list of elements separated by \|". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** 0 (false) if `s` is not a member of the list, otherwise "the item number (position of s in the list)" (1-based).
- "Testing a value in a string list using %ismember is significantly faster when a string list is sorted using #SORT."
- `%ismember("abc","def|ghi jk|abc")` = 3.

UNVERIFIED: case sensitivity (`%iskey` is documented as not case-sensitive; `%ismember` has no statement). Also see the `(?MEMBER)` feature of `%subregex`.

### %isnumber
**Syntax:** `%isnumber(s)`

**DB params:** p1 Expression (required). DB flags: preexpand=0, repeat=-, app=0.

**Returns:** true "if s represents a valid number". Example:
- `#VAR a {}`, `#VAR b {-0}`, `#VAR c {3+5}`, `#MATH d {3+5}`
- `%isnumber(@a)`=0, `%isnumber(@b)`=1, `%isnumber(@c)`=0, `%isnumber(@d)`=1.

The DB says "(an integer value)" and marks p1 as Expression kind. cMUD 3.34: `%isnumber(1.5)` is 0, while `-3`, `1e3` and ` 4` are 1 (VERIFIED). Use `%isfloat` for numbers with a decimal point.

### %isvalue
**Syntax:** `%isvalue(rec,value)`

**DB params:** p1 ListRef (required) - "Database variable"; p2 String (required) - "Value to search for". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** "the position of the value in the database record for use with %item to retrieve the key", or 0. **[new in cMUD]**

Example: `%isvalue(@dbvar,"Dwarf")` = 2, and `%dbkey(@dbvar, %isvalue(@dbvar,"Dwarf")) = %item(@dbvar, %isvalue(@dbvar,"Dwarf"))` displays `Race = Dwarf`.

### %item
**Syntax:** `%item(list, n)`

**DB params:** p1 ListRef (required) - "The source list"; p2 Expression (required) - "The number of the item to return (numbers start at 1)". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** "the nth item of the given stringlist" (1-based). `%item("Athos|Bertrand|Caesar",3)` = `Caesar`. A record (or text in record form) gives its `key=value` item: `%item("Name=Zugg|Race=Dwarf",2)` is `Race=Dwarf` (VERIFIED in cMUD 3.34).

"As of version 2.06, this function can also be used to retrieve the nth value in a database variable (to return the nth key, see %dbkey)." UNVERIFIED: the result for an out-of-range `n` (presumably empty) and for negative `n`.

### %json
**Syntax:** `%json(var)` / `%json(string)`

**DB params:** p1 String (required) - "JSON creation string, or name of JSON variable to dump". DB flags: preexpand=8, repeat=0, app=0.

**Returns:** a JSON string, or a list/table.

"When a variable name is given, this function returns the JSON string format of the string list or database variable/table. If a string argument is given, this function will construct the corresponding string list or database table from the JSON data string." **[v3]**
- `%json(@dbvar)` = `{"Level":20,"Name":"Zugg"}`.
- A string list gives a JSON array (see `%list`).
- `db = %json("{""Level"":20,""Name"":""Zugg""}")` then `@db.Name` = `Zugg`. Quotes are doubled only when the JSON is written literally in a script.

UNVERIFIED: how cMUD tells the two modes apart. p1 is a String kind, so it probably checks whether the value is already a list/table or parses as JSON text. cMUD 3.34 as installed returned its input unchanged for both forms (`%json("a|b")` is `a|b`), so azMUD's conversion is an extension (§5.1). The help says `%json(@s)` of a plain string that contains `|` "shows that the variable is still a normal literal string", so a plain string gives its JSON string form.

### %lastdir
**Syntax:** `%lastdir()`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the current direction on the mapper command stack". The DB says "the next direction in the mapper queue". Example use: `#TRIGGER {The door is closed} {#DOOR %lastdir;#NODIR}`.

### %left
**Syntax:** `%left(string,len)`

**DB params:** p1 String (required) - "String S"; p2 Expression (required) - "Number of characters to return (N)". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the leftmost len characters of the string". `%left("abcdef",2)` = `ab`.

Memory aid from the help: `%left(s,n)` + `%right(s,n)` = `s`, and `%leftback(s,n)` + `%rightback(s,n)` = `s`.

### %leftback
**Syntax:** `%leftback(string,fromend)`

**DB params:** p1 String (required) - "String S"; p2 Expression (required) - "number of characters from end of string (N)". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the leftmost part of string until fromend characters from the end", that is, all but the last `fromend` characters. `%leftback("abcdef",2)` = `abcd`.

### %len
**Syntax:** `%len(s)`

**DB params:** p1 String (required) - "String S". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the length of `s`. `%len("ab de")` = 5.

### %line
**Syntax:** `%line(num)`

**DB params:** p1 Expression (required) - "Number of lines before the current line. 0 is the current line, 1 is the previous line, etc". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** text from a previous line on the screen. "num is the number of lines before the current line to return. If zero, then the current line is returned. If 1, then the previous line is returned, etc." **[new in cMUD]** Do not confuse it with the `%line`/`%line2`/`%line3` predefined variables.

### %list
**Syntax:** `%list(string_, delim, stripnulls_)`

**DB params:** p1 String (required) - "String value to convert"; p2 String (optional) - "Delimeter character"; p3 Expression (optional) - "Set to 1 to allow null values". DB flags: preexpand=8, repeat=0, app=0.

**Returns:** a proper string list or database variable (table) built from a string. **[v3]**
- "Forces the string to be converted to a proper string list or database variable. CMUD normally creates string lists and database variables automatically when using the syntax {item1|item2|item3...} or {key1=value1|key2=value2...} directly with the variable assignment. However, in some cases you might have this string syntax stored in a string variable and need to create the proper array/table structure."
- "The optional "delim" argument can be used to convert non-standard string lists that use something other than the | character for the delimiter."
- "If the optional "stripnulls" argument is true (1), then null values in the list will be removed. This would allow you to treat multiple consecutive delimiters as a single delimiter."

Examples:
- `s = "item1|item2|item3"`: `%json(@s)` shows a literal string, but `list = %list(@s)` then `%json(@list)` shows an array.
- `%list("word1    word2   word3"," ",1)` gives 3 items.

UNVERIFIED (conflict): the DB describes p3 as "Set to 1 to allow null values", the opposite of the help. Follow the help.

### %literal
**Syntax:** `%literal(s)`

**DB params:** p1 Literal (required) - "String to be passed through". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the parameters untouched by expansion or evaluation" (p1 is a Literal kind). It is used in the `%stripq` example `#FUNC test {%literal(%1)}` to show exactly what was passed. In an assignment cMUD 3.34 expands the argument (`zr = %literal(@v)` stores the value of `@v`); in text and conditions it stays as written (VERIFIED).

### %look
**Syntax:** `%look(_command_)`

**DB params:** p1 String (required) - "Name of MUD Look command". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the look command used by the mapper, or sets it to the specified command string".

### %lower
**Syntax:** `%lower(s)`

**DB params:** p1 String (required) - "String S". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` in lower case. `%lower("this IS a test.")` = `this is a test.`

### %mapfilter
**Syntax:** `%mapfilter(_SQLstring_)`

**DB params:** p1 String (optional) - "Filter to set. If empty, filter is cleared". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** the current filter (with no argument: `#ECHO %mapfilter`).

"Sets or returns the current filter used for manipulating rooms via scripting commands. Normally, all rooms in the entire map are available for scripting. So, %numrooms() will return the total number of rooms on the map. By using %mapfilter, you can limit the rooms that are used in the scripting. Filter is an ADO database filter expression ... Name is the room name, Desc is the room description, ZoneID is the zone number, etc."
- "You cannot mix "and" and "or" statements in a single filter."
- To clear the filter, "use a null string for the filter".

Example:
```
#CALL %mapfilter(%concat("ZoneID = ",%zonenum()))
#LOOP %numrooms {#SHOW %roomname(%mapvnum(%i))}
#CALL %mapfilter("")
```
v3 note: the v3 mapper uses SQLite instead of ADO. UNVERIFIED: the exact filter dialect (field names such as `ZoneID`, `Name` and `Desc` are given by the help).

### %maplocked
**Syntax:** `%maplocked(_value_)`

**DB params:** p1 Expression (optional) - "If 0, unlock the map (prevent changes), if 1, lock the map. If omitted, return current lock value.". DB flags: preexpand=2, repeat=-, app=1.

**Returns:** the lock state, "or null if AutoMapper is closed".

"Sets or returns the maplocked state. When locked changes can not be made to the map. This state is automattically changed when switching to and from MapMode." `#CALL %maplocked(0)` turns the lock off. The DB wording ("If 0, unlock the map (prevent changes)") is garbled; follow the help: 1 = locked.

### %mapquery
**Syntax:** `%mapquery(_SQLstring_)`

**DB params:** p1 String (required) - "SQL WHERE clause". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "a string list of room ID numbers for the matching rooms". The Automapper reference page says "room keys".

"Executes the SQL query string (WHERE clause)... Spaces in the argument may be stripped if they aren't quoted."
- `%mapquery("[Name] LIKE '%road%'")` gives something like `3|45|56|67`. "The % character is the SQL wildcard character". Note that `%road%` inside the quoted string is not treated as a function call.
- `#FORALL @Path {#SHOW %roomname(%i)}` loops over the result.
- `%mapquery(%concat("Zoneid=",%zonenum," AND Name='The West Road'"))` builds a more complex string.

### %mapvnum
**Syntax:** `%mapvnum(number|id)`

**DB params:** p1 Expression (required) - "Absolute room number (1..%numrooms)". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** the virtual room number for a filter index. "Same as roomvnum. Convert current filter room number to a virtual room number. The absolute number for rooms ranges from 1 to %numrooms. All of the other room functions require a virtual room number or id, rather than the filter number. Note: Returns room key if %roommode is set."

Example: `#LOOP %numrooms {#ECHO %roomname(%mapvnum(%i))}`. See the terminology under `%roomkey`.

### %match
**Syntax:** `%match(s,pattern_,var1,var2,...varN,varN+1_)`

**DB params:** p1 String (required) - "String to test"; p2 Pattern (required) - "Pattern (see Trigger pattern syntax)"; p3 VarName (optional) - "Name of variable to store first captured string. List as many variable names as there are captured strings to store.". DB flags: preexpand=0, repeat=3, app=0.

**Returns:** the 1-based position of the match in `s`, or 0 if there is no match.

"test to see if string s matches the given Pattern" (zScript trigger-pattern syntax; see "Pattern Matching" below). "The optional VarN arguments contain the names of variables to store any captured subpatterns (subpatterns surrounded by parenthesis). The additional VarN+1 variable name can be specified to hold the length of the matched pattern."
- "The ($localvar:wildcard) syntax detailed here won't work in %match. You can use a local variable name instead of a normal variable - %match will implicitly declare the local variables before giving them values."
- `%match("Zugg says Hi","(%w) says (*)",Name,Message,X)` displays 1 and sets `@Name`="Zugg", `@Message`="Hi" and `@X`=12 (the match length).
- `%match("Zugg says hi","(%w) says (*)",$Name,$Message,$X)` does the same with local variables.

The DB description says "Returns 1 if the string matches". The help says it returns the position. Related: `#TRIGGER`, `%regex`, `%subregex`.

**Pattern Matching reference** (article `cmud_pattern_match`; applies to `%match`, `%grep`, `=~`/`LIKE`, and trigger patterns):

| token | matches |
|---|---|
| `*` | any number (even none) of characters or white space |
| `?` | a single character |
| `%d` | any number of digits (0-9) |
| `%n` | a number that starts with a + or - sign |
| `%w` | any number of alpha characters (a-z) (a word) |
| `%a` | any number of alphanumeric characters (a-z,0-9) |
| `%s` | any amount of white space (spaces, tabs) |
| `%x` | any amount of non-white space |
| `%y` | same as `%x` but matches start and end of line |
| `%p` | any punctuation |
| `%q` | same as `%p` but matches start and end of line |
| `%t` | a direction command |
| `%e` | ESC character for ansi patterns |
| `[range]` | any amount of characters listed in range (`[abc]`, `[a-c]`) |
| `^` / `$` | anchor to beginning / end of line. `$` alone matches a blank line, and `$` in the middle matches a line boundary (multi-line) |
| `(pattern)` | save the matched text in `%1`..`%99`. `($name:pattern)` saves it to a local variable (triggers only, not `%match`) |
| `~` | quote the next character. `~~` matches a quote character |
| `{val1\|val2\|...}` | any of the strings. No other wildcards are allowed inside |
| `@variable` | any of the strings or keys of a string list or record variable |
| `{^string}` | do not match the string |
| `&nn` | exactly nn characters (fixed width) |
| `&VarName` | assign the matched string to the variable. Uses `*` by default. `&%dVar` or `&[012]Var` sets the wildcard, `&{Var}` delimits the name, and `&rec.Field`, `&7.Field` and `&.Field` work with records. It counts as a `()` capture |
| `%/regex/%` | an embedded regular expression (v2.0) |
| `%%function()` | "runs any CMUD function" (v2.06) |

"You can also include variables in your pattern, and the name of the variable will be replaced with its value before the pattern match is performed." "CMUD Patterns are compiled into regular expressions."

### %max
**Syntax:** `%max(a,b_,c,d..._)`

**DB params:** p1 Expression (required) - "Value 1"; p2 Expression (required) - "Value 2"; p3 Expression (optional) - "Value 3". DB flags: preexpand=1, repeat=3, app=0.

**Returns:** the maximum value of the parameters. `%max(2,9,10,5+3,-6)` = 10 (the arguments are expressions). The `%replace` help shows a list turned into arguments: `%max(%replace(@priceList,"|",","))` = 9764. This implies that when a single argument expands to comma-separated text, the text is split into several arguments. UNVERIFIED: the general re-splitting rule. It may only apply to variadic numeric functions (preexpand=1).

### %mcp
**Syntax:** `%mcp(command)`

**DB params:** p1 String (required) - "MCP command name". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the values assigned to this MCP command. The result is a database variable containing keys and values." The special command "mcp-negotiate" returns a record whose `list` key "contains a list of MCP packages supported by the current MUD server". Example: `#SHOWDB %mcp("dns-mud-moo-org-simpleedit-content")`.

### %min
**Syntax:** `%min(a,b_,c,d..._)`

**DB params:** p1 Expression (required) - "Value 1"; p2 Expression (required) - "Value 2"; p3 Expression (optional) - "Value 3". DB flags: preexpand=1, repeat=3, app=0.

**Returns:** the minimum value. `%min(2,7-019,-10,-2-14,99)` = -16. Note that `019` is read as decimal 19.

### %mod
**Syntax:** `%mod(a,b)`

**DB params:** p1 Expression (required) - "number a"; p2 Expression (required) - "number b". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "a modulus b. This is the remainder after dividing a by b." `%mod(8,3)` = 2 and `%mod(8,4)` = 0. The same operation as the `\` operator (`%i\2`). UNVERIFIED: the sign of the result for negative operands, and whether division by zero gives an error.

**cMUD Compatibility:** cMUD 3.34 gives 0 for `%mod(a,0)` (VERIFIED). azMUD raises "division by zero" unless `CmudDivideByZero` is on or the script is in a package that runs as cMUD.

### %mss
**Syntax:** `%mss(expression_, language_)`

**DB params:** p1 String (required) - "Expression to evaluate"; p2 String (optional) - "Language to use. Defaults to VBScript.". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the result of evaluating the expression with the Microsoft Script Control ("VBScript, Javascript"). The language defaults to VBScript. "Each argument is a string so remember to quote them." Example: `#SCRIPT {function test(x,y):test=x+y:end function}` then `%mss("test(1,2)")` = 3. Windows-only.

### %nextdir
**Syntax:** `%nextdir`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the next direction to be sent when speedwalking. Useful when you use #PAUSE to pause a slow walk and need to know which direction will be sent by the next #STEP command. If you are in the middle of a speedwalk using the mapper, the next direction in the queue is returned."

### %nextroom
**[no help article]**

**Syntax (from DB):** `%nextroom`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** DB: "the Room ID of the next room in the mapper speedwalk queue."

### %nltocr
**Syntax:** `%nltocr(s)`

**DB params:** p1 String (required) - "String to convert". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` with newlines (CR/LF) converted to single CR characters ("the Status window only wants CR between lines"). Example: `#STW + %nltocr(%clip())`.

### %norm
**Syntax:** `%norm(Value)`

**DB params:** p1 Expression (required) - "Value to normalize". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the value normalised "so that it can be compared with other values". DB: "Rounds the value to 6 decimal places." cMUD 3.34 rounds in single precision: `%norm(1.0/3.0)` is 0.333332985639572 and `%norm(2.0/3.0)` 0.666666984558105 (VERIFIED).

The help examples show single-precision artefacts: `[1.0/3.0]` gives `0.333333343267441` and `%norm(1.0/3.0)` = `%norm(4.0/3.0-1.0)` = `0.333332985639572`. Those examples predate the switch to double precision ("floating values are now double-precision"). UNVERIFIED: the exact output. Rounding to 6 decimals is the intended behaviour.

### %null
**Syntax:** `%null(_string_)`

**DB params:** p1 String (optional). DB flags: preexpand=0, repeat=-, app=0.

**Returns:** true if `string` is the null string. "If string is left out then it returns a null string."

Example: `#VAR a {}`, `#VAR b { }`, `#UNVAR c`, then `%null(@a)`=1, `%null(@b)`=0 (a space is not null) and `%null(@c)`=1 (undefined is null).

### %number
**Syntax:** `%number(s)`

**DB params:** p1 String (required) - "String to convert". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** a numeric string converted to a number. `%number(" +007")` = 7. `%number(" 1+007")` = 0, "because the string is not simply numeric". Leading spaces and a sign are allowed. Invalid input gives 0.

### %numbuttons
**Syntax:** `%numbuttons()`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the number of buttons currently defined". The Settings reference page adds "in all windows".

### %numitems
**Syntax:** `%numitems(s)`

**DB params:** p1 ListRef (required) - "The list to test"; p2 String (optional) - "Optional delimiter between items in list"; p3 Expression (optional) - "Of not omitted and not zero, compress multiple delimeters". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the number of items in string list `s`. `%numitems(Athos|Bertrand|Caesar)` = 3.

The DB adds optional p2, a delimiter ("Optional delimiter between items in list"), and p3 ("If not omitted and not zero, compress multiple delimeters"). UNVERIFIED: these are not in the help. Also UNVERIFIED: whether `%numitems("")` is 0.

### %numkeys
**Syntax:** `%numkeys(rec)`

**DB params:** p1 ListRef (required) - "The database record to query". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the number of keys in a database record or record variable". Examples: `%numkeys("1sa")`, `%numkeys(@RecordVar)`.

### %numparam
**Syntax:** `%numparam()`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the number of parameters passed to an alias or function". `#ALIAS testParam {#SAY %numParam()}`, then `testparam 123 "456 789" {abc def}` displays 3. So quoted and braced groups each count as one parameter when an alias is called from the command line. Lua: `zs.numparam`.

### %numrec
**Syntax:** `%numrec(_View_)`

**DB params:** p1 String (optional) - "The View\|Database to query". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the number of records in the current database view". The View argument is a View\|Database string list.

### %numrooms
**Syntax:** `%numrooms()`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the number of rooms in the current map filter" (`%mapfilter`). zMUD described it as "in the current zone".

### %numwords
**Syntax:** `%numwords(string_,delimiter_)`

**DB params:** p1 ListRef (required) - "String S"; p2 String (optional) - "Delimeter between words. If omitted, a space is assumed"; p3 Expression (optional) - "If not omitted and non zero, multiple delimeters are compressed.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the number of words in string, delimited by string delimiter (if delimiter is missing, a space is used as the word delimiter)".
- `%numwords("This is a test.")` = 4.
- `%numwords("Emergency +++ Enemies +++ Fire+Water elementals","+++")` = 3, so a multi-character delimiter is matched as a whole string.
- The DB adds p3: "If not omitted and non zero, multiple delimeters are compressed." UNVERIFIED.
- With the default delimiter the text is trimmed and every single space separates: `%numwords("a b  c")` is 4 and `%numwords(" a b")` is 2 (VERIFIED in cMUD 3.34).

**cMUD Compatibility:** the cMUD 3.34 behaviour above is a quirk azMUD copies only with the switch `CmudStringQuirks` on (or in a package that runs as cMUD). Otherwise a run of spaces is one separator (`%numwords("a b  c")` is 3; cMUD 3.34 gives 4, VERIFIED).

### %numzones
**Syntax:** `%numzones()`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** the number of zones in the map.

### %packages
**Syntax:** `%packages(windowname[,newlist])`

**DB params:** p1 String (optional) - "Name of window/module to query. If omitted, current window is used"; p2 String (optional) - "String list of packages to enable for the window/module. If omitted, the current list is not changed.". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** the list of packages enabled for a window/module.

"Set or return the list of packages enabled for a window/module. If the name of the window/module is omitted, the current window is used. If the packagelist is omitted, the current list of packages is returned unchanged. Otherwise the packagelist contains a string list of packages to enable."
- `%packages(%curwin)` and `%packages()` are equivalent.
- `#ADDITEM $templist NewPackage` then `#CALL %packages(%curwin,$templist)` adds a package ("the NewPackage must be loaded for this to work").

### %param
**Syntax:** `%param(n)`

**DB params:** p1 Expression (required) - "Parameter number to return. Can also be a named parameter including the $ character.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the nth parameter passed to an alias or function. Similar to using %n in an alias." DB: "Can also be a named parameter including the $ character" (`%param($arg1)` is the same as `$arg1`).

Example: `#LOOP %numparam {#SAY %param(%i)}` prints each word of `testParam With a rubber duck, one's never alone.` on its own line. Unquoted words are separate parameters and punctuation stays attached.

### %params
**Syntax:** `%params(n)`

**DB params:** p1 Expression (required) - "The parameter number to return. Can also be a named parameter including the $ character.". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** "the nth parameter passed to an alias along with all parameters following it. If no argument is given, then all parameters passed to the alias are returned. Similar to using %-n in an alias." **[new in cMUD]**
- `test This is a test` with `{#SHOW %params(2)}` displays `is a test`, and with `%params` displays `This is a test`.
- `%params($arg1)` is the same as `%-1`.
- It replaces zMUD's automatic appending of alias arguments (`#alias k {kill %params}`).

UNVERIFIED: whether the original spacing and quoting of the arguments is kept.

### %parsemode
**Syntax:** `%parsemode(_value_)`

**DB params:** p1 Expression (required) - "Mode: 0 = full, 1 = brief, 2 = look". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the current mapper parse mode. Value=0 is Full, Value=1 is Brief, and Value=2 is Look."

### %parsenumbers
**Syntax:** `%parsenumbers(s)`

**DB params:** p1 String (required) - "String to parse". DB flags: preexpand=8, repeat=0, app=0.

**Returns:** "an array (stringlist) of the numbers found in the string s". `%parsenumbers("100/200hp 300/400mana")` = `100|200|300|400`. **[v3]** UNVERIFIED: handling of signs and decimals.

### %pat
**Syntax:** `%pat(n)`

**DB params:** p1 Expression (required) - "Subpattern number (or name) to retrieve". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** "the nth subpattern from the previous =~ expression". It also works after `LIKE` ("any saved pattern parameters are available through the %pat function"). DB: "Subpattern number (or name)". **[new in cMUD]** (the "New Functions" page says "from a ~= expression", a typo for `=~`).
- "NB: This function should no longer be used with %subregex."
- `#IF ("Zugg is here" =~ "(%w) is here") {#SHOW %pat(1)}` displays `Zugg`.

zMUD used `%%1` for this. Related: `%exp`.

### %pathcompress
**Syntax:** `%pathcompress(stringlist)`

**DB params:** p1 String (required) - "String list to compress". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** a speedwalk path built from a string list. The help shows `%pathcompress("n|n|n|e|w")` = `3new`; cMUD 3.34 starts the path with the speedwalk character: `.3new`, `%pathcompress(n|n)` = `.2n`. A command after directions starts a new speedwalk: `%pathcompress("n|open door|n")` = `.n;.(open door)n` (VERIFIED).

### %pathexpand
**Syntax:** `%pathexpand(path)`

**DB params:** p1 String (required) - "Path to expand". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** the speedwalk path as a string list. `%pathexpand("3nwe;open door;n")` = `n|n|n|w|e|open door|n`. Semicolon-separated commands become separate items. Speedwalk syntax: an optional count of up to 999 per direction, and commands embedded in `(...)` (from "Paths"). A later segment's leading `.(command)` is kept as it is: `%pathexpand(.3n;.(port aylor)2e)` = `n|n|n|.(port aylor)|e|e` (VERIFIED in cMUD 3.34). Walking such a path in azMUD sends `port aylor`.

### %pathfrom
**Syntax:** `pathfrom(_vNum_, ToKey)` (sic)

**DB params:** p1 Expression (optional) - "Room ID of starting room. Omit to use current room."; p2 Expression (required) - "Room ID of ending room". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the speedwalk path from the vNum room to the ToKey room. If vNum is omitted, then the current room is used. The ToKey must always be a Room Key." The DB description says "Room ID" for both parameters.

### %pathreverse
**Syntax:** `%pathreverse(path)`

**DB params:** p1 String (required) - "Path to reverse". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** the reverse of a speedwalk path. `%pathreverse("3ens")` = `ns3w`: the order is reversed and each direction replaced by its opposite (per the direction definitions). cMUD 3.34 starts the result with the speedwalk character: `%pathreverse(.3n2e)` = `.2w3s` (VERIFIED). Characters that are not directions are dropped with their counts, and "" is left when nothing is (`%pathreverse(3nx)` is `.3s`, `%pathreverse(2fb)` is "" with no f or b direction); a command after directions starts a new speedwalk (`%pathreverse(3n(open)e)` is `.w;.(open)3s`) (VERIFIED in cMUD 3.34).

### %pick
**Syntax:** `%pick(s1_,s2,s3,..._)`

**DB params:** p1 String (required) - "String 1. p:string specifies text prompt in dialog. o:1 forces single selection."; p2 String (optional) - "String 2"; p3 String (optional) - "String 3". DB flags: preexpand=3, repeat=3, app=0.

**Returns:** the chosen string(s). If more than one is chosen, "they are returned as a string list with each item separated by |".

"display a picklist and let the user choose one or more strings from the list... See #PICK for more options." Special arguments (from DB and `#PICK`):
- `p:string` sets the dialog prompt text.
- `o:1` forces a single selection.
- A leading `*` pre-selects an item.
- `caption:command` displays the caption. UNVERIFIED: whether `%pick` returns the command part.

Examples:
- `%pick("p:Pick a Mode of Communication","o:1","say","ctell",...)`
- `#FORALL %pick("p:Select whom to answer",@tellList) {tell %i @message}`. A string-list argument is expanded into individual items.

UNVERIFIED: the result when the dialog is cancelled (presumably empty).

### %pop
**Syntax:** `%pop(listname)`

**DB params:** p1 VarName (required) - "Name of string list (without the @)". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** the first item of the list. That item is removed from the list variable (the variable is modified).

"Note that the argument is the name of the list variable, not the @var reference." With `List={a|b|c}`, `%pop(List)` displays "a" and `@List` becomes "b|c". The help's syntax line `List="a"|"b"|"c"` is garbled. UNVERIFIED: the result when the list is empty.

### %portal
**Syntax:** `%portal( PortalName _, RoomKey_)`

**DB params:** p1 String (required) - "Name of portal"; p2 Expression (optional) - "New destination room ID". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the room assigned to the given PortalName. If RoomKey is given, this is set as the current destination for the portal. If the named portal does not exist -1 is returned." Portals are created with `#PORTAL name _roomid_`.

### %portalenable
**[no help article]**

**Syntax (from DB):** `%portalenable(PortalName_, value_)`

**DB params:** p1 String (required) - "Name of portal"; p2 Expression (optional) - "If 1, enable portal. If 0, disable portal.". DB flags: preexpand=0, repeat=-, app=1.

Same DB description as `%portalenabled`. It looks like an older or alternate name for `%portalenabled`. UNVERIFIED: whether it is a true alias.

### %portalenabled
**Syntax:** `%portalenabled( PortalName _, Value_)`

**DB params:** p1 String (required) - "Name of portal"; p2 Expression (optional) - "If 1, enable portal. If 0, disable portal.". DB flags: preexpand=0, repeat=0, app=1.

**Returns:** "0 if portal is disabled, 1 if enabled. If Value is given, this is used as the new status, and the function will return the previous status."

### %pos
**Syntax:** `%pos(p,s)`

**DB params:** p1 String (required) - "Substring P"; p2 String (required) - "String S". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the position of pattern p in string s. Return 0/false if not found". Note the argument order: the needle comes first. `%pos(ABC,12AB56ABC10ABC)` = 7 (first occurrence, 1-based).

UNVERIFIED: whether `p` is a plain substring (DB: "substring P") or a wildcard pattern (help: "pattern p"). The example is a plain substring. Case sensitivity is also UNVERIFIED.

### %pref
**Syntax:** `%pref(id_, value_)`

**DB params:** p1 String (required) - "Name of preference variable"; p2 Expression (optional) - "New value". DB flags: preexpand=2, repeat=0, app=0.

**Returns:** the preference value; with `value`, the value after the call: `%pref(HistoryNum,20)` is 20 (VERIFIED in cMUD 3.34). The character preferences (`iComChar`, `iClassChar`, `iHistChar`...) are character codes: `%pref(iClassChar)` is 47, and `%pref(iHistChar,"$")` leaves the character as it was (33); set one with a code (`%pref(iHistChar,36)`).

"Sets or retrieves a specific preference setting... This is an advanced function. Use it at your own risk." Example: `#CALL %pref(clock,0)` turns off the clock in the command line, which shows that ids are case-insensitive. "Note that some of these preferences are left over from zMUD and no longer have any function in CMUD." **[new in cMUD]**
Valid ids: NumLock, AutoSave, PromptSave, Backup, Toolbar, HelpTips, Clock, TwentyFourhr, Translate, AutoExpand, DoTheme, RefreshNum, AutoClear, WrapCommand, MultiPaste, ColumnNum, ForceLower, WindowKeys, MacroOverride, CtrlAlt, CharMacros, AnyMacro, HistoryNum, BellColumn, SpellCheck, AutoCorrect, SpellCommands, SpellFunctions, SpellVars, SpellAliases, IgnoreFirst, DoANSI, DoVT100, DoMrTerm, DoMCP, DoPueblo, DoATCP, CharMode, LocalEcho, ControlCodes, DisplayControl, TelnetOptions, DoMXP, DoMCCP, DoNAWS, DoEOR, StrictTelnet, TermType, LogCommands, LogAfterTrig, LogANSI, SaveScrollback, LogSaveTime, ShowTime, DeltaTime, DBSaveTime, SpamLimit, SpamLen, SpamCommand, WordWrap, AutoWrap, WrapCol, WrapIndent, ShowTrig, EchoCom, EchoMessage, EchoScripts, CaptureCom, GagPassword, TriggerCom, Wildcards, AllowEval, AllowExpand, VarAssign, StripQuotes, ExpandVars, NullVar, SemiComments, InlineComments, VBScript, JScript, SendDelay, stxBackground, stxText, stxComment, stxCommand, stxVariable, stxFunction, stxAlias, stxOperator, stxLogical, stxDelim, stxTrigWildcard, stxTrigSaved, stxTrigRange, stxTrigSelection, stxTrigAnchor, stxWindow, ppSpaceBefore, ppCapCom, ppExpandCom, ppLowerFunc, ppAlignBlock, ppSingleBlock, ppMouseEval, ppMouseVar, ppClickVar, ppIndent, ANSIBold, ANSIUnderline, ANSIBlink, ANSIReverse, ANSIStrike, ForeCol0, ForeCol1, ForeCol2, ForeCol3, ForeCol4, ForeCol5, ForeCol6, ForeCol7, ForeCol8, ForeCol9, ForeCol10, ForeCol11, ForeCol12, ForeCol13, ForeCol14, ForeCol15, BackCol0, BackCol1, BackCol2, BackCol3, BackCol4, BackCol5, BackCol6, BackCol7, LockBack, colstxFore0, colstxFore1, colstxFore2, colstxFore3, colstxFore4, colstxFore5, colstxFore6, colstxFore7, colstxFore8, colstxFore9, colstxFore10, colstxFore11, colstxFore12, colstxFore13, colstxFore14, colstxFore15, colstxBack0, colstxBack1, colstxBack2, colstxBack3, colstxBack4, colstxBack5, colstxBack6, colstxBack7, colsyxFore, colsyxBack, colsyxBoth, colsyxReset, ColorSyntax, CheckVers, AutoConnect, ConnTimer, ConnTime, ConnTime2, ConnTimeout, NewLineCRLF, MinLookup, MaxLookup, LookupInc, ProxyType, ProxyHost, ProxyPort, ProxyUser, ProxyPassword, TelnetHost, TelnetPort, TelnetUser, TelnetPassword, ProxyCommand, WWWHost, WWWPort, SoundDir, OutputFontName, OutputFontSize, InputFontName, InputFontSize, EditorFontName, EditorFontSize, StatusFontName, StatusFontSize, VerticalAdjust, MemMain, MemChild, MemEdit, AbortWalk, WalkTimeout, MUDPrompt, PromptVars, Sound, OldSound, BeepSound, StartupSound, ConnectSound, DisconnectSound, DoMSP, EchoMSP, InlineMSP, DownloadSound, DownloadProgress, DownloadPlay, SoundURL, MXPUnderline, ExpandMXP, ReportRelocate, MXPCommandMenu, MXPStatus, DownloadImage, MXPGauges, MXPStatbar, MXPDebug, PuebloDetect, PuebloImagemap, PuebloPopup, DoGSL, GSLPrompt, GSLClient, iComChar, iSepChar, iVarChar, iParamChar, iFocusChar, iClassChar, iMoveChar, iHistChar, iQuoteChar, iMapDirChar, iDBChar, ComCharEn, SepCharEn, VarCharEn, ParamCharEn, FocusCharEn, ClassCharEn, MoveCharEn, HistCharEn, QuoteCharEn, MapDirCharEn, DBCharEn, TickMess, TickTime, TickMargin, TickCommand, taskMUD, taskChild, taskMapper, taskSettings, taskEditor, taskDB, AutoFront, MenuFront, DefWindowSize, WindowTab, CommandTab, ALTDock, Activity, AutoTile, DefColor, MessageColor, CommandColor, HighlightColor, WindowTop, WindowLeft, WindowWidth, WindowHeight, DoParse, TickOn, MapFile, MapOn, DBFile, DBOn, SplitPos, HorzPos, FullScreen, Alpha, GSLHp, GSLMaxHp, GSLLife, GSLMaxLife, GSLMana, GSLMaxMana, GSLHighCol, GSLNameCol, GSLDescCol, DefButtonWidth, DefButtonHeight, StatusColor, SyntaxCheck, SpellCheckEditor, CharDays, zMUDCompat, SmartCom, Author, Version, Modified, PkgName, Scheme, ThemeIndex, ThemeHue, ThemeBright, ThemeName, Toolbar1, Toolbar2, Toolbar3, Toolbar4, Statbar, CommandLine, DefPackages.

### %priority
**Syntax:** `%priority(name_,type,newvalue_)`

**DB params:** p1 String (required) - "Name of setting"; p2 String (optional) - "The type of setting. If blank, all setting types are searched, starting with triggers."; p3 Expression (optional) - "If present, this argument specifies the new priority for the setting". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** the setting's priority. When `newvalue` is given, "The previous priority is returned." **[new in cMUD]** A setting that does not exist gives -1 (VERIFIED in cMUD 3.34).

"type argument can be used to specify the type of the setting in cases where different settings use the same name (such as a class or trigger with the same name)." The DB says: "If blank, all setting types are searched, starting with triggers."
Example: `#TRIGGER "autosplit" {You get (%d) coins} {split %1}`, then `#CALL %priority("autosplit","trigger",10)`.

### %prompt
**Syntax:** `%prompt(_default,message,EchoChar_)`

**DB params:** p1 String (optional) - "Default value to be displayed in the input box"; p2 String (optional) - "Prompt string to be displayed to the user"; p3 String (optional) - "If present, do not echo the user's input (password mode).". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the value the user entered.

"Prompt the user for a value using default as the value first displayed in the prompt window. The optional message can be used to specify the question being asked ("Enter a value" is used by default). And EchoChar, if present, indicates the character to echo instead of the characters typed."
Examples:
- `amount = %prompt(500,"How many to sell?")`
- `#SEND %prompt("","Enter password","#")`

UNVERIFIED: the result on Cancel.

### %proper
**Syntax:** `%proper(s)`

**DB params:** p1 String (required) - "String S". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` in proper case ("lowercase except for first letter"). `%proper("this IS a test.")` = `This is a test.` Only the first character of the whole string is capitalised, not each word.

### %push
**Syntax:** `%push(item,list)`

**DB params:** p1 String (required) - "Item to push"; p2 List (required) - "The list of elements separated by \|". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** the new list with `item` added at the beginning. It does not modify the variable: `List=%push("a",@List)`.

### %query
**Syntax:** `%query(expression_,view_)`

**DB params:** p1 String (required) - "Expression to be used to match records in the database"; p2 String (optional) - "View\|Database to query. Default is current view and database.". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "a string list of record numbers for the records in the current view that match the query expression". Fields are referenced with `&Field`. Example: `%query(((&Hit>2)&&(&Dam>2)),Weapons)`. The optional view is a View\|Database list. Works in offline mode. The expression is evaluated once per record (String kind in the DB). UNVERIFIED: how the `&Field` references are kept from being expanded before each per-record evaluation.

### %quote
**Syntax:** `%quote(s)`

**DB params:** p1 String (required) - "String to quote"; p2 String (optional) - "Extra characters to quote"; p3 String (optional) - "Extra characters not to quote". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the string s with any special characters quoted with the current quote character" (default `~`). The DB adds optional p2 "Extra characters to quote" and p3 "Extra characters not to quote". UNVERIFIED: the exact default set of special characters (presumably the special characters listed under `%char` plus pattern wildcards).

### %quoteregex
**[no help article]**

**Syntax (from DB):** `%quoteregex(s, extra_, notquoted_)`

**DB params:** p1 String (required) - "String to quote"; p2 String (optional) - "Extra characters to quote"; p3 String (optional) - "Extra characters not to quote". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** DB: "Quotes special characters in a regular expression with the \ character. Note that the | character is not quoted by default." p2 is "Extra characters to quote" and p3 is "Extra characters not to quote".

### %random
**Syntax:** `%random(min_,max_)`

**DB params:** p1 Expression (optional) - "Minimum value"; p2 Expression (required) - "Maximum value". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "a random integer >= min and <= max. If max is omitted, then min specifies the maximum value, and 0 is used as the minimum value. If %random is used without any arguments, it returns a random integer between 0 and 99 (inclusive)." The Miscellaneous reference page also says "(inclusive)".

Examples: `%item(@dirList,%random(5,8))`, and `#LOOP @dNUM {#ADD sum %random(1,@dType)}`.
UNVERIFIED (conflict): the DB says "Return a random integer >= I and < J", which would exclude the maximum. Follow the help (inclusive). Bare `%random` is compatible with zMUD's `%random` predefined variable (0..99).

### %read
**Syntax:** `%read(filenum_,recnum_)`

**DB params:** p1 FileNumber (required) - "File to be read"; p2 Expression (optional) - "Record or line number. If omitted, zero is arrumed. For text files, 0 reads the next sequential line". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** the record or line read.

"read the specified record from the filenum file. If recnum is omitted, zero is assumed. For text files, recnum is the line number to be read (0 reads the next sequential line)." Example: `#FILE 1 "kagi.txt"`, `#SAY %read(1,3)`, `#CLOSE 1` displays one line of the file. Line numbers are 1-based. cMUD source: reading line N leaves the position after it, so the next `%read(1,0)` gives line N+1, and `#WRITE` rewinds to the start. The line is expanded with the call's arguments as `%1..%n` (`%read(1,5,"abc","xxx")` turns `Passed: %3 %4` into `Passed: abc xxx`). `%ioresult` gives the I/O status.

### %ref
**Syntax:** `%ref(var)`

**DB params:** p1 VarName (required) - "Name of variable to reference". DB flags: preexpand=8, repeat=0, app=0.

**Returns:** "a direct reference to an existing variable. Changing one variable will change any other variables that have a reference to the same variable." **[v3]**

"Using this function prevents a copy of a variable from being made. When using large arrays or tables, this can be important to help improve performance."
Example: `a = 123`, `b = %ref(a)`, `b = 999`, then `#SHOW @a` displays 999. `#VAR` shows the reference relationships. The argument is a VarName (no `@`).

### %regex
**Syntax:** `%regex(s,regular-expression_,var1,var2,...varN,varN+1_)`

**DB params:** p1 String (required) - "String to test"; p2 Pattern (required) - "regular expression pattern"; p3 VarName (optional) - "Name of variable to store first captured string. List as many variable names as there are captured strings to store.". DB flags: preexpand=0, repeat=3, app=0.

**Returns:** the 1-based position of the match, or 0.

It works like `%match`, but with a (Perl-compatible) regular expression. The capture variables work the same way, including the extra length variable and local `$var` targets that are implicitly declared. "The ($localvar:wildcard) syntax ... won't work in %regex."
Example: `%regex("Zugg says Hi","(\w+) says (.+)",Name,Message,X)` displays 1 and sets Name=Zugg, Message=Hi and X=12. Related: `#REGEX`, `%subregex`, `%match`.

### %remove
**Syntax:** `%remove(item,string)`

**DB params:** p1 String (required) - "Substring P"; p2 String (required) - "String S". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `string` with the first occurrence of substring `item` removed. `%remove(bcd,abcdabcd)` = `aabcd`. Use `%replace` to remove all occurrences.

### %repeat
**Syntax:** `%repeat(s,n)`

**DB params:** p1 String (required) - "String S"; p2 Expression (required) - "N". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` repeated `n` times. `%repeat(".",15)` gives 15 dots.

### %replace
**Syntax:** `%replace(string,old_,new_)`

**DB params:** p1 String (required) - "Source string S"; p2 String (required) - "Pattern string P"; p3 String (required) - "Replacement string R". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `string` with all occurrences of `old` replaced with `new`.
- `%replace(abcdabcd,bc,AAA)` = `aAAAdaAAAd`.
- To remove all occurrences, use `""` for `new`, "or, just leave out the third argument: %replace(abcdabcd,bc)". The DB marks p3 as required.
- `%max(%replace(@priceList,"|",","))` gives the maximum of a list.

The search is plain text, not a pattern. UNVERIFIED: case sensitivity (presumably case-sensitive).

### %replaceitem
**Syntax:** `%replaceitem(s,n,list)`

**DB params:** p1 String (required) - "Item to put into list"; p2 Expression (required) - "Position in list to put item"; p3 List (required) - "The list to be appended to. Items in the list are seperated by \|". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** the list with the nth item replaced by `s`. `%replaceitem("kill dwarf",1,@ToDo)` = `kill dwarf|kill goblin|kill orc`. In cMUD 3.34 item 0 goes in front (`%replaceitem(x,0,{a|b|c})` = `x|a|b|c`), and an item past the end pads the list with empty items (`%replaceitem(x,9,{a|b|c})` = `a|b|c||||||x`) (VERIFIED). In an expression, a braced list argument loses its spaces (language reference §4).

### %reversedir
**Syntax:** `%reversedir( direction_,full_)`

**DB params:** p1 String (required) - "Direction to reverse."; p2 String (optional) - "If present and 1, return long command, else if omitted or 0, return single character direction". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** the reverse of a direction. "If Full is specified and non-zero, the long direction name will be returned instead of the single character name." `%reversedir(north)` = `s` (same as `%reversedir(n)`), and `%reversedir(north, 1)` = `south`. The result is the reverse direction's first command, not its speedwalk character: `%reversedir(ne)` = `sw`, `%reversedir(nw)` = `se`, `%reversedir(u)` = `d` (VERIFIED in cMUD 3.34).

### %rgb
**Syntax:** `%rgb(r,g,b)`

**DB params:** p1 Expression (required) - "red value"; p2 Expression (required) - "green value"; p3 Expression (required) - "blue value". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** a Windows colour value (BGR; `r + g*256 + b*65536`) for red, green and blue values 0..255. **[v3]**

"Note that only certain commands and functions accept a Windows color value. You can use this to create a user-defined #STYLE but you cannot use it directly with #CW or #COLOR." Examples: `#STYLE MyStyle fore:%rgb(255,0,0)` and `#CALL %roomcol(1,%rgb(255,0,0))`.

### %right
**Syntax:** `%right(string,fromleft)`

**DB params:** p1 String (required) - "Source string S"; p2 Expression (required) - "Position to start returning characters (N)". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the rightmost part of string starting at the fromleft position (the first character is position 1)". `%right("abcdef",2)` = `cdef`, so the result starts after the first `fromleft` characters: it is everything except the first `n` characters, and `%left(s,n)` + `%right(s,n)` = `s`. The help's wording "starting at the fromleft position" conflicts with its example. The example is authoritative.

### %rightback
**Syntax:** `%rightback(string,len)`

**DB params:** p1 String (required) - "String S"; p2 Expression (required) - "Number of characters to return". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the rightmost len characters of the string". `%rightback("abcdef",2)` = `ef`.

### Mapper room functions: common rules

These rules apply to all the `%room*` functions below. They come from the Room Numbers reference page and the individual articles.
- **Room Index**: "The sequential number of the room within the current map filter. Goes from 1 to %numrooms".
- **Room Key**: "The database key value for the room. This is a unique number across all zones. Assigned when the room is added to the map database and cannot be changed."
- **Virtual Room Number (vNum)**: "Must be unique within the current zone, but different rooms in different zones can have the same vnum. This value can be changed by the user and is typically set to match the room number displayed by the MUD itself."
- "Many functions depend upon the current %roommode to determine whether to use a Room Key or Virtual Room Number."
- For most setters, "If vNum is omitted, the current room is used". An empty first argument (`%roomcol(,blue)`) means the current room. A room short name (ID) such as `bank` or `recall` can also be used.
- The pattern is "Return or set": with no value argument the function returns the current value. With a value it sets it. UNVERIFIED: what a setter returns (old or new value). The examples call setters with `#CALL`.
- v3: a location marker can be referenced "wherever you would normally use a room key or number using the syntax ":locname"". `#LOCATION` and `#WITHLOC` choose which location marker the room functions use.

### %roomcol
**Syntax:** `%roomcol(_vNum,color_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (optional) - "Color set set the room". DB flags: preexpand=2, repeat=-, app=1.

Return or set the colour of a room. "The Color can be a string like "red", "blue", etc. Or it can be an RGB value in the format $RRGGBB where each value is a hexadecimal value. For example, $FF0000 sets the color to all red." It also accepts Windows colour values from `%colorname`/`%rgb` (`%roomcol(1,%colorname(#FF0000))`). Example: `#CALL %roomcol(,blue)`.

### %roomcom
**Syntax:** `%roomcom([vNum], [s])`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (optional) - "Command assigned to the room". DB flags: preexpand=0, repeat=-, app=1.

Return or set "the script assigned to the room". v3: room scripts moved into Class folders with OnEnable/OnDisable scripts, and "Your previous Room Script will be copied into the OnEnable script". UNVERIFIED: whether `%roomcom` reads or writes that OnEnable script in v3.

### %roomcontents
**Syntax:** `%roomcontents(_vNum,stringlist_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (optional) - "Contents assigned to the room. A string list of database record specifiers should be used". DB flags: preexpand=0, repeat=-, app=1.

Return or set the contents of the room: "a list of record numbers that reference the database module. For example: 1eq|3mo gives a contents of record 1 from the eq database, and record 3 from the mo database".

### %roomcost
**Syntax:** `%roomcost(_vNum,newcost_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 Expression (optional) - "Cost of entering room". DB flags: preexpand=0, repeat=-, app=1.

Return or set "the cost of entering a room". "These cost numbers are used to figure the shortest route for paths with %walk and #WALK."

### %roomdesc
**Syntax:** `%roomdesc(_vNum,text_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (optional) - "Room description". DB flags: preexpand=0, repeat=-, app=1.

Return or set the room description. `#SHOW %roomdesc()` shows the current room's description.

### %roomdonotenter
**Syntax:** `%roomdonotenter(room[, 0|1])`

azMUD's: 1 when the room is Do Not Enter (paths avoid it unless it is where they go; stored as its cost, 2147483647, as cMUD does); a second argument sets or clears it (needs Edit map). `%roomkind`'s +128.

### %roomexit
**Syntax:** `%roomexit(_vNum,exitlist_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (optional) - "Exit string. Exits should be single direction characters, seperated by \|". DB flags: preexpand=2, repeat=-, app=1.

Return or set the exit string: "a string list, with each direction code (speedwalk character) separated by |". Example: `%expandlist(%roomexit(),", ")`. cMUD 3.34 lists every exit of the room, unexplored and unlinked ones (ToID -1/-2) included: `n|e|s|w|u|d` (VERIFIED on a real map).

### %roomflags
**Syntax:** `%roomflags(_vNum,value_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (optional) - "The string containing all of the flags for the room". DB flags: preexpand=0, repeat=-, app=1.

Return or set the user-defined flags for the room. "The flags are a string value and can be of any format needed by the user."

### %roomforceentry
**Syntax:** `%roomforceentry(room[, 0|1])`

azMUD's: 1 when the room is Force Entry (a move into it is accepted without waiting for its room text; cMUD's room flag bit 4); a second argument sets or clears it (needs Edit map). `%roomkind`'s +64.

### %roomid
**Syntax:** `%roomid(_vNum,name_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (optional) - "Short name for the room". DB flags: preexpand=0, repeat=-, app=1.

Return or set "the short name (ID) of the room".

### %roomint
**Syntax:** `%roomint(_vNum,value_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 Expression (optional) - "The integer value to save into the room". DB flags: preexpand=0, repeat=0, app=1.

Return or set "the user-defined integer value for the room". **[v3]**

### %roomkey
**Syntax:** `%roomkey(_vNum, zonenum_)`

**DB params:** p1 Expression (required) - "vNum of the room (-1 or missing for current room) (can also be the short name of a room)"; p2 Expression (optional) - "Zone number of the room (-1 or missing for any zone, 0 for current zone) (can also be the name of a zone)". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the database key for specified room. If no parameter is supplied it returns the key for the currently selected room. The first parameter is vNum irregardless of roomode."

Online KB revision (added from the online KB, k=2368, Dec 2010): with no parameter it returns the key for "the current location marker", not the selected room. azMUD already does this (an empty or -1 room means the scripting location's room).

DB details:
- p1: "(-1 or missing for current room) (can also be the short name of a room)".
- p2: "Zone number of the room (-1 or missing for any zone, 0 for current zone) (can also be the name of a zone)".

### %roomkind
**Syntax:** `%roomkind(_vNum,value_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 Expression (optional) - "64 for a ForceEntry room 128 for a DoNotEnter room". DB flags: preexpand=0, repeat=-, app=1.

Return or set "the type of the room". "Add 128 to set Do Not Enter flag... Custom room types can be defined using zMapper." DB: "64 for a ForceEntry room 128 for a DoNotEnter room". v3 lets you set room types directly from cMUD.

**azMUD:** as cMUD: a name is the map's room type of that name; a number under 64 is the type; any other number is the type plus 64 (Force Entry) and 128 (Do Not Enter), which it sets; `%roomkind(,0)` clears both. Reading returns the type plus 64 and 128 for the flags. Those bits leave `%roomkind` only the types 1-63 (cMUD read the user's `%roomkind(,66)`, meant for type 66 `inside`, as Force Entry + type 2), so azMUD has a function for each part:
- `%roomtype(room[, type])`: the type alone, by number or name, any number the map has (a room of type 64 or more reads as its type from `%roomkind` too);
- `%roomforceentry(room[, 0|1])`, `%roompause(room[, 0|1])`, `%roomdonotenter(room[, 0|1])`: the flags.

A script that passes `%roomkind` 64 or more on a map that has a room type of that very number gets a warning (once) pointing to `%roomtype`.

### %roomkindcolor
**Syntax:** `%roomkindcolor(type[, color])`

azMUD's: a room type's fill colour (TColor; 536870911 = none). The type is its number or its name. A second argument sets it: a colour name, `#RRGGBB` or a number; empty: none (needs Edit map). See `%roomkinds`.

### %roomkinddesc
**Syntax:** `%roomkinddesc(type[, text])`

azMUD's: a room type's description; a second argument sets it (needs Edit map). See `%roomkinds`.

### %roomkindname
**Syntax:** `%roomkindname(type[, name])`

azMUD's: a room type's name (`%roomkindname(64)` → `shop`); a second argument renames it (needs Edit map; a name another type has is refused). See `%roomkinds`.

### %roomkindnum
**Syntax:** `%roomkindnum(type[, number])`

azMUD's: a room type's number, what `%roomkind` sets (`%roomkindnum(shop)` → `64`; -1 when there is none). A second argument renumbers it, its rooms with it (needs Edit map; a number already used, or below 1, is refused). See `%roomkinds`.

### %roomkinds
**Syntax:** `%roomkinds()`

azMUD's: the map's room types (`KindTbl`, which cMUD could only edit in zMapper) as a database variable, number=name: `%db(%roomkinds(), 64)` is type 64's name, and `#LOOPDB %roomkinds() {...}` goes through them. `%roomkindname`, `%roomkindnum`, `%roomkindcolor` and `%roomkinddesc` read and change one type; `#ROOMKIND name [color] [number]` adds one (or changes the one of that name) and `#UNROOMKIND type` removes one (its rooms become type 0); Edit › Room Types is the same in a dialog. Changing types needs Edit map, as every change to the map does; reading does not.

### %roomlink
**Syntax:** `%roomlink(_vNum _,direction _,value_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (required) - "Direction of link (single character direction code) The fourth parameter specifies the direction of the other end of the link. Defaults to opposite."; p3 Expression (required) - "Room number to link to. (-1 to delete link, -2 for an unknown link, -3 to link back to same room).". DB flags: preexpand=2, repeat=-, app=1.

Return or set "the link in direction (uses mud direction like SE) to the room with vNum of value". "To delete a link, value=-1, for an unknown link, value=-2, for a link back to the same room, value=-3." "Note: Returns RoomKey if %roommode is set." DB: "The fourth parameter specifies the direction of the other end of the link. Defaults to opposite."

### %roomload
**Syntax:** `%roomload(_vNum,value_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 Expression (optional) - "true/false value of reload flag. 1 = reload name, 2 = reload desc, 4 = reload exits (so 7 is reload all) 8 = Real vNum loaded". DB flags: preexpand=0, repeat=-, app=1.

Return or set the Reload flag bits:
- bit value 1 = Name
- 2 = Description
- 4 = Exit info (so 7 means all three)
- DB and v3 GMCP: 8 = "Real vNum loaded" ("A new flag is available ... to determine if a room has had a proper vNum saved via GMCP and is also available via the %roomload function")

Example: `#CALL %roomload(,2)` reloads the description the next time the room is entered.

### %roommob
**[no help article]**

**Syntax (from DB and zMUD):** `%roommob(_vNum,value_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 Expression (optional) - "Number of mobs in the room". DB flags: preexpand=0, repeat=-, app=1.

DB: "Retrieve/change the number of mobs in a room on the map". zMUD: "Return or set the number of mobs in the room to i". **[zMUD compat]** UNVERIFIED: whether the v3 mapper still stores this.

### %roommode
**Syntax:** `%roommode(_value_)`

**DB params:** p1 Expression (optional) - "If zero, the mapper functions use the vNum of the room. If one, the functions use the database key of the room". DB flags: preexpand=0, repeat=-, app=1.

Returns or sets the mode. "Mode 0 causes map functions to work off vNum, mode 1 causes map functions to use database keys."

### %roomname
**Syntax:** `%roomname(_vNum,name_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (optional) - "Name of room". DB flags: preexpand=2, repeat=-, app=1.

Return or set "the long name of the room". Example: `%roomname(%mapvnum(%i))`.

### %roomnote
**Syntax:** `%roomnote(_vNum,text_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (optional) - "Room notes". DB flags: preexpand=0, repeat=-, app=1.

Return or set the Notes of the room.

### %roomnum
**Syntax:** `%roomnum(_vNum,SetvNum_)`

**DB params:** p1 Expression (optional) - "Room name or number (blank for current room)"; p2 Expression (optional) - "New room number". DB flags: preexpand=0, repeat=-, app=1.

"Returns or sets the virtual number of a room... Note: Return value and SetvNum are vNum's irregardless of %roommode." DB: p1 may be a "Room name or number".

### %roomobj
**[no help article]**

**Syntax (from DB and zMUD):** `%roomobj(_vNum,value_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 Expression (optional) - "Number of objects in room". DB flags: preexpand=0, repeat=-, app=1.

DB: "Retrieve/change number of objects in a room on the map". **[zMUD compat]** UNVERIFIED as for `%roommob`.

### %roompause
**Syntax:** `%roompause(room[, 0|1])`

azMUD's: 1 when the room is "Pause when speedwalking" (a walk that reaches it pauses there until `#STEP`; cMUD's room flag bit 512); a second argument sets or clears it (needs Edit map).

### %roomportal
**Syntax:** `%roomportal(_vNum_ ,exitname _,value,zone_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 String (required) - "Name of exit."; p3 Expression (optional) - "Room number to link to. Fourth parameter is name of zone to link to, blank for current zone.". DB flags: preexpand=0, repeat=-, app=1.

Return or set a non-standard exit (portal): "Creates or redefines a non-standard exit with exit string of exitname. Assigns the room with vNum of value (%roommode dependent) in zone name/number zone (ignored when %roommode is set and key is used for value) to the non-standard exit string of exitname." "When returning a value, a string list consisting of the exitname and room link is returned."
Examples:
- `#CALL %roomportal(1,"example",2)` (mode 0).
- `%roomportal(1,"example",3,2)` retargets to vNum 3 in zone 2.
- In mode 1: `%roomportal(%roomkey(1),"example",7)`.
- `%roomportal(,"home","recall")` targets the room with ID "recall".
- `#SHOW %roomportal(,"home")` gives `home|1`.

### %roomtype
**Syntax:** `%roomtype(room[, type])`

azMUD's: the room's type alone (the map's `KindTbl`, any number; never Force Entry or Do Not Enter, unlike `%roomkind`). A second argument sets it, by number or name: a name is matched with the map's types regardless of case (`%roomtype(, Shop)` sets type 64 `shop`); a type the map does not have is refused, with a warning, and returns -1 (`#ROOMKIND` adds one). Needs Edit map to set. `%roomkindname(%roomtype())` is the room's type name.

**Example** (GMCP's terrain as the room's type): `#call %roomtype($RoomKey, $RoomInfo.terrain)`

### %roomvnum
**Syntax:** `%roomvnum(number|id)`

**DB params:** p1 Expression (required) - "Absolute room number (1..%numrooms)". DB flags: preexpand=0, repeat=-, app=1.

"Same as mapvnum." It converts a filter index (1..`%numrooms`) to a vNum, or to a room key if `%roommode` is set. zMUD's manual misspells it "roomvum".

### %roomzone
**Syntax:** `%roomzone(_vNum, zonenum_)`

**DB params:** p1 Expression (optional) - "Room number (blank for current room)"; p2 Expression (optional) - "New zone number". DB flags: preexpand=0, repeat=-, app=1.

"Sets or returns the zone number associated with the given room number. If the vNum is omitted, the currently selected room is used. If zonenum is omitted, the zone number is just returned and not set." Examples: `%roomzone()`, `#CALL %roomzone(,2)`, `#CALL %roomzone(bank,3)`.

### %round
**Syntax:** `%round(value)`

**DB params:** p1 Expression (required) - "Value to round"; p2 Expression (optional) - "Optional number of decimal places". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the value as an integer, "rounded instead of truncated". The DB adds p2 "Optional number of decimal places". A half rounds to the even number (banker's rounding, Delphi's `Round`): `%round(2.5)` = 2, `%round(3.5)` = 4, `%round(-2.5)` = -2 (VERIFIED in cMUD 3.34).

### %section
**Syntax:** `%section(name)`

**DB params:** p1 String (required) - "Name of section to test.". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** "the lock count for the named section. If the result is zero, the nobody else is currently running the section. If the result is greater than zero, then it indicates the number of threads executing or waiting for the named section." Related: `#SECTION`. **[new in cMUD]**

### %setglobal
**Syntax:** `%setglobal(name,value)`

**DB params:** p1 Name (required) - "Name of variable"; p2 String (required) - "Value". DB flags: preexpand=2, repeat=-, app=0.

"set the value of the global variable name (stored in the INI file)... can only be retreived using %getglobal and has no relationship with other variables stored in your package files. The data is not actually written to the INI file on disk until CMUD exits, so data can be lost if CMUD crashes. The #SAVE command can be used to force the INI file contents to be saved." Stored under `[User]` in `CMUD.INI`. **Returns:** UNVERIFIED.

### %sort
**Syntax:** `%sort(list_,dir_)`

**DB params:** p1 String (required) - "String list to be sorted"; p2 Expression (optional) - "If missing or zero, sort in ascending order, otherwise sort in decending order". DB flags: preexpand=8, repeat=-, app=0.

**Returns:** "the list with items sorted in alphabetical order. If dir is missing or zero, list is sorted in ascending order. If dir is non-zero, list is sorted in descending order."

Example: `{123|ab|45|008|789|ABC|ab cd|def|9}` sorts to `008|123|45|789|9|ab|ab cd|ABC|def` in the help. cMUD 3.34 gives `123|45|789|8|9|ab|ab cd|ABC|def`: items that are whole numbers are read as numbers (`008` becomes `8`), but the order is still text order, case-insensitive (`{10|9|100}` gives `10|100|9`). Descending gives `def|ABC|ab cd|ab|9|8|789|45|123` (VERIFIED).
UNVERIFIED: the tie-break between items that differ only in case. The v3 notes say "New sorting options for numeric data are available", but the `%sort` article documents no such option. `#SORT listname` keeps a list variable permanently sorted.

### %sql
**Syntax:** `%sql(name, sql-string)`

**DB params:** p1 String (required) - "Name of SQL Database variable (from %sqldb)"; p2 String (required) - "SQL Query String". DB flags: preexpand=10, repeat=0, app=0.

**Returns:** a query object positioned at the first row. **[v3]**

"Perform a SQL query on a database and return the first row of results. The results are returned as a special "query object"". `name` is a database opened with `#SQLDB` or created with `%sqldb`.
Properties:
- `Text`: the SQL query text.
- `RecordCount`.
- `Data`: "the raw JSON data table of the current row".
- `Position`: set or get the current record number.
- `FieldCount`.
- `Filter`, `Filtered` (1 applies the Filter).
- `Item(index)`: set or get a column by field name or 0-based index (0..FieldCount-1).
- `List` (from "SQL Scripting"): "returns the entire row as a database variable "string list"", for example `field1="value1"|field2="value2"|...`. It can be assigned (`row.List = @stringlistvar`) to set fields.

Methods: `First`, `Last`, `Next`, `Prior`, `Moveby(n)`, `Edit`, `Post`, `Cancel`, `Insert` ("Must call Post after fields of the new record are set"), `Delete`, `Eof` ("true (1) if at the last row"), `Bof`, `Refresh` ("Re-executes the SQL query").
Setting `row.Item("field") = "New value"` "will automatically put the dataset in Edit mode, change the field, then Post". For many changes, call `#CALL @row.Edit` ... `#CALL @row.Post`.
Loop idiom: `#WHILE (!@row.Eof()) {#SHOW @row.Item("Title");#CALL @row.Next}`. "It is very important to remember to use @row.Next ... or else you'll get an infinite loop." Avoid `@row.List.Fieldname` (slow).
UNVERIFIED: the help says Eof is true "if at the last row", but the loop idiom only works if Eof becomes true after moving *past* the last row. Implement the standard dataset semantics (true after Next past the end).

### %sqldb
**Syntax:** `%sqldb(name_, database, protocol, server, port, username, password_)`

**DB params:** p1 String (required) - "Database name (or filename for local files)"; p2 String (optional) - "Option Driver name (sqlite3 is default)"; p3 String (optional) - "Server". DB flags: preexpand=10, repeat=0, app=0.

**Returns:** a database connection object. **[v3]**
- The full form: "Create and return a new named SQL Database connection, but do not automatically open it".
- `%sqldb(name)` alone "Returns a COM object reference to the named database object" (from "SQL Scripting").
- "CMUDPro is required to use any database protocol other than SQLite." The DB says the driver defaults to sqlite3. `#SQLDB filename` adds `.db` by default.

Properties: `Filename`, `Database`, `Server`, `Port`, `Username`, `Password`, `LoginPrompt` (1 = prompt for credentials; default 0), `ConnectionString` (ADO connection string or database name), `ReadOnly`, `Connected` (read, or set 1/0 to open/close), `InTransaction`.
Methods: `Open`, `Close`, `StartTransaction`, `Commit`, `Rollback`, `Execute(sql)` (for statements that return no result).
Example: `db = %sqldb("MyDB", "dbname", "mysql", "server.com", 3305)`, then `db.LoginPrompt = 1`, `#CALL @db.Open` and `row = %sql(MyDB, "SELECT * FROM table")`.

### %sqrt
**Syntax:** `%sqrt(a)`

**DB params:** p1 Expression (required) - "Number to take square root of". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the square root of a". UNVERIFIED (conflict): the DB says "multiplied by 100" (the zMUD integer convention). cMUD has floating point, and the help states no multiplier.

### %state
**Syntax:** `%state(id)`

**DB params:** p1 String (required) - "Name of trigger". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the current trigger state of the trigger given by the ID" (multi-state triggers; states are numbered from 0 per `#STATE`).

### %stdev
**Syntax:** `%stdev(column_,view_)`

**DB params:** p1 String (required) - "Name of column to measure standard deviation of"; p2 String (optional) - "The View\|Database to search". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the standard deviation of the specified column multiplied times 100". View argument as for `%average`.

### %string
**Syntax:** `%string(value)`

**DB params:** p1 Expression (required) - "Value to convert to a string". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the value converted to a string. "Quotes are added around the value." UNVERIFIED: whether the quotes are part of the returned text or only mark the value as a literal string type.

### %stripansi
**Syntax:** `%stripansi(s)`

**DB params:** p1 String (required) - "String to strip". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` with ANSI control codes removed.

### %stripq
**Syntax:** `%stripq(s)`

**DB params:** p1 String (required) - "String to strip". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` with internal quotes removed. **[compat]**

"This is provided for backwards compatibility with older versions of CMUD. In older versions, internal quotes passed to functions were automatically removed. In newer versions, only the outside quotes are removed." See section 1.2 for the `@test("@a"@a"@a")` example. cMUD 3.34: `%stripq("a""b")` is `a"b`; azMUD removes surrounding quotes and undoubles the quotes inside them, and leaves a quote that is part of the text.

### %subchar
**Syntax:** `%subchar(string,oldlist_,newlist_)`

**DB params:** p1 String (required) - "String to perform substitution in"; p2 String (required) - "List of characters to remove"; p3 String (required) - "List of character replacements (same length as previous string)". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `string` with each character that appears in `oldlist` replaced by the character at the same position in `newlist`. If `newlist` is empty, those characters are removed.
- `%subchar("hello world","hl","12")` = `1e22o wor2d`.
- `%subchar("hello world","hl","")` = `eo word`.

UNVERIFIED: what happens when `newlist` is shorter than `oldlist` but not empty.

### %subregex
**Syntax:** `%subregex(string,regular-expression,substring)`

**DB params:** p1 String (required) - "The string to modify"; p2 Pattern (required) - "The regular expression"; p3 String (required) - "The string to replace the regular expression with.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the modified string.

"Test to see if string matches the given Regular Expression. If it matches, the matched part of the string is replaced with the substring string (which is also expanded for any variables or function calls). This continues until there are no more matches of the pattern in the string." "This is similar to the #SUB command but substitutes patterns within a string". Related: `#REGEX`, `%regex`, `%match`.

Captures and escapes in the substitution string:
- `\nn` refers to a capture ("\1 returns the first subpattern"). "All Perl backreference symbols may be used to reference captures in the substitution string, for example \k'name', \g{1} and (?P=name)."
- Named captures work too: `(?<n>\d+)` with `\n`.
- Delimiters for putting text right next to a reference: `' '`, `< >` and `{ }`. For example `\'1'0` turns `100` into `1000`.
- To produce a valid capture symbol as literal text, escape the backslash. "Escaping backslashes are only recognized when the following portion is a valid substitution symbol." `\z` needs no escaping because `z` is not a valid capture.
- Octal and hex: "Octal notations require 3 digits ... The hex notation supports only a signle character replacement (2 hex digits), and does not support enclosing delimeters." `%subregex("Hello", "^", "\042 \x41")` = `"AHello`.

Evaluation timing: quote the substitution string so that function calls run once per match: `%subregex("100 gold, 200 silver", "(\d+)", "%eval(\1+10)")` = `110 gold, 210 silver`.
The help text for the `\n` example is internally inconsistent. It shows `"\n \z"` displaying `\n \z` while claiming the backslash is escaped, and the extraction may have dropped a `\`. UNVERIFIED: the correct literal is probably `"\\n \z"`.
`%pat` "should no longer be used with %subregex".

**Advanced substitutions** (article `cmud_subregex_adv`). All of these are case-sensitive, as are named references.
- `(?ERROR)`: "adds any pattern error and recognized substring errors to the beginning of the returned string".
- `(?DEBUG)`: "puts additional match, copy, and zScript call information into the returned string", in XML format.
- `(?INSTANCE)`: "a counter for the number of times the pattern has been matched".
- `(?MEMBER:ref)`: "gives the position in a list of alternates that was matched for the reference". It is like `%ismember`. `%subregex("abcdef","(a|b|d|e)","(?MEMBER:1)")` = `12c34f`.
- `(?LIST:ref)`: "a | seperated list of every match for that reference".
- **Instancing**: any reference can be followed by `:instance`, either absolute or relative. `\'1:7'` is capture 1 on the 7th match. `(?MEMBER:3:-1)` is the previous match. `(?LIST:x:+1)` is the next match. `$` means the final match instance, as in `(?LIST:7:$)`.
- **Conditionals** (the help's; cMUD 3.34 as installed leaves `(?...)` constructs in the result as written, so azMUD's support is an extension, §5.1): `(?(ref)true|false)` is true "when the reference was captured on the specific instance". The instance counter can be tested directly: `(?(>7)true)`, `(?(!=4)true|false)`. `(?($)...)` and `(?(^)...)` place text at the end or start of the returned string, for example `(?($)(?LIST:4))`. `(?(^)(?LIST:4))` gives nothing because the list is still empty at that point; use `(?(^)(?LIST:4:$))`.

### %sum
**Syntax:** `%sum(column_,view_)`

**DB params:** p1 String (required) - "Column name to sum"; p2 String (optional) - "The View\|Database to search". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the sum of values in the specified column". View argument as for `%average`. With no database open cMUD 3.34 gives "", even for a list (`%sum(1|2|3)`) (VERIFIED).

### %switch
**Syntax:** `%switch(expression,value_,expression,value..._)`

**DB params:** p1 ExpressionStore (required) - "Expression to test"; p2 ExpressionStore (required) - "Value to return if previous expression is true"; p3 ExpressionStore (optional) - "Another expression to test (followed by another value to return)". DB flags: preexpand=0, repeat=2, app=0.

**Returns:** the value that follows the first true expression. "Evaluates each expression until one is found that is true". **[new in cMUD]**

Example: with `a=10`, `%switch(@a=1,"a is one",@a < 0,"a is negative",@a=10,"a is ten",@a >= 10,"a is ge ten")` = `a is ten`.
"Note that you can implement an "else" clause at the end by using an expression of "1" or true." UNVERIFIED: the result when nothing matches (presumably empty).

**cMUD Compatibility:** cMUD 3.34 tests only the low 32 bits of a whole-number condition (4294967296 is false; VERIFIED). azMUD tests all 64 bits unless `CmudTruth32` is on or the script is in a package that runs as cMUD (language reference §5.1).

### %threadid
**Syntax:** `%threadid(_name_)`

**DB params:** p1 String (optional) - "Thread name or number to retrieve ID for. If omitted, the ID of the current thread is returned.". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** "If name is omitted, then the numeric ID of the current thread is returned. Otherwise the numeric ID of the specified thread is returned, if no threads match the specified name then null is returned." **[new in cMUD]** Threads come from `#THREAD` and from scripts that use `#WAIT`/`#WAITFOR`/`#WAITSIGNAL` ("will execute in a new thread").

### %threadname
**Syntax:** `%threadname(_id,newname_)`

**DB params:** p1 String (optional) - "The name or ID number of the thread. If omitted, the current thread is used."; p2 String (optional) - "The optional new name of the thread.". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** the thread name. "If id is omitted, then the name of the current thread is returned... If newname is specified, then the name of the thread is changed to the specified value. However, the function will always return the previous name of the thread and not the new name." **[new in cMUD]**

### %time
**Syntax:** `%time(_format_)`

**DB params:** p1 String (optional) - "Format. If omitted, a long format is used. Otherwise, use characters such as dd, mm, mmm, yy, hh, nn, ss to return that part of the current date/time". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** the current date/time. "If format is null (or missing), a long format is used." cMUD 3.34's long format writes the full day name: `Saturday October 17, 2026 2:49:59 pm` (VERIFIED). Format codes:

| code | meaning |
|---|---|
| `a` | day of week |
| `c` | date and time (numeric) |
| `d` | day of month/day of week |
| `e` | year |
| `h` | hour (24hour format) |
| `m` | month |
| `n` | minute |
| `s` | second |
| `t` | time |
| `y` | year |
| `z` | millisecond |
| `a/p` (also `am/pm`) | "either am or pm (when used with h converts from 24hour format)" |

- Codes are repeated to change the width or form: `%time("aaa aaaa")` "displays the day of the week in short and long format". The help loop `#FORALL {a|d|m|y|e|c|t|h|n|s|z} {#SH %i: %time(%i) | %time(%i%i) | %time(%i%i%i) | %time(%i%i%i%i)}` "outputs a table for all length-dependent parameters".
- `%time()` is "equivalent to %time("ddd mmmm d, yyyy h:nn:ss am/pm")".
- Other characters pass through: `%time("hh#nn#ss")` gives `18#26#13`.
- "The result of this function partially depends on the systems language settings."

These codes follow Delphi's `FormatDateTime`: `d`/`dd` = day number, `ddd`/`dddd` = short/long weekday name, `m`/`mm` = month number, `mmm`/`mmmm` = short/long month name, `yy`/`yyyy`, `h`/`hh`, `nn`, `ss`, `zzz`, `c` = short date + long time, `t` = short time, `tt` = long time, `ddddd`/`dddddd` = short/long date, and `e` = era year. UNVERIFIED: that cMUD uses FormatDateTime exactly. The help code list is consistent with it, including `n` for minutes and `z` for milliseconds.

### %trigger
**Syntax:** `%trigger(name)`

**DB params:** p1 String (required) - "The trigger class name to text, or the ID of a setting to test"; p2 String (optional) - "The type of setting. If omitted, all setting types are searched, starting with classes.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** true if the named setting is enabled. "If the setting does not exist, -1 is returned. (Same as the %class function). This function is not restricted to class names or trigger names." It takes the same optional type p2 as `%class` (DB). The name is left over from zMUD ("when classes only contained triggers"). Do not confuse it with the `%trigger` predefined variable (the line that fired the last trigger).

### %trim
**Syntax:** `%trim(s)`

**DB params:** p1 String (required) - "Source string S". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` with spaces trimmed from the beginning and end. `|%trim(@row)|` gives `|1. actone ..... 12345|`. UNVERIFIED: whether tabs are trimmed.

### %trimleft
**Syntax:** `%trimleft(s)`

**DB params:** p1 String (required) - "String S". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` without leading spaces.

### %trimright
**Syntax:** `%trimright(s)`

**DB params:** p1 String (required) - "String S". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` without trailing spaces.

### %upper
**Syntax:** `%upper(s)`

**DB params:** p1 String (required) - "String S". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** `s` in upper case.

### %url
**Syntax:** `%url(url)`

**DB params:** p1 String (optional) - "Initial URL for object". DB flags: preexpand=10, repeat=0, app=0.

**Returns:** a URL object for HTTP GET, POST and HEAD requests. "NOTE: This function is only available in CMUDPro (and TeSSH)". **[v3]**

Properties:
- URL parts: `Host`, `Port`, `Protocol` (typically "http"), `Path`, `Filename`, `Anchor`, `Username`, `Password`, `URL` (the full URI).
- Query and POST data: `ParamStr` (the full query string), `Params` ("A database variable that can be used to set or retrieve query string parameters by key or index value"), `PostParamStr`, `PostParams`.
- Response: `ContentType` (MIME), `ContentLength`, `ContentData` ("Returns the date of the content"), `ContentExpires`, `ContentModified`, `ContentLanguage`, `Location` (redirect), `ResponseCode`, `ResponseText`.
- Proxy: `ProxyHost`, `ProxyPort`, `ProxyUsername`, `ProxyPassword`.

Methods: `Get` (returns the body), `Post` (sends PostParams and returns the body), `Header` (HEAD), `Browse` (opens an external browser), `Download(Filename_, method_)` (method true = POST).
Example: `u = %url("www.server.com")`, `@u.PostParams.name = zugg`, `@u.PostParams.key = value`, `s = @u.Post` posts `name=zugg&key=value`. Note that the help assigns sub-properties with a leading `@`, which contradicts the general rule that `@Var = value` is invalid.

Online KB revision (added from the online KB, k=3039, Apr 2011): the online article settles the form. `Params` and `PostParams` are indexed with parentheses, without `@` on assignment:

- `u.PostParams("name") = zugg` and `u.PostParams("key") = value`, then `s = @u.Post`
- `u = %url("http://www.whatever.com/script.php?arg=value")`, then `#SHOW @u.Params("arg")` displays `value`

azMUD status: both forms work: `@u.Params("arg")` returns that key (or the item at that index), `u.PostParams("name") = zugg` sets one key, and `@u.PostParams.name = zugg` still works.

### %vartype
**Syntax:** `%vartype(varname_,type_)`

**DB params:** p1 String (required) - "Name of the variable to test. Do not include the @"; p2 Expression (optional) - "Optional value to set the variable to the specified type.". DB flags: preexpand=0, repeat=0, app=0.

**Returns:** the current type of a variable. With `type`, the variable is changed to that type. "Do not include the @ character in the name of the variable." **[new in cMUD]** cMUD 3.34 returns the type's **name**, in lower case as its XML files write it, not the number: `auto`, `literal`, `record` (VERIFIED), and by the same table `integer`, `string`, `stringlist`, `array`, `float`, `com`; "" when there is no such variable. azMUD sets a type from its number or its name.

Types:
- 0 Autotype
- 1 Integer
- 2 Expanded string
- 3 Literal string
- 4 String list
- 5 Database variable
- 6 Array
- 7 Floating point
- 8 COM reference

Example: `a=1`, then `#CALL %vartype(a,7)` makes `@a` floating point, so `(@a/2)` gives 2.5. Assignment forms set types: `b = @a+1` gives Auto, `b = "@a+1"` gives Literal string, and `b = {@a+1}` gives Expanded string.

### %viewrec
**Syntax:** `%viewrec(n_,view,DoFormat_)`

**DB params:** p1 Expression (required) - "The record number to retrieve from the view. The first record in the view is record 0"; p2 String (optional) - "The View\|Database to query"; p3 Expression (optional) - "if missing or 0 (false) then return raw strings, otherwise return formatted strings". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the nth record of the current database view". The first record is record 0 (from the DB and "Accessing Records in a View"). View is a View\|Database list. "If DoFormat is specified and is non-zero, the fields are returned formatted, otherwise the raw field data is returned."

### %walk
**Syntax:** `%walk(vNum_,zoneName_)`

**DB params:** p1 String (required) - "Name (ID) of room to walk to, or room number"; p2 String (optional) - "Name of zone. If omitted, look in current zone first. If -1, ONLY look in current zone.". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the speedwalk string needed to get to room vNum". "-1 can be used for zoneName to indicate that only the current zone should be checked for target room." DB: p1 is the "Name (ID) of room to walk to, or room number", and p2: "If omitted, look in current zone first. If -1, ONLY look in current zone." Room costs (`%roomcost`) affect the route.

### %walkactive
**Syntax:** `%walkactive(_value_)`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "true (1) if the mapper is running normally, and false (0) if the mapper is paused or stopped (via #PAUSE, #STOP, or the Pause During speedwalking flag for the room)". "You can also optionally change the value of this flag by giving an argument". The DB lists no parameter.

### %walkconfirm
**Syntax:** `%walkconfirm(_value_)`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "true (1) if the current speedwalk step has been confirmed by an #OK command". An argument sets the flag.

### %walkmode
**Syntax:** `%walkmode(_value_)`

**DB params:** p1 Expression (optional) - "If present, set the walk mode to this value". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** the current speedwalk mode: Fast 0, Safe 1, Slow 2. "You can set the speedwalk mode by specifying parameter i. Use either a numeric value of the mode you want to set, or the strings "fast", "safe", or "slow"."

### %walkroom
**Syntax:** `%walkroom`

**DB params:** no parameters. DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the room ID of the room currently executing it's Walk Script".

### %window
**Syntax:** `%window(name)`

**DB params:** p1 String (required) - "Name of window to test. If a number is specified, the function returns the name of the numbered window.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** true "if the specified window name is currently open. This function allows partial matches, so "Te" will return true if you have a window named "Test"". "System windows such as AutoMapper and Database are not detected." DB: "If a number is specified, the function returns the name of the numbered window." Do not confuse it with the `%window` predefined variable.

### %word
**Syntax:** `%word(string,n_,delimiter_)`

**DB params:** p1 String (required) - "Source string S"; p2 Expression (required) - "The word number to return (I)"; p3 String (optional) - "The delimeter between words. If omitted, space is assumed.". DB flags: preexpand=0, repeat=-, app=0.

**Returns:** "the nth word of string, delimited by string delimiter (if delimiter is missing, a space is used)". `%word("abc defg hijk lm",3)` = `hijk` and `%word("This, is a, test.",2,", ")` = `is a`. The DB marks `n` as required. UNVERIFIED: the default when `n` is omitted (presumably 1). Every single space separates: `%word("a  b",2)` is empty (VERIFIED in cMUD 3.34).

**cMUD Compatibility:** the cMUD 3.34 behaviour above is a quirk azMUD copies only with the switch `CmudStringQuirks` on (or in a package that runs as cMUD). Otherwise a run of spaces is one separator (`%word("a  b",2)` is `b`; cMUD 3.34 gives "", VERIFIED).

### %write
**Syntax:** `%write(filenum,string_,recnum_)`

**DB params:** p1 FileNumber (required) - "The file number to write to"; p2 String (required) - "The value to be written"; p3 Expression (optional) - "The record number to write. If omitted, value is appended to file. For text files, the value is always appended and this parameter is ignored.". DB flags: preexpand=2, repeat=-, app=0.

**Returns:** "The string value is returned from this function."

"write string to the filenum file at record recnum. For text files, recnum is ignored and s is appended to the file. If recnum is 0 or omitted, string is written to the end of the file."

### %yesno
**Syntax:** `%yesno(message_,button1,button2..._)`

**DB params:** p1 String (required) - "Question to be displayed in dialog"; p2 String (optional) - "Value of first button. If Caption:Value is used, Caption is displayed instead of Yes"; p3 String (optional) - "Value of second button. If Caption:Value is used, Caption is displayed instead of No". DB flags: preexpand=2, repeat=3, app=0.

**Returns:** 1 or 0 with two buttons, or the button number with more than two.

"Displays message returns true or false depending upon which button is clicked. See #YESNO for more options. If more than two buttons are displayed, the result is the button number, making this useful in conjunction with #CASE. With only two buttons, 0 or 1 is returned."
- Buttons use `Caption:Value` syntax (DB). A `*` prefix marks the default button (`#YESNO`).
- `%yesno("Do you really want to quit now?")` shows Yes, No and Cancel.

This is the documented way to use local variables with a yes/no prompt, because `#YESNO` cannot use them. UNVERIFIED: the result on Cancel/Escape.

Online KB revision (added from the online KB, k=2408, Feb 2011): the offline help says you "can not" use local variables in the branches of `#if (%yesno(...)) {$tmp = 1} {$tmp = 2}`. The online article corrects this to "you can now use them as follows", so the example is supported in cMUD 3.34 and later.

### %zonename
**Syntax:** `%zonename(ZoneNumber_,name_)`

**DB params:** p1 Expression (required) - "Zone number (blank for current zone)"; p2 String (optional) - "Name of zone". DB flags: preexpand=0, repeat=-, app=1.

Return or set the name of the given zone number. DB: a blank zone number means the current zone.

### %zonenum
**Syntax:** `%zonenum(name)`

**DB params:** p1 Expression (required) - "Name of zone (blank for current zone)". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the zone number of the zone with the specified name". DB: a blank name means the current zone (the help uses `%zonenum()` for the current zone).

### %zonevnum
**Syntax:** `%zonevnum(number)`

**DB params:** p1 Expression (required) - "Absolute zone number (1..%numzones)". DB flags: preexpand=0, repeat=-, app=1.

**Returns:** "the virtual number of the zone. This becomes important if you create and delete zones." DB: it "Takes an absolute zone number and returns a zone's VNum (Key)", where the absolute number runs 1..%numzones. Example: `#LOOP %numzones {#ECHO %zonename(%zonevnum(%i))}`.

---

## 5. zMUD compatibility notes affecting functions

These points matter when running scripts imported from zMUD `.MUD` files. They are taken from the "Changes for zMUD users" articles unless stated otherwise.

1. **`%%1` syntax removed** (article "%%1 syntax removed"). "In zMUD you could use multiple % or @ characters to "delay" the expansion of variables or arguments. This is no longer supported in CMUD." Use named arguments or local variables instead. zMUD's `#ALIAS make {#ALIAS %1 {cast %1 %%1}}` becomes `#ALIAS make($spell) {#ALIAS $spell($target) {cast $spell $target}}`. zMUD also used `%%1..%%99` "with =~". cMUD provides `%pat(n)` for that.
2. **`[]` and `<>` removed** (article "[] and <> syntax removed"). zMUD's `[expr]` (immediate evaluation) and `<text>` (immediate expansion) "are not supported in CMUD". Usually the brackets can simply be dropped, or `(...)` used instead: `#VAR hp [@maxhp/2]` becomes `#VAR hp (@maxhp/2)`. Immediate expansion when building settings at runtime becomes a local variable: `$spell = "heal"` then `#ALIAS $spell {cast $spell}`. `<` no longer needs quoting for MXP. UNVERIFIED (contradiction): `%expand(s,-1)` and the Command parameter kind still refer to "<> and [] expansions", and the `%eval` article says "evaluating an expression is as simple as surrounding it in brackets". An implementation may want to accept `[...]` as expression evaluation for compatibility.
3. **`%btncol` arguments reversed** when both colours are given: zMUD used `(button, background, text)` and cMUD uses `(button, text, background)`. The single-colour form `(button, background)` is unchanged. The DB descriptions still use the zMUD order.
4. **`%lastcom`**: "In CMUD, %lastcom is only set when text is sent to the MUD. Use %lastinput to get the previous command line entered."
5. **Function arguments and `#VAR` evaluation.** In zMUD, `#VAR b @a+1` stored `2+1`. In cMUD it stores 3. `{@a+1}` gives the expanded string and `"@a+1"` gives the literal string. Most zMUD uses of `%eval` are therefore unnecessary. `%eval` still works but is "inadvisable".
6. **Quotes around `%1..%99`.** zMUD substituted `%1..%99` textually before parsing, so scripts wrapped them in `"%1"`. In cMUD, "%1..%99 are expanded at runtime as normal variable references", and "variable references are not expanded within quotes". zMUD's `#VAR message "%1"` has to become `#VAR message %1`. This also affects function arguments such as `%if("%1"="darker",...)`. See the UNVERIFIED note under `%if`.
7. **Internal quote stripping.** Older versions stripped quotes inside function arguments. cMUD removes only the outer quotes. `%stripq` emulates the old behaviour.
8. **`#FUNCTION` versus `#VARFUNC`.** zMUD's `#FUNC` (inline expression function) is cMUD's `#VARFUNC`. cMUD's `#FUNCTION` is a full script that uses `#RETURN`/`#RESULT`. Both are called as `@name(args)`.
9. **Auto-append of alias arguments.** zMUD appended unused alias arguments to the text sent to the MUD. cMUD does not, so use `%params` or `%-1`. "CMUD has a backwards compatibility option called "Auto Append"", enabled per alias and "enabled by default for any aliases imported from a zMUD *.MUD file".
10. **AND/OR operators.** zMUD's `|` and `&` logical operators are `||`/`&&` (or `AND`/`OR`) in cMUD, "To avoid confusion with the | character in string lists". Logical expressions short-circuit, which affects `%exp`. zMUD always evaluated the whole expression.
11. **Class path prefixes reversed**: cMUD `./name` is the current class and `/name` is the root class (the reverse of zMUD). This matters for function arguments that name settings (`%class`, `%trigger`, `%defined`, `%priority`, `%vartype`, `%pop`, `%ref`).
12. **Numbers.** cMUD uses 64-bit integers (limit 9,223,372,036,854,775,808 versus 2,147,483,648) and double-precision floats. Some old DB descriptions still say "multiplied by 100" (`%diceavg`, `%dicedev`, `%sqrt`), a zMUD integer-era convention. The cMUD help gives floating results for the dice functions. `%average` and `%stdev` are still documented as "times 100" in cMUD.
13. **`%case`/`%concat` argument limits.** zMUD documented "Up to 8 strings" for `%case` and "up to nine parameters" for `%concat`. The cMUD help states no limit.
14. **Predefined variables.** `%zmud` became `%cmud`. zMUD's `%random` predefined variable (0..99) is matched by the argument-less `%random` function. `%secs` changed from "milliseconds since midnight" to a millisecond timer.
15. **String lists in v3.** Lists and tables became JSON-backed, and "Certain stringlist/table syntax was made more strict, such as requiring {} around a string list value instead of " quotes". Building lists or records by string concatenation (`%concat("{","a","|","b","}")`, `%concat("Name1=Value1","|",...)`) does not produce list/record types. Use `%list`, `#ADDITEM`/`#ADDKEY` or `{a|b}` literals.
16. **Removed features.** `#GVAR`/`#GALIAS` do not exist; use `%getglobal`/`%setglobal` for INI-stored globals.
17. **zMUD functions missing from cMUD**: none. Every function in the zMUD 7 manual's function list exists in the cMUD DB. The manual's `roomvum` is a misspelling of `%roomvnum`. The `.MUD` import path also runs the Compatibility Report, which "flags" most of these changes.
18. **Functions new in cMUD** (not in zMUD). The help's "New Functions" list: `%pat`, `%switch`, `%pref`, `%params`, `%vartype`, `%exp`, `%threadid`, `%threadname`, `%section`, `%bitshift`, `%line`, `%htmlencode`, `%htmldecode`, `%iconstate`, `%dbkeys`, `%dbvalues`, `%dbitems`, `%isvalue`, `%priority`. The v3 "New functions" list: `%colorsyntax`, `%dbkey`, `%hexcolor`, `%hexnum`, `%hexstr`, `%json`, `%list`, `%parsenumbers`, `%ref`, `%rgb`, `%roomint`, `%sql`, `%sqldb`, `%url`. Also in the DB but absent from the zMUD 7 list and from both "new" lists: `%autohide`, `%bitset`, `%bittest`, `%nextroom`, `%packages`, `%portalenable`, `%quoteregex`.

### 5.0 Results with no map or database open (VERIFIED in cMUD 3.34)

- The mapper's room, zone and walk functions give "" while no map is open, not -1 or 0: `%roomnum()`, `%roomkey`, `%roomvnum`, `%roomlink`, `%roomexit`, `%numrooms`, `%numzones`, `%zonenum`, `%zonevnum`, `%portal`, `%walkactive()`, `%walkconfirm()`, `%walkmode`, `%walkroom`, `%destroom`, `%nextroom`, `%inwalk`, `%roommode`, `%parsemode`. The path functions (`%pathexpand`, `%pathcompress`, `%pathreverse`, `%reversedir`) work without a map. azMUD's walk functions also answer during a slow walk of a speedwalk, which needs no map.
- The database functions (`%find`, `%query`, `%numrec`, `%viewrec`, `%count`, `%dblist`, `%average`, `%stdev`, `%dbmax`, `%dbmin`, `%sum`) give "" while no database is open, and the script goes on.

### 5.1 azMUD functions and forms that cMUD 3.34 does not have

A run of the same scripts through cMUD 3.34 and azMUD (October 2026) showed these azMUD additions. A script that uses them does not run the same way in cMUD.

- `%reverse(s)` (reverses a string), `%trunc(n)` (zMUD's name for `%int`), `%date`, `%connected` and azMUD's other extensions: not functions in cMUD 3.34, where a line that uses one does not compile.
- `%u2g(text)` and `%g2u(bytes)` (UTF-8/Unicode ⇄ GBK): azMUD extensions for Chinese-MUD text. `%u2g` encodes Unicode text to GBK and returns a byte-preserving string (one char per byte, values 0-255 — "中文" is `%char(214) %char(208) %char(206) %char(196)`, i.e. `D6 D0 CE C4`); use `%len`/`%asc` to inspect the bytes. `%g2u` decodes such a byte string back to Unicode (`%g2u(%u2g(s))` = `s`). Characters GBK cannot encode become `?`; invalid GBK bytes decode to U+FFFD.
- `%json`: cMUD 3.34 returns its argument unchanged; azMUD converts to and from JSON as the v3 help describes.
- `%addkey` with several `key,value` pairs: cMUD 3.34 uses only the first pair; azMUD adds them all.
- `%subregex` `(?...)` conditionals and `(?LIST)`/`(?INSTANCE)` symbols: cMUD 3.34 leaves them in the result as written.
- `%colorsyntax`: cMUD 3.34 returns the text without its colour codes; azMUD writes the Color Syntax codes.

---

## 6. Summary of notable ambiguities (UNVERIFIED items)

The most consequential open questions for an implementer, collected from the entries above:

- **Name resolution** for `%char`, `%class`, `%line`, `%null`, `%trigger` and `%window`: parentheses select the function and a bare name selects the variable (section 1.1). The behaviour of empty `()` for these names is not stated.
- **Argument parsing details**: brace arguments (unquoted spaces are dropped in an expression, VERIFIED, see the language reference §4), re-splitting of a single expanded argument that contains commas (the `%max(%replace(@list,"|",","))` example), and whether `%1` is expanded inside quoted strings within expressions (the `%if("%1"=...)` example).
- **Lazy evaluation** of `%if`, `%case` and `%switch` branches (ExpressionStore kind).
- **Help-versus-DB conflicts**:
  - `%random` upper bound (help: inclusive; DB: exclusive).
  - `%list` p3 (help: strip nulls; DB: allow nulls).
  - `%btncol` argument order (DB still zMUD order).
  - `%diceavg`, `%dicedev`, `%sqrt` "times 100".
  - `%match` return value (position versus 1).
  - `%ddepoke` arity.
  - Extra DB-only parameters: `%numitems`/`%numwords` delimiter and compress, `%round` decimals, `%hexstr` digits, `%quote` extra characters, `%db` format flag, `%window(number)`, `%handle(number)`, `%iconstate` 5.
- **Help-internal inconsistencies**: the `%arrget` example (zero-based index versus shown result), the `%right` wording versus its example, the `%dicedev` value, the `%subregex` escaped-backslash example, the `%norm` single-precision output, the `%sql` `Eof` wording, and the `%url` `@u.PostParams.name = ...` assignment form (the online KB replaces it with `u.PostParams("name") = ...`; see `%url`).
- **Key order of tables** (`%json` output sorted versus insertion order elsewhere).
- **Undocumented functions**: `%autohide`, `%nextroom`, `%portalenable`, `%quoteregex`, `%roommob`, `%roomobj`. Only their DB descriptions are available.
- **Setter return values** for most "return or set" functions (`%room*`, `%arrset`, `%comset`, `%setglobal`, `%walk*`); `%pref` returns the new value (VERIFIED). Exceptions where the help states it: `%priority`, `%portalenabled` and `%threadname` return the previous value, and `%write` returns the string.
- **Case sensitivity** of `%ismember`, `%pos`, `%replace` and `%delitem`. Only `%iskey` is documented as case-insensitive, and `%sort` is case-insensitive by example. `%begins` and `%ends` are case-sensitive (VERIFIED in cMUD 3.34).
- **Windows-specific functions** with no portable equivalent: `%comactive`, `%comcreate`, `%comget`, `%comset`, `%array` (COM arrays), `%dde*`, `%mss`, `%handle`. `%sqldb` protocols other than SQLite and `%url` are CMUDPro/TeSSH-only.
