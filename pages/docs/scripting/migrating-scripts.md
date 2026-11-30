# Coming from cMUD or zMUD

azMUD takes **cMUD 3.34** as its reference. The goal is that your cMUD scripts run unchanged, and zMUD-only syntax is accepted
only where cMUD accepts it. This page lists what you may notice when you bring scripts over, in three groups: what to do with
zMUD scripts, what azMUD does differently from cMUD, and what azMUD adds.

!!! note "Breaking changes"
    [Breaking changes](breaking-changes.md) lists every change that can make an existing script behave differently, release by release, and the few places where azMUD differs from cMUD on purpose.

## Bringing your settings in

**File > Import from zMUD or cMUD...** reads cMUD packages (`.pkg`), cMUD XML, zMUD `.MUD` settings files, text exports and
whole session folders into the current session or a new one. See the [Guides](../guides/index.md).

- A cMUD package keeps its structure. Every script is read as it is.
- A zMUD `.MUD` file is always **converted** to cMUD's syntax. For a text export, azMUD asks first and suggests the conversion when it
  finds zMUD-only syntax. It tells you what it found.
- After a conversion, a **Compatibility Report** lists what was changed and what needs your attention. You can copy it or
  save it.

To check what you already have, choose **Tools > Check Scripts**. It parses every script and pattern and flags zMUD-only
syntax such as `@var = value`, `[expr]`, `<@var>`, `%%1`, single `|` and `&`, `#GALIAS`, and the old special aliases such as
`atconnect`. See [Debugging](debugging.md).

**File > Export Settings...** writes your settings back out as a cMUD 3 package or XML, so you can go back to cMUD.

!!! warning "azMUD-only features do not export"
    A script that uses `#ELSE` or `#ELSEIF`, the `azmud` Lua API, or other additions listed below will not work in cMUD.

## From zMUD

cMUD changed zMUD's language in some places, and azMUD follows cMUD. If you wrote zMUD scripts, check these. The conversion at
import handles most of them for you.

| zMUD | cMUD and azMUD | What to do |
|---|---|---|
| `[expr]` evaluated at once | Not supported. `[` and `]` are ordinary text. | Use `(expr)`, or drop the brackets. |
| `<text>` expanded at once, as in `#ALIAS @spell {cast <@spell>}` | Not supported. | Use a local: `$spell = heal;#ALIAS $spell {cast $spell}`. |
| `%1` immediate and `%%1` delayed when a script creates a setting: `#ALIAS make {#ALIAS %1 {cast %1 %%1}}` | Reversed: in the new setting `%1` is its own argument and `%%1` the creating alias's: `#ALIAS make {#ALIAS %1 {cast %%1 %1}}`. `@@var` is gone. | Swap them, use named arguments (`#ALIAS make($spell) {#ALIAS $spell($target) {cast $spell $target}}`), or turn on Preferences › Scripting › **zMUD compatibility: %1 and %%1 in settings made by scripts**. |
| `\|` and `&` as or and and | Only `\|\|`, `&&`, `OR` and `AND`. A single `\|` is the list separator. | Convert, or turn on the **zMUD compatibility** preference. See [Expressions](expressions.md#zmud-compatibility-mode). |
| `#VAR x @a+1` stores the text `2+1` | It **calculates**: `x` is 3. | Write `{@a+1}` for the text, or `"@a+1"` for the literal. |
| `#FUNC` makes an inline function | It is `#VARFUNC`. `#FUNCTION` makes a full script function. | Rename. See [Functions](functions.md). |
| `%1` inside `"..."` was substituted before parsing | Nothing expands inside quotes. `%1` is a value read at run time. | Do not quote `%1`. |
| Unused alias arguments are appended | Not appended. Write `%-1` where the rest of the line goes. | Imported aliases keep the old behaviour through the **Auto append** option. |
| `./x` is the root class, `/x` the current one | Reversed: `/x` is the root, `./x` the current class, `../x` the parent. | Check class paths. |
| `@var = value` | Write `var = value`. azMUD still accepts the old form and warns. | Remove the `@`. |
| `atconnect`, `atexit` aliases | Events: `onConnect`, `onExit`. | Rewrite as [[#EVENT]] handlers. |
| `#GALIAS`, `#GVAR` | Removed. They are reported as unknown commands. | Use packages. |
| `#PRIORITY` blocked incoming text | Not needed: text is never processed while a script runs. | `#PRIORITY` just runs its commands. |
| `#GAG` in an `#ONINPUT` trigger stopped the send | It only hides the echo. [[#NOINPUT]] stops the send. | Replace with `#NOINPUT`. |
| `#SEND` sent raw text | `#SEND` echoes and goes through `#ONINPUT` triggers. `#SENDRAW` is the raw one. | Use [[#SENDRAW]] if you need zMUD's behaviour. |
| `#MENU {File\|Exit}` ran a menu item | azMUD runs the item of its own menu bar at that path; some cMUD paths do nothing because azMUD's menus differ. | Check the path, or use [[#CMD]] with a command name. |
| `%btncol(btn,back,text)` | With both colours, text comes first. | Swap the arguments. |
| `%lastcom` | Only set when text goes to the MUD. `%lastinput` holds the last command line. | Use the right one. |
| 32-bit integers | 64-bit integers, double-precision floats. | Nothing to do. |
| `:cmd` sent to all windows; partial window names | Exact names only. | Use [[#ALL]] and [[#EXECWIN]]. |
| `#WAIT` was a short pause | A real thread. Other scripts run while it waits. | See [Threads and timing](threads.md). |
| `#T+ name` created a missing class | It never does. `#CLASS name 1` creates one. | Create the class first. |

One zMUD habit is kept: a statement that is only an expression is sent to the MUD as text. cMUD calls this a bug and says every
statement must start with a command. In `#FORALL @list {%i}` each item is sent. To run an item as a script, write `{#EXEC %i}`. The
conversion report points these out.

## From cMUD

Scripts written for cMUD 3.34 should run as they are. These are the differences you may notice. Commands and functions
azMUD dropped (DDE, COM, the Windows Script Host and others) are listed in
[What azMUD leaves out](../getting-started/not-in-azmud.md); a script that uses them still loads, but those lines do
nothing. Packages from cMUD run with cMUD 3.34's bugs turned on; see
[cMUD compatibility switches](expressions.md#cmud-compatibility-switches).

### Deliberate differences

| Behaviour | In azMUD |
|---|---|
| Recursion | An alias or function that calls itself stops after 200 levels with a "nesting too deep" error. cMUD hangs. Use `~kill` to send a word that is also an alias name. |
| Runaway loops | A loop of more than a million rounds stops with an error. A script that runs for a long time without waiting gives way to the rest of azMUD every 50 ms, so Esc works. |
| Threads | Threads are cooperative: they take turns on one script thread and switch at waits. Races can only happen across a wait. [[#SECTION]] still works. |
| MUD text while a script runs | It is held while a long script has given way, and is processed at the next real wait, as in cMUD. Timers and typed commands still run. |
| `*` in a pattern | Greedy. |
| Regular expressions | .NET's engine, not PCRE. A pattern needs balanced groups. cMUD's `\a` (letter), `\h` (hex digit) and `\p` (the `\|` character) work as in cMUD's help. |
| Files | `#FILE`, `#READ`, `#SEND file`, `#HISTSAVE`, `#DEBUGFILE`, `#IMAGE`, `#LOAD`, SQL, record databases and downloads can only reach the session's **data folder**. cMUD accepted any path. |
| [[%eval]] | Also works out text that comes from a variable, such as a formula stored with `#VAR f {@hp*2}`. [[#VARFUNC]] and `@name()` are the better way to keep a formula. |
| `#ECHO` and `#SAY` text | Fires triggers, as in cMUD. [[#PRINT]]'s text does not. Use [[#SHOW]] for text processed as if the MUD sent it. |
| An expression with spaces in a command argument | Put it in parentheses: `#MATH x (@a * 2)`, `#EVALUATE (3 * 4)`. Without them, `#MATH` uses only the first word and `#EVALUATE` works out each word on its own. |
| After `#WAITFOR` | The pattern's captures are `%pat(n)`, not `%1`. The `%1`... of the running alias or trigger keep their values. |
| A statement with a dialog function (`%prompt`, `%pick`, `%yesno`) | Runs again once the dialog is answered, so anything earlier in the same statement happens twice. Put the dialog in a statement of its own. |
| Dialog functions in gauges and expression triggers | Cannot wait. An open dialog gives an empty result and a warning. |
| Databases | They are azMUD's own SQLite files in the data folder. cMUD's `.db` and `.dbd` files are not read. Fields are created when a record first uses them, and `%dbget`'s format argument returns raw values. `#DBLOAD` of a database that does not exist creates it. |
| SQL | SQLite only. cMUD's other protocols were CMUDPro's remote drivers. |
| `#DEFAULT` | Position 10 sets the command line's class character. Stored scripts always use `/`. |
| `#STYLE` | Fonts and sizes apply to the system styles only. User styles change colours and attributes. |
| Map edits | Scripts change the map only when the mapper is in Edit map mode, as you do. The exception is switching portals ([[#PORTAL]], [[%portalenable]]), which works in Follow mode. |
| Slow walks | With a map loaded, the next step is sent on the MUD's prompt. A MUD that sends no prompt marker needs `#OK 1`. |
| MCP | Only the `mcp-negotiate` package is negotiated. |

### Not available

These cannot exist on a cross-platform client. Running one reports "not supported on this platform" once, and the script carries
on.

- Windows-only: [[#DDE]] and its `%dde` functions, `%comcreate` and `%comactive` (COM objects), the Windows Script Host
  commands `#SS`, `#SCRIPT`, `#MSS` and `%mss` (use [[#LUA]] or zScript instead), `%handle` and plugins ([[#PLUGIN]]).
- Not implemented in cMUD either: [[#FTP]], and the internal `#TEST`.
- `%gsl`, Simutronics' retired protocol, and the `%cmud` and `%session` objects.
- Partly available: `%roommob` and `%roomobj` are kept in memory only, since the map has no place to store them.

### What azMUD adds

- `#ELSEIF` and `#ELSE` as statements of their own. cMUD has only `#IF (test) {then} {else}`, which still works.
- **Lua 5.4** and the `azmud` API (triggers and timers with function callbacks, GMCP, the map, line editing, JSON), alongside cMUD's
  `zs`. See [Lua scripting](lua.md). cMUD's Lua was 5.1.
- `%gmcp` in zScript and a GMCP inspector in the debugger, plus the events `onGMCP`, `onMSDP` and `onMSSP`.
- The [Claude assistant](assistant.md) and [[#CLAUDE]].
- More map events (`onZoneEnter`, `onWalkPause`, `onWalkResume`, `onWalkMaze`), room types and flags
  ([[#ROOMKIND]], [[%roomtype]], [[%roomkinds]]), and scripts can switch portals in Follow mode.
- The trigger options `repeat`, `temp` and `ansi`, and the trigger type word `gmcp`.
- Negative and wrapping indexes in [[#CASE]].
- The `view` filter argument of [[#VIEW]] for record databases.

## Checking an imported script

1. Run **Tools > Check Scripts** and read the errors and warnings.
2. Look for text that used to rely on a zMUD behaviour: alias arguments that were appended, `%1` in quotes, `[ ]`, `< >`, a
   single `|`.
3. Try the important aliases and triggers with the **debugger** open. See [Debugging](debugging.md).
4. Check anything that touches files, the database or the Windows-only commands above.
5. If a script needs a zMUD operator you cannot change, turn on **zMUD compatibility** for that profile.
6. Ask the [Claude assistant](assistant.md) to explain a script you do not understand, or to rewrite it.

The detailed list of every cMUD behaviour and what azMUD does is kept with the project's source. Open an issue if a script
that runs in cMUD does not run in azMUD: that is a bug.
