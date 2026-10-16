# AMud.Lua: Lua scripting for aMUD

aMUD runs real **Lua 5.4** (5.4.8) for any setting whose language is Lua: triggers, aliases, alarms, events, keys,
buttons and functions. It provides two APIs:

* **cMUD compatibility.** cMUD's `zs` object, the `windows` table, `print`/`echo`/`send`/`sendraw` and the Lua 5.1
  functions cMUD scripts rely on. Scripts written for cMUD's integrated Lua should run unchanged.
* **The aMUD API.** A namespaced `amud` table, plus `matches` and `gmcp`: sending, coloured output, variables,
  triggers/aliases/timers with Lua function callbacks, events, timers, GMCP, the map, line gagging/substitution/
  recolouring, JSON and colour helpers.

Both APIs can be mixed freely in one script.

---

## 1. Basics

All Lua scripts in a session share **one Lua state**, so globals persist from one script to the next, as in cMUD.
Settings variables (`zs.var.x`, `amud.vars.x`) are saved with the session. Plain Lua globals are not.

```lua
-- trigger pattern:  ^You have (\d+) gold\.$     (language: Lua)
local gold = tonumber(zs.param(1))      -- cMUD style
local gold2 = tonumber(matches[1])      -- aMUD style (same value)
local g = ...                           -- captures are also the chunk's varargs
if gold > 1000 then send("deposit all") end
```

Captures:

| cMUD | aMUD | meaning |
|------|------|---------|
| `zs.param(0)` | `matches[0]` | whole match (trigger) / all arguments (alias) |
| `zs.param(n)` | `matches[n]`, `...` | `%n` |
| `zs.param("name")` | `matches.name` | named capture / `$name` parameter |
| `zs.params(n)` | | `%-n`: argument n and everything after it |
| `zs.numparam` | `#matches` | number of captures |

`print(...)` and `echo(...)` display their arguments separated by spaces. Tables are printed in nested form, e.g.
`{1, "two", {x = true}}`. Numbers print the way Lua 5.1 printed them: `10/2` shows `5`, not `5.0`.

---

## 2. cMUD compatibility: the `zs` object

`zs` is the session window object. Every documented member is supported.

### Window properties
| member | value |
|---|---|
| `zs.name` | session (window) name |
| `zs.windowid` | `1` |
| `zs.isvalid` | `true` |
| `zs.aborted` | `true` after the user pressed ESC (abort) during the current script |
| `windows[1]`, `windows["name"]` | the `zs` object (aMUD has one window per session) |

### Parameters
`zs.param(n)`, `zs.params(n)`, `zs.numparam`: see the table above.

### Variables: `zs.var`
```lua
print(zs.var.hp)
zs.var.hp = zs.var.hp + 10          -- persisted, like #VAR
zs.var["//WA/URL"] = "http://..."   -- class paths work
for name, value in pairs(zs.var) do ... end
```
Values are converted as in cMUD:
* String lists (`a|b|c`) become Lua arrays. Records (`key=value|...`, database variables) become Lua tables.
* Integer and float variables become numbers, as do auto-typed values that look like numbers.
* Assigning a Lua array stores a string list, and assigning a table stores a record. Nested tables are stored as JSON.
  `true`/`false` store `1`/`0`, and `nil` stores an empty value.
* String (literal) variables (`vartype` 3) are returned as text. Expanded-string variables (cMUD "String (expanded)",
  `vartype` 2, also `#VARFUNC` functions) are expanded with `%expand`, and aMUD expression variables are evaluated, by
  the zScript engine. Without the zScript engine their text is returned.
* Assigning a Lua array to a `sorted` variable stores the items sorted.

### Commands, functions and predefined variables
```lua
zs.cmd.message("Hello World")      -- #MESSAGE
zs.message("Hello World")          -- shorthand: command, then function, then predefined variable
print(zs.func.additem("item3", "item1|item2"))   -- %additem, returns a Lua table
print(zs.sys.module)               -- %module
zs.message("The time is: " .. zs.time())
```
Arguments are passed already evaluated; they are not re-parsed as zScript. Names are case-insensitive.

Commands that create or change settings return **zScript objects**. These are #ALIAS, #VAR, #ADDITEM, #TRIGGER,
#ALARM, #EVENT, #PATH, #KEY, #BUTTON, #CLASS, #STATUS and similar.
```lua
myalias = zs.alias("test", "#show hello")
zs.execalias("test")
myalias.value = "#show new script"
zs.execalias("test", 123)          -- 123 becomes %1
```

`zs.wait(ms)` and `zs.cmd.wait(ms)` pause the script like `#WAIT`, without blocking the client.

Without the zScript engine attached, these still work: echo, say, print, show, send, sendraw, var, unvar, alias,
trigger, alarm, event, class, t+, t-, gag, sub, raiseevent, sendgmcp, beep, play, clr, mxp, cr, status, wait,
`%param`/`%params`/`%numparam`, and a few predefined variables. Anything else explains that the zScript engine is
needed.

### Settings objects
```lua
a = zs.makealias{"myalias", "commands", "myclass"}           -- positional: name, value, class
t = zs.maketrigger{"you get (\\d+) coins", "split %1", isregex=true}
v = zs.makevar{name="myvar", value="x", class="myclass"}
b = zs.makebutton{"test", "#show clicked", offcol=255, transparent=false}
myvar = zs.getvar("MyVariable")    -- by name or by index 1..zs.numvar
print(myvar.class.name, myvar.name, myvar.value)
```
* `zs.make<kind>{...}` creates a setting, or changes the existing one with the same name/ID. It exists for alias,
  var, trigger, event, func, menu, button, path and status, plus key, alarm, gauge and class. None of them needs the
  zScript engine.
* `zs.get<kind>(id)` and `zs.num<kind>` exist for alias, trigger (alarms included), var, event, func, menu, path,
  button, status, class and module. An `id` string matches a setting's name or ID first, then what else identifies
  it: a trigger's pattern, a button's or menu item's caption, an event handler's event name.
* `zs.curclass`, `zs.curmodule` and `zs.module` return class and module objects. Modules are classes whose object
  type is window or module (`zs.nummodule` counts the session itself too).
* `zs.execalias(name, ...)` runs an alias, with its `$parameters` bound to the arguments.
* `zs.execfunc(name, ...)` calls a user function (`#FUNCTION`) and returns its value. A Lua-language function body
  runs directly in the Lua engine and returns its first `return` value; a zScript function runs in the zScript engine.
  Names that are not function settings (e.g. `#VARFUNC` variables) go to the zScript engine.

Names of aliases, functions and events may carry their parameters: `zs.makealias{"kk($target)", "kill $target"}`
creates alias `kk` with the parameter `$target`. Scripts see parameters as `zs.param("target")` / `matches.target`
(and as `%1..` / `...`).

Event handlers have an optional **ID** separate from the event: `zs.makeevent{"onevent", "commands", "myclass",
"myevent"}` handles `onevent` and has the ID `myevent`. `zs.getevent` finds a handler by ID or by event name. The
object's `name` is the ID, or the event name when there is no ID; `event` is always the event name.

Common object properties: `name`, `index`, `isvalid`, `class`, `value`, `enabled`, `fullname`, `priority`,
`comment` and `language`. aMUD adds `uid`, `kind`, `classpath`, `transient` (not saved) and `extensions` (a copy of
the setting's extension properties). Methods: `beginupdate()`, `endupdate()`, and aMUD's `:enable()`, `:disable()`,
`:remove()` and `:execute(...)` (which returns a function's value).

Kind-specific properties:

| kind | properties |
|---|---|
| alias | `autoappend`, `parsearg` (default true), `isregex`, `params` (list; also a `"$a,$b"` string) |
| var | `usedef`, `defval`, `vartype`, `type`, `sorted`, `text` (raw value), `params` (`#VARFUNC`) |
| trigger | `trigger`, `waitcr`, `bothcr`, `isalarm`, `isregex`, `isexp`, `iscommand`, `trigcolor`, `verbatim`, `iscolor`, `exclusive`, `notrig`, `curcond`, `condkind`; aMUD: `type`, `param`, `linecolor`, `casesensitive`, `repeat`, `temp`, `states` |
| event | `event`, `id`, `params` |
| func | `params` |
| menu | `caption`, `subclass`, `id`, `isseparator` |
| class | `eninit`, `disinit`, `submenu`, `setdef`, `hidden`; aMUD: `objecttype`, `guid`, `onenable`, `ondisable`, `language` |
| module | `ispublished`, `isexternal`, `haswindow`, `isvisible`, `attachcommand`, `showstatbar` |
| key | `key`; aMUD: `chain`, `send`, `nosend`, `append`, `options` (flags 1 chain, 2 send, 4 append) |
| button | `caption`/`oncaption`, `offcaption`, `oncommand`, `offcommand`, `istoggle`, `seper`, `multistate`, `ismenu`, `isgauge`, `toggle` (variable), `tooltip`, `panelnum`, `boolval`, `butw`, `buth`, `butl`, `butt`, `autosize`, `autopos`, `offcol`, `oncol`, `textcol`, `transparent`, `explore`, `doinset`, `bitname`, `margin`, `iconleft`, `alignright`, `dostack`, `showbar`, `gaugelowcol`, `gaugebackcol`, `gaugemax`, `gaugelow`; aMUD: `type`, `variable`, `hint`, `width`, `height`, `left`, `top`, `color`, `offcolor`, `image`, `inset` |
| gauge | `caption`, `gaugemax`, `gaugelow`, `color`, `gaugelowcol`, `gaugebackcol` |
| status | `showinbar`, `showinwin` |

Where the values are stored:

* `vartype` uses cMUD's codes: 0 auto, 1 integer, 2 string (expanded), 3 string (literal), 4 string list,
  5 record, 6 array, 7 float, 8 COM object. aMUD's JSON variables report 5 and its expression variables report 2.
  `type` takes names: `auto`, `string`, `expanded`, `integer`, `float`, `stringlist`, `record`, `array`,
  `comobject`, `json`, `expression`.
* A trigger's `isexp`, `iscommand`, `condkind` (for state 0) and `type` all set its state-0 trigger type. Type names:
  `pattern`, `expression`, `input`, `mxp`, `gmcp`, `telnet`, `within`, `wait`, `duration`, `skip`, `reparse`,
  `looppattern`, `looplines`, `loopexpression`, `manual`. `condkind` of a later state sets that state's type.
  `trigcolor` and `linecolor` set the line colour the line must start in (`trigcolor` reads back as a number when it
  is one, 0 when unset).
* `ispublished`/`ismodule` make a class a module and `haswindow` makes it a window (`objecttype` sets it directly).
* A button's `type` is `push`, `toggle`, `multistate`, `gauge`, `separator` or `menu`. `istoggle`, `seper`,
  `multistate`, `ismenu` and `isgauge` set it too.
* Everything else without a place of its own in aMUD's model is kept in the setting's **extensions**, which are saved
  with the profile and exported to cMUD where possible: button geometry, colours and images (`button.width`,
  `button.offColor`, `button.image`, `button.transparent`, ...), gauge colours (`gauge.lowColor`,
  `gauge.backColor`), status options (`status.showInBar`, `status.showInWin`) and cMUD window options aMUD does not
  use (`cmud.isExternal`, `cmud.isVisible`, `cmud.attachCommand`, `cmud.showStatBar`). Values are strings; booleans
  are stored as `1`/`0` and read back as booleans, numbers as numbers. Unset properties read as cMUD's defaults.
* Any extension can also be read and written by its key: `b["button.toolbar"] = "Main"`. Assigning `nil` removes it.

So every property a script sets is saved.

### Lua 5.1 compatibility
cMUD embedded Lua 5.1, so aMUD adds the functions 5.4 removed: `loadstring`, `unpack`, `table.getn`, `table.maxn`,
`table.foreach`, `table.foreachi`, `math.pow`, `math.mod`, `math.ldexp`, `math.frexp`, `math.log10`, `math.atan2`,
`math.cosh`, `math.sinh`, `math.tanh`, `string.gfind`, `getfenv`, `setfenv` and `gcinfo`.

Remaining differences from Lua 5.1:
* Integers and floats are distinct in 5.4. aMUD's output functions print `5.0` as `5`, but the `..` operator and
  `tostring` still produce `"5.0"`. Use `math.floor` or `//` if that matters.
* `%` in a `string.gsub` replacement must be followed by a digit or `%`.
* `module()` and `setfenv(0, ...)` are not available.

### Not supported (yet)
* COM objects, WSH languages, and `windows[...]` for windows other than the session.

---

## 3. The aMUD API

### Output and input
```lua
amud.send("n", "e", "open door")        -- each argument is sent as a line (no alias processing)
amud.sendraw("\3")                      -- raw, no newline
amud.echo("Low HP!", "bold red")        -- local output with a style
amud.echo("text", "yellow", "blue")     -- foreground, background
amud.cecho("<red>Danger:<reset> run!")  -- colour markup; << is a literal <
amud.show("A line as if from the MUD")  -- triggers fire on it
amud.mxp("<b>bold</b>")                 -- MXP (secure mode)
amud.execute("kill orc;loot")           -- full command-line processing (aliases, #commands, speedwalks)
amud.zscript("#echo hi")                -- run zScript code
amud.eval("@hp * 2")                    -- evaluate a zScript expression
amud.status("ready")  amud.sound("ding.wav")  amud.beep()  amud.clear()
amud.connect("host", 4000)  amud.disconnect()  amud.isconnected()
amud.profile()                          -- {name, host, port, character, mapfile, encoding}
amud.time()                             -- seconds since 1970, fractional
amud.wait(1.5)                          -- pause this script for 1.5 s (the client keeps running)
amud.aborted()                          -- true if the user pressed ESC
```

**Style specs** are words separated by spaces. Attributes are `bold`, `italic`, `underline`, `blink`, `reverse`,
`strike` and `faint`. A colour can be a name (`red`, `bright red`, `lightblue`, `orange`, `gray`, ...), `#rgb` /
`#rrggbb`, an ANSI index from 0 to 15, or `default`. A colour after `on` is the background. For example:
`"bold yellow on #000080"`.

### Variables
```lua
amud.vars.hp = 100             -- same as zs.var
amud.getvar("hp")  amud.setvar("gold", 50, "Money")  amud.delvar("gold")
```

### Triggers, aliases, timers, keys, buttons
Each takes either `(primary, action, options)` or a single table. The action is a **Lua function**, a Lua script
string, or `zscript = "..."`. These calls create real settings: they appear in the settings editor and follow class
enabling. A setting with a string body is saved like any other. A setting that calls a Lua function is marked
**not saved** (`transient`) and is removed when the session closes, because the function cannot be saved, so create
those again from a startup script. If its script is replaced (from Lua or in the settings editor) it becomes an
ordinary setting and is saved again.
```lua
amud.trigger("^(\\w+) hits you", function(who) amud.echo(who .. " attacks!", "red") end,
             { regex = true, name = "hit", class = "Combat" })
amud.trigger{ pattern = "You are hungry", script = "amud.send('eat bread')", prompt = true }
amud.alias("heal", function(target) amud.send("cast heal " .. (target or "me")) end)
amud.timer(30, function() amud.send("save") end, { name = "autosave" })   -- alarm "*30"
amud.timer{ interval = 5, once = true, script = "..." }                    -- alarm "+5"
amud.key("F5", function() amud.send("flee") end)
amud.func("double", function(x) return x * 2 end)                        -- #FUNCTION: @double(21) in zScript
amud.menu("Kill", function() amud.send("kill " .. amud.vars.target) end)  -- speed-menu item (#MENU)
amud.tab("Gandalf")                                                       -- tab-completion word (#TAB)
amud.direction("q", "enter portal", { reverse = "z", mapdir = "other" })  -- speedwalk direction (#DIR)
```
Trigger options:
* `regex`: the pattern is a regular expression. Without it, the pattern uses zMUD/cMUD syntax.
* `name`: the trigger ID. Creating a trigger with an existing name replaces it.
* `class`, `priority`, `enabled`, `prompt`, `online`, `input` (a command-input trigger, #ONINPUT), `stop`,
  `casesensitive`, `repeat`, `oneshot` and `matchcolor` are also accepted.
* `verbatim` (match the pattern literally), `notrig` (other triggers do not fire on text this trigger's script
  shows), `linecolor` (the line must start in this colour), `param` and `type` (`"expression"`, `"input"`, `"mxp"`,
  `"gmcp"`, `"telnet"`, ... as above; the pattern is then the expression, MXP tag or GMCP package).
* `transient = true` creates a setting that is not saved.
* All the cMUD property names (`isregex`, `bothcr`, ...) work too.

Every call returns a settings object with the same properties as the zs objects, plus these methods:
* `:enable()`, `:disable()`, `:remove()`, `:execute(...)`.
* For triggers: `:reset()`, `:fire()`, `:setcondition(n)`, `:suspend()`, `:resume()`, and the `state` property.
* For alarms: `:suspend()`, `:resume()`, and the `remaining` property (seconds).

```lua
amud.enable("Combat")  amud.disable("hit")  amud.isenabled("Combat")   -- classes first, then triggers, then anything
amud.get("hit")  amud.remove("hit")  amud.class("Combat/Healing"):disable()  amud.resettriggers()
```

### Events
```lua
local h = amud.on("onLevel", function(level, class) ... end)          -- { name = "id" } gives the handler an ID
amud.raise("onLevel", 10, "mage")
amud.off(h)
```
Built-in events include `onConnect`, `onDisconnect`, `onGMCP` (package, json) and `gmcp.<Package>`.

### Transient timers
```lua
local t = amud.after(2, function(a, b) ... end, "x", "y")   -- once
local r = amud.every(1, function() ... return false end)     -- repeats; return false (or r:cancel()) to stop
t:cancel()  r:active()
```
These timers do not create settings and are never saved.

### The current line (triggers)
`amud.line` is `nil` outside triggers.
```lua
amud.line.text, amud.line.prompt, amud.line.matchstart, amud.line.matchlength, amud.line.matchtext
amud.line:gag()                        -- or amud.gag()
amud.line:sub("ORC")                   -- replace the matched text (or amud.sub("ORC"))
amud.line:sub("x", 1, 2)               -- replace characters 1..2
amud.line:replace("whole new line")
amud.line:color("bold yellow", "red")  -- recolour the match (or the whole line if nothing matched)
amud.line:color("green", nil, 8, 4)    -- recolour characters 8..11
amud.line:colorall("blue")
amud.line:insert("(he looks angry)", "red")   -- show a line after this one
amud.line:stop()                        -- no further triggers on this line
amud.line:styles()                      -- { {text=, start=, fg=, bg=, bold=, ...}, ... }
```

### GMCP
`gmcp` is kept up to date automatically. For example, `Char.Vitals {"hp":90}` becomes `gmcp.Char.Vitals.hp == 90`.
It mirrors the session's merged data (a message only carrying `hp` keeps the other keys, as in cMUD). Package names are
case-insensitive: the package tables keep the server's casing (`pairs(gmcp)` shows `char` for Aardwolf) but
`gmcp.Char.Vitals`, `gmcp.char.vitals` and `amud.gmcp.get("CHAR.VITALS")` all find it. Keys inside the data are as
sent. cMUD's own Lua had no GMCP access; this table is aMUD's (Mudlet-style). See
[docs/reference/gmcp.md](../../docs/reference/gmcp.md).
```lua
amud.sendgmcp("Core.Supports.Set", { "Char 1", "Room 1" })   -- tables are JSON-encoded
amud.sendgmcp("Core.Hello", '{"client":"aMUD"}')             -- strings are sent verbatim (must be JSON)
amud.ongmcp("Char", function(data, package, json) ... end)   -- Char and all Char.* messages
amud.on("gmcp.Char.Vitals", function(package, json) ... end)
amud.gmcp.get("Room.Info")
amud.gmcp.supports()                                         -- {"Char 1", "Room 1", ...}: what the server was told
amud.gmcp.add("IRE.Composer 1", {"External.Discord 1"})     -- Core.Supports.Add on this connection
amud.gmcp.remove("Group")                                    -- Core.Supports.Remove (names only)
```

### Map
```lua
amud.map.available()  amud.map.current()        -- room id or nil
local r = amud.map.room()                        -- {id, vnum, name, description, zone, zoneid, x, y, z, shortname,
                                                 --  notes, exits = {{dir="n", command, to, door, locked, hidden}},
                                                 --  properties}; vnum is the MUD's room number (nil if unknown)
amud.map.room(1234)  amud.map.find("temple")
amud.map.path(1234)  amud.map.speedwalk(1234)  amud.map.walk(1234)   -- from the current room (or pass `from`)
amud.map.pathrooms(1234)                         -- room ids along the path, both ends included
amud.map.setroom(1234)  amud.map.getprop(id, key)  amud.map.setprop(id, key, value)
amud.map.getprop(id, "type")                     -- the room's type alone ("kind" is cMUD's %roomkind, with its bits);
                                                 -- "forceentry", "pause", "donotenter": 1 or 0
amud.map.kinds()                                 -- the room types, {[number] = name} (type 0 included)
amud.map.setkind("shop", "red", 64)              -- add a type, or change the one of that name; its number, or -1
amud.map.removekind("shop")                      -- its rooms become type 0; false when there is none
amud.map.kindprop("shop", "num")                 -- name, num, color, desc, rooms; a third argument sets it
                                                 -- (changing types needs Edit map, as every map change does)
amud.map.move("n")                               -- tell the mapper a command is sent; true if it was a movement
amud.map.cancelmove()  amud.map.cancelmove(true) -- #NODIR: cancel the last pending move, or all of them
amud.map.confirmmove()                           -- #OK: confirm the oldest pending move
amud.map.directions()                            -- {{char, reverse, dir, commands, command}, ...}
local l = amud.map.onchange(function(id) ... end)  l.cancel()
```
`amud.map.directions()` works without a map. It lists the profile's enabled direction settings (#DIR) in priority
order, or cMUD's stock English directions (n s e w u d, h=nw j=ne k=sw l=se) when the profile has none, as the
mapper and the speedwalker do.

### JSON and colours
```lua
amud.json.encode({ a = {1, 2} })        -- '{"a":[1,2]}'  (object keys are sorted; pass true to pretty-print)
amud.json.decode('{"hp": 5}')
amud.json.array({})  amud.json.object({})  amud.json.null
amud.ansi("bold red")                   -- ANSI escape sequence (24-bit colour)
amud.stripansi(text)
amud.color.parse("bold red on blue")    -- {fg="#CD0000", bg="#0000EE", bold=true, ...}
amud.color.rgb(255, 128, 0)  amud.color.frombgr(255)  amud.color.tobgr("#ff0000")  amud.color.names()
```

### Modules
`require("mylib.utils")` loads `mylib/utils.lua` or `mylib/utils/init.lua` from the profile's scripts directory.
`dofile` and `loadfile` also resolve paths there. Other paths are refused.

---

## 4. Safety

* **Runaway scripts are stopped.** Limits apply per top-level execution: 200 million VM instructions, 5 seconds,
  and 512 MB of Lua memory. The user sees an error like
  `Lua error in trigger "x" line 3: script stopped: it exceeded the limit of ...`. Catching the error with `pcall`
  does not help.
* **Sandbox.** These are removed by default:
  * `io`
  * `os.execute`, `os.exit`, `os.getenv`, `os.setlocale`, `os.remove`, `os.rename`, `os.tmpname`
  * the `debug` library, except `debug.traceback`
  * loading binary chunks
  * C modules
  * files outside the scripts directory

  `os.time`, `os.clock` and `os.date` remain. `LuaEngineOptions.AllowedUnsafeFeatures` can re-enable each one.
* **No .NET access.** Scripts cannot reach .NET types. aMUD uses KeraLua, the plain Lua C API binding from the
  NLua project, not NLua's reflection bridge.
* **Errors** name the setting, its class and the line, e.g.
  `Lua error in alias "heal" (Magic) line 2: attempt to call a nil value (global 'sned')`.
  An error inside a function from another chunk also names that chunk, e.g. `(combat.lua:12)`.

---

## 5. For host developers

```csharp
var lua = new LuaScriptEngine(new LuaEngineOptions { ScriptsDirectory = profileScriptsDir })
{
    Bridge = zscriptBridge,          // IZScriptBridge over the zScript engine (optional)
};
session.RegisterEngine(lua);         // calls lua.Initialize(session)
lua.ScriptError += (_, e) => ...;    // structured errors (also sent to IClientHost.Error)
lua.ExecuteCommandLine(text);        // cMUD's Lua command line (Ctrl-`): prints expression values
lua.RequestAbort();                  // ESC: any thread (IScriptEngine.Abort does the same)
lua.Dispose();                       // at session end
```

* **Thread affinity.** The engine is single-threaded. Every member except `RequestAbort` must be called on the
  session's script thread. The engine calls `IClientHost` only from inside those calls, or from actions it scheduled
  with `IClientHost.Schedule`: timers, `amud.wait` and `zs.wait`. `IMapService.CurrentRoomChanged` must also be raised
  on the script thread.
* `Execute`, `Evaluate` and `Run` never throw for script errors. They report through `IClientHost.Error`.
  * `Run(code, ctx)` (`IScriptEngine.Run`) returns the chunk's first return value as a .NET value (null, bool, long,
    double, string, list, dictionary or setting). Use it for Lua-language `#FUNCTION` bodies; the arguments are
    `ctx.Args[1..]`, and `ctx.Named` holds the function's `$parameters`.
  * `Evaluate` formats the result for zScript: `true`/`false` become `1`/`0`, and tables become lists or records.
  * `CallFunction("lib.fn", args)` calls a global Lua function.
* `ScriptContext.Args[1..]` are passed to the chunk as `...`. `Args[0]` is `%0`. `Named` holds the named captures.
* The `gmcp` table is refreshed from `IClientHost.GmcpData` before each top-level execution.
* Settings created with Lua function callbacks have the script `return amud._invoke("<setting id>", ...)`, language
  Lua and `Transient = true`, so persistence never saves them. The engine removes them on `Dispose`. As a safety
  net it also removes such settings on `Initialize`: they can only be left over from profiles saved before
  `Transient` existed (or copied in from elsewhere), and the function they call is gone.
* `IScriptEngine.SettingsChanged(item)`: the engine caches nothing about settings except which settings are its
  callback settings. When one's script is replaced from outside, it stops being one: it is saved again and not removed
  on `Dispose`. The engine never calls `NotifySettingsChanged` from it.
* `ZScriptValues` converts between .NET values and cMUD text (string lists, records, numbers) for bridge
  implementers.

### Platform support
KeraLua 1.4.9 ships native Lua 5.4.8 for these platforms:

| platform | native | minimum OS |
|---|---|---|
| macOS | universal x64 + arm64 dylib | macOS 15 |
| Windows | x64, x86, arm64 | |
| Linux | x64, arm64 | |
| Android | | |
| iOS / tvOS / Mac Catalyst | frameworks | iOS 9 |

KeraLua is pinned to **1.4.9** on purpose. Its macOS dylib requires macOS 15; the 1.4.10 dylib requires macOS 26.
To support older macOS, either pin 1.4.1 (macOS 13.6) or build `liblua54` ourselves. Lua is portable C, so that is
a small CI job, and it would also let us choose compile options.

**iPad/iOS:**
* The iOS framework's slices are arm64 (device) and x86_64 (Intel simulator). There is no arm64 simulator slice, so
  Apple Silicon simulators need a custom build.
* Lua is an interpreter with no JIT, so it is allowed on iOS.
* All callbacks go through one static `[MonoPInvokeCallback]` entry point, as AOT reverse P/Invoke requires. Engine
  instances are found through the Lua state rather than delegate closures.
* The engine has not been tested on a device yet.
