# AzMud.Lua: Lua scripting for azMUD

azMUD runs real **Lua 5.4** (5.4.8) for any setting whose language is Lua: triggers, aliases, alarms, events, keys,
buttons and functions. It provides two APIs:

* **cMUD compatibility.** cMUD's `zs` object, the `windows` table, `print`/`echo`/`send`/`sendraw` and the Lua 5.1
  functions cMUD scripts rely on. Scripts written for cMUD's integrated Lua should run unchanged.
* **The azMUD API.** A namespaced `azmud` table, plus `matches` and `gmcp`: sending, coloured output, variables,
  triggers/aliases/timers with Lua function callbacks, events, timers, GMCP, the map, line gagging/substitution/
  recolouring, JSON and colour helpers.

Both APIs can be mixed freely in one script.

---

## 1. Basics

All Lua scripts in a session share **one Lua state**, so globals persist from one script to the next, as in cMUD.
Settings variables (`zs.var.x`, `azmud.vars.x`) are saved with the session. Plain Lua globals are not.

```lua
-- trigger pattern:  ^You have (\d+) gold\.$     (language: Lua)
local gold = tonumber(zs.param(1))      -- cMUD style
local gold2 = tonumber(matches[1])      -- azMUD style (same value)
local g = ...                           -- captures are also the chunk's varargs
if gold > 1000 then send("deposit all") end
```

Captures:

| cMUD | azMUD | meaning |
|------|------|---------|
| `zs.param(0)` | `matches[0]` | whole match (trigger) / all arguments (alias) |
| `zs.param(n)` | `matches[n]`, `...` | `%n` |
| `zs.param("name")` | `matches.name` | named capture / `$name` parameter |
| `zs.params(n)` | | `%-n`: argument n and everything after it |
| `zs.numparam` | `#matches` | number of captures |

`print(...)`, `echo(...)` and `azmud.print(...)` display their arguments separated by spaces. Tables are printed in
nested form, e.g. `{1, "two", {x = true}}`. Numbers print the way Lua 5.1 printed them: `10/2` shows `5`, not `5.0`.
Their output goes through trigger processing with `#SAY` timing: inside a trigger it is queued until that line has been
processed by all its triggers and displayed. `azmud.say(...)` is the direct form of the same path. `Print(...)` /
`azmud.Print(...)` use the same formatting but write local output that triggers do not see; `azmud.echo(...)` and
`azmud.cecho(...)` are also local.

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
| `windows[1]`, `windows["name"]` | the `zs` object (azMUD has one window per session) |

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
  `vartype` 2, also `#VARFUNC` functions) are expanded with `%expand`, and azMUD expression variables are evaluated, by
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
`comment` and `language`. azMUD adds `uid`, `kind`, `classpath`, `transient` (not saved) and `extensions` (a copy of
the setting's extension properties). Methods: `beginupdate()`, `endupdate()`, and azMUD's `:enable()`, `:disable()`,
`:remove()` and `:execute(...)` (which returns a function's value).

Kind-specific properties:

| kind | properties |
|---|---|
| alias | `autoappend`, `parsearg` (default true), `isregex`, `params` (list; also a `"$a,$b"` string) |
| var | `usedef`, `defval`, `vartype`, `type`, `sorted`, `text` (raw value), `params` (`#VARFUNC`) |
| trigger | `trigger`, `waitcr`, `bothcr`, `isalarm`, `isregex`, `isexp`, `iscommand`, `trigcolor`, `verbatim`, `iscolor`, `exclusive`, `notrig`, `curcond`, `condkind`; azMUD: `type`, `param`, `linecolor`, `casesensitive`, `repeat`, `temp`, `states` |
| event | `event`, `id`, `params` |
| func | `params` |
| menu | `caption`, `subclass`, `id`, `isseparator` |
| class | `eninit`, `disinit`, `submenu`, `setdef`, `hidden`; azMUD: `objecttype`, `guid`, `onenable`, `ondisable`, `language` |
| module | `ispublished`, `isexternal`, `haswindow`, `isvisible`, `attachcommand`, `showstatbar` |
| key | `key`; azMUD: `chain`, `send`, `nosend`, `append`, `options` (flags 1 chain, 2 send, 4 append) |
| button | `caption`/`oncaption`, `offcaption`, `oncommand`, `offcommand`, `istoggle`, `seper`, `multistate`, `ismenu`, `isgauge`, `toggle` (variable), `tooltip`, `panelnum`, `boolval`, `butw`, `buth`, `butl`, `butt`, `autosize`, `autopos`, `offcol`, `oncol`, `textcol`, `transparent`, `explore`, `doinset`, `bitname`, `margin`, `iconleft`, `alignright`, `dostack`, `showbar`, `gaugelowcol`, `gaugebackcol`, `gaugemax`, `gaugelow`; azMUD: `type`, `variable`, `hint`, `width`, `height`, `left`, `top`, `color`, `offcolor`, `image`, `inset` |
| gauge | `caption`, `gaugemax`, `gaugelow`, `color`, `gaugelowcol`, `gaugebackcol` |
| status | `showinbar`, `showinwin` |

Where the values are stored:

* `vartype` uses cMUD's codes: 0 auto, 1 integer, 2 string (expanded), 3 string (literal), 4 string list,
  5 record, 6 array, 7 float, 8 COM object. azMUD's JSON variables report 5 and its expression variables report 2.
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
* Everything else without a place of its own in azMUD's model is kept in the setting's **extensions**, which are saved
  with the profile and exported to cMUD where possible: button geometry, colours and images (`button.width`,
  `button.offColor`, `button.image`, `button.transparent`, ...), gauge colours (`gauge.lowColor`,
  `gauge.backColor`), status options (`status.showInBar`, `status.showInWin`) and cMUD window options azMUD does not
  use (`cmud.isExternal`, `cmud.isVisible`, `cmud.attachCommand`, `cmud.showStatBar`). Values are strings; booleans
  are stored as `1`/`0` and read back as booleans, numbers as numbers. Unset properties read as cMUD's defaults.
* Any extension can also be read and written by its key: `b["button.toolbar"] = "Main"`. Assigning `nil` removes it.

So every property a script sets is saved.

### Lua 5.1 compatibility
cMUD embedded Lua 5.1, so azMUD adds the functions 5.4 removed: `loadstring`, `unpack`, `table.getn`, `table.maxn`,
`table.foreach`, `table.foreachi`, `math.pow`, `math.mod`, `math.ldexp`, `math.frexp`, `math.log10`, `math.atan2`,
`math.cosh`, `math.sinh`, `math.tanh`, `string.gfind`, `getfenv`, `setfenv` and `gcinfo`.

Remaining differences from Lua 5.1:
* Integers and floats are distinct in 5.4. azMUD's output functions print `5.0` as `5`, but the `..` operator and
  `tostring` still produce `"5.0"`. Use `math.floor` or `//` if that matters.
* `%` in a `string.gsub` replacement must be followed by a digit or `%`.
* `module()` and `setfenv(0, ...)` are not available.

### Not supported (yet)
* COM objects, WSH languages, and `windows[...]` for windows other than the session.

---

## 3. The azMUD API

### Output and input
```lua
azmud.send("n", "e", "open door")        -- each argument is sent as a line (no alias processing)
azmud.sendraw("\3")                      -- raw, no newline
azmud.echo("Low HP!", "bold red")        -- local output with a style
azmud.echo("text", "yellow", "blue")     -- foreground, background
azmud.cecho("<red>Danger:<reset> run!")  -- colour markup; << is a literal <
azmud.show("A line as if from the MUD")  -- triggers fire on it
azmud.mxp("<b>bold</b>")                 -- MXP (secure mode)
azmud.execute("kill orc;loot")           -- full command-line processing (aliases, #commands, speedwalks)
azmud.zscript("#echo hi")                -- run zScript code
azmud.eval("@hp * 2")                    -- evaluate a zScript expression
azmud.status("ready")  azmud.sound("ding.wav")  azmud.beep()  azmud.clear()
azmud.connect("host", 4000)  azmud.disconnect()  azmud.isconnected()
azmud.profile()                          -- {name, host, port, character, mapfile, encoding}
azmud.time()                             -- seconds since 1970, fractional
azmud.wait(1.5)                          -- pause this script for 1.5 s (the client keeps running)
azmud.aborted()                          -- true if the user pressed ESC
```

**Style specs** are words separated by spaces. Attributes are `bold`, `italic`, `underline`, `blink`, `reverse`,
`strike` and `faint`. A colour can be a name (`red`, `bright red`, `lightblue`, `orange`, `gray`, ...), `#rgb` /
`#rrggbb`, an ANSI index from 0 to 15, or `default`. A colour after `on` is the background. For example:
`"bold yellow on #000080"`.

### Variables
```lua
azmud.vars.hp = 100             -- same as zs.var
azmud.getvar("hp")  azmud.setvar("gold", 50, "Money")  azmud.delvar("gold")
```

### Triggers, aliases, timers, keys, buttons
Each takes either `(primary, action, options)` or a single table. The action is a **Lua function**, a Lua script
string, or `zscript = "..."`. These calls create real settings: they appear in the settings editor and follow class
enabling. A setting with a string body is saved like any other. A setting that calls a Lua function is marked
**not saved** (`transient`) and is removed when the session closes, because the function cannot be saved, so create
those again from a startup script. If its script is replaced (from Lua or in the settings editor) it becomes an
ordinary setting and is saved again.
```lua
azmud.trigger("^(\\w+) hits you", function(who) azmud.echo(who .. " attacks!", "red") end,
             { regex = true, name = "hit", class = "Combat" })
azmud.trigger{ pattern = "You are hungry", script = "azmud.send('eat bread')", prompt = true }
azmud.alias("heal", function(target) azmud.send("cast heal " .. (target or "me")) end)
azmud.timer(30, function() azmud.send("save") end, { name = "autosave" })   -- alarm "*30"
azmud.timer{ interval = 5, once = true, script = "..." }                    -- alarm "+5"
azmud.key("F5", function() azmud.send("flee") end)
azmud.func("double", function(x) return x * 2 end)                        -- #FUNCTION: @double(21) in zScript
azmud.menu("Kill", function() azmud.send("kill " .. azmud.vars.target) end)  -- speed-menu item (#MENU)
azmud.tab("Gandalf")                                                       -- tab-completion word (#TAB)
azmud.direction("q", "enter portal", { reverse = "z", mapdir = "other" })  -- speedwalk direction (#DIR)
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
azmud.enable("Combat")  azmud.disable("hit")  azmud.isenabled("Combat")   -- classes first, then triggers, then anything
azmud.get("hit")  azmud.remove("hit")  azmud.class("Combat/Healing"):disable()  azmud.resettriggers()
```
Enabling/disabling a class (including `:enable()`/`:disable()` on its object, `zs.cmd('class')` and
`azmud.enable`/`azmud.disable`) also toggles every nested folder and every setting inside them (triggers, aliases,
variables, ...); their own switches are written. An item's active state is read from its own switch alone: folders do
not affect the settings inside them.

### Events
```lua
local h = azmud.on("onLevel", function(level, class) ... end)          -- { name = "id" } gives the handler an ID
azmud.raise("onLevel", 10, "mage")
azmud.off(h)
```
Built-in events include `onConnect`, `onDisconnect`, `onGMCP` (package, json), `gmcp.<Package>` and `onGA` (Telnet Go Ahead, no arguments).

### Transient timers
```lua
local t = azmud.after(2, function(a, b) ... end, "x", "y")   -- once
local r = azmud.every(1, function() ... return false end)     -- repeats; return false (or r:cancel()) to stop
t:cancel()  r:active()
```
These timers do not create settings and are never saved.

### The current line (triggers)
`azmud.line` is `nil` outside triggers.
```lua
azmud.line.text, azmud.line.prompt, azmud.line.matchstart, azmud.line.matchlength, azmud.line.matchtext
azmud.line:gag()                        -- or azmud.gag()
azmud.line:sub("ORC")                   -- replace the matched text (or azmud.sub("ORC"))
azmud.line:sub("x", 1, 2)               -- replace characters 1..2
azmud.line:replace("whole new line")
azmud.line:color("bold yellow", "red")  -- recolour the match (or the whole line if nothing matched)
azmud.line:color("green", nil, 8, 4)    -- recolour characters 8..11
azmud.line:colorall("blue")
azmud.line:insert("(he looks angry)", "red")   -- show a line after this one
azmud.line:stop()                        -- no further triggers on this line
azmud.line:styles()                      -- { {text=, start=, fg=, bg=, bold=, ...}, ... }
```

### GMCP
`gmcp` is kept up to date automatically. For example, `Char.Vitals {"hp":90}` becomes `gmcp.Char.Vitals.hp == 90`.
It mirrors the session's merged data (a message only carrying `hp` keeps the other keys, as in cMUD). Package names are
case-insensitive: the package tables keep the server's casing (`pairs(gmcp)` shows `char` for Aardwolf) but
`gmcp.Char.Vitals`, `gmcp.char.vitals` and `azmud.gmcp.get("CHAR.VITALS")` all find it. Keys inside the data are as
sent. cMUD's own Lua had no GMCP access; this table is azMUD's (Mudlet-style). See
[docs/reference/gmcp.md](../../docs/reference/gmcp.md).
```lua
azmud.sendgmcp("Core.Supports.Set", { "Char 1", "Room 1" })   -- tables are JSON-encoded
azmud.sendgmcp("Core.Hello", '{"client":"azMUD"}')             -- strings are sent verbatim (must be JSON)
azmud.ongmcp("Char", function(data, package, json) ... end)   -- Char and all Char.* messages
azmud.on("gmcp.Char.Vitals", function(package, json) ... end)
azmud.gmcp.get("Room.Info")
azmud.gmcp.supports()                                         -- {"Char 1", "Room 1", ...}: what the server was told
azmud.gmcp.add("IRE.Composer 1", {"External.Discord 1"})     -- Core.Supports.Add on this connection
azmud.gmcp.remove("Group")                                    -- Core.Supports.Remove (names only)
```

### Map
```lua
azmud.map.available()  azmud.map.current()        -- room id or nil
local r = azmud.map.room()                        -- {id, vnum, name, description, zone, zoneid, x, y, z, shortname,
                                                 --  notes, exits = {{dir="n", command, to, door, locked, hidden}},
                                                 --  properties}; vnum is the MUD's room number (nil if unknown)
azmud.map.room(1234)  azmud.map.find("temple")
azmud.map.path(1234)  azmud.map.speedwalk(1234)  azmud.map.walk(1234)   -- from the current room (or pass `from`)
azmud.map.pathrooms(1234)                         -- room ids along the path, both ends included
azmud.map.setroom(1234)  azmud.map.getprop(id, key)  azmud.map.setprop(id, key, value)
azmud.map.getprop(id, "type")                     -- the room's type alone ("kind" is cMUD's %roomkind, with its bits);
                                                 -- "forceentry", "pause", "donotenter": 1 or 0
azmud.map.kinds()                                 -- the room types, {[number] = name} (type 0 included)
azmud.map.setkind("shop", "red", 64)              -- add a type, or change the one of that name; its number, or -1
azmud.map.removekind("shop")                      -- its rooms become type 0; false when there is none
azmud.map.kindprop("shop", "num")                 -- name, num, color, desc, rooms; a third argument sets it
                                                 -- (changing types needs Edit map, as every map change does)
azmud.map.move("n")                               -- tell the mapper a command is sent; true if it was a movement
azmud.map.cancelmove()  azmud.map.cancelmove(true) -- #NODIR: cancel the last pending move, or all of them
azmud.map.confirmmove()                           -- #OK: confirm the oldest pending move
azmud.map.directions()                            -- {{char, reverse, dir, commands, command}, ...}
local l = azmud.map.onchange(function(id) ... end)  l.cancel()
```
`azmud.map.directions()` works without a map. It lists the profile's enabled direction settings (#DIR) in priority
order, or cMUD's stock English directions (n s e w u d, h=nw j=ne k=sw l=se) when the profile has none, as the
mapper and the speedwalker do.

### JSON and colours
```lua
azmud.json.encode({ a = {1, 2} })        -- '{"a":[1,2]}'  (object keys are sorted; pass true to pretty-print)
azmud.json.decode('{"hp": 5}')
azmud.json.array({})  azmud.json.object({})  azmud.json.null
azmud.ansi("bold red")                   -- ANSI escape sequence (24-bit colour)
azmud.stripansi(text)
azmud.color.parse("bold red on blue")    -- {fg="#CD0000", bg="#0000EE", bold=true, ...}
azmud.color.rgb(255, 128, 0)  azmud.color.frombgr(255)  azmud.color.tobgr("#ff0000")  azmud.color.names()
```

### Text encoding (UTF-8 ⇄ GBK)
For Chinese MUDs whose data bypasses the session's own encoding (URLs, HTTP replies, files, binary protocols):
```lua
azmud.u2g("中文")           -- GBK byte string: 4 bytes D6 D0 CE C4 (#s == 4, string.byte(s,1) == 0xD6)
azmud.g2u(bytes)            -- decode a GBK byte string to a normal UTF-8 Lua string
g2u(u2g("中文")) == "中文"  -- round trip; global aliases u2g/g2u work too
```
`u2g` returns a raw byte string (Lua strings are byte containers), so `#s` and `string.byte` see the GBK bytes.
Characters GBK cannot encode become `?`; invalid GBK bytes decode to U+FFFD. `g2u` expects a string (numbers are
rejected). Mirrors the zScript `%u2g` / `%g2u` functions.

### Modules
`require("mylib.utils")` loads `mylib/utils.lua` or `mylib/utils/init.lua` from the profile's scripts directory.
`dofile` and `loadfile` resolve paths there too. Hosts can add shared roots with `AdditionalScriptDirectories`: they are
searched in order after the profile's own folder, so one copy of a large library can serve every profile (azMUD puts
the user data directory's `common/` folder there). A file in the profile's own scripts directory always wins over
one with the same name in a shared folder. Paths outside these roots are refused.

`azmud.readfile(path)` returns the full text of a file found in the same roots, raising an error when it is missing
or lies outside a root. `azmud.writefile(path, contents)` writes a whole text file inside the same roots and returns
the full path it wrote. An existing file is overwritten in place (preferring the shared copy); a new file is created
in the profile's own scripts directory. `io.open` is not available in the default sandbox, so these are the supported
ways for scripts to load and save data such as generated Lua modules.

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
  * files outside the configured script directories

  `os.time`, `os.clock` and `os.date` remain. `LuaEngineOptions.AllowedUnsafeFeatures` can re-enable each one.
* **No .NET access.** Scripts cannot reach .NET types. azMUD uses KeraLua, the plain Lua C API binding from the
  NLua project, not NLua's reflection bridge.
* **Errors** name the setting, its class and the line, e.g.
  `Lua error in alias "heal" (Magic) line 2: attempt to call a nil value (global 'sned')`.
  An error inside a function from another chunk also names that chunk, e.g. `(combat.lua:12)`.

---

## 5. For host developers

```csharp
var lua = new LuaScriptEngine(new LuaEngineOptions
{
    ScriptsDirectory = profileScriptsDir,
    AdditionalScriptDirectories = [sharedScriptsDir], // optional, searched after the profile's own folder
})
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
  with `IClientHost.Schedule`: timers, `azmud.wait` and `zs.wait`. `IMapService.CurrentRoomChanged` must also be raised
  on the script thread.
* `Execute`, `Evaluate` and `Run` never throw for script errors. They report through `IClientHost.Error`.
  * `Run(code, ctx)` (`IScriptEngine.Run`) returns the chunk's first return value as a .NET value (null, bool, long,
    double, string, list, dictionary or setting). Use it for Lua-language `#FUNCTION` bodies; the arguments are
    `ctx.Args[1..]`, and `ctx.Named` holds the function's `$parameters`.
  * `Evaluate` formats the result for zScript: `true`/`false` become `1`/`0`, and tables become lists or records.
  * `CallFunction("lib.fn", args)` calls a global Lua function.
* `ScriptContext.Args[1..]` are passed to the chunk as `...`. `Args[0]` is `%0`. `Named` holds the named captures.
* The `gmcp` table is refreshed from `IClientHost.GmcpData` before each top-level execution.
* Settings created with Lua function callbacks have the script `return azmud._invoke("<setting id>", ...)`, language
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
