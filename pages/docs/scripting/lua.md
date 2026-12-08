# Lua scripting

azMUD runs real **Lua 5.4** in any setting whose language is Lua: triggers, aliases, alarms, events, keys, buttons and
functions. Use it when zScript gets awkward: when you want tables, your own functions, string handling, or a trigger whose
action is a function.

Lua gives you two sets of tools, and you can mix them in one script:

- **cMUD's Lua**: the `zs` object, `print`, `echo`, `send` and friends. Scripts written for cMUD's integrated Lua run
  unchanged.
- **azMUD's own API**: the `azmud` table, plus `matches` and `gmcp`. Sending, coloured output, variables, triggers and timers that
  take a Lua function, events, GMCP, the map, line changes and JSON.

## Where Lua runs

| How | What it does |
|---|---|
| The **Language** box of a setting | Choose Lua and the whole script of that alias, trigger, event, button or function is Lua. |
| [[#LUA]] | `#LUA {code}` runs a piece of Lua from inside a zScript script. |
| The Lua command line | Ctrl+` switches the command line to Lua. A blue LUA badge shows it, and Enter runs the line (an expression prints its value). Ctrl+` again goes back to zScript. |
| `require` | Loads a `.lua` file from the profile's scripts folder, then from the shared `common/` folder in the user data directory. |

```
#LUA {a=1;print("value is",a)}
```

This shows `value is 1`.

All Lua scripts in a session share **one Lua state**. A global variable set by one script is there for the next:

```lua
-- an alias, language Lua
count = (count or 0) + 1
print("called " .. count .. " times")
```

Each call shows a higher number. Plain Lua globals are not saved when you close the session. Use a settings variable (below)
for anything that has to survive.

## Sharing Lua code between sessions

Put shared modules in `common/` in the user data directory (the folder azMUD creates at startup). Every session can load
them with `require` or `dofile`; the session's own `scripts/` folder is searched first, so it can override a shared module
with a local copy of the same name:

```lua
-- in common/combat.lua
local M = {}
function M.heal() send("heal") end
return M

-- in any session's trigger or alias
require("combat").heal()
```

`common/` uses the same layout as a session's `scripts/`: `require("foo.bar")` finds `common/foo/bar.lua` (or
`common/foo/bar/init.lua`). Only the code is shared — each session still has its own Lua state and globals, so changing
a shared module on disk does not change a module already loaded in a running session (restart the session, or clear
`package.loaded`). `#RELOADLUA` does the whole job at once: it builds a fresh Lua state, so every `require` starts from
disk again, and re-runs `onLoad` unless you write `#RELOADLUA 0`.

## Captures and arguments

A trigger's captures and an alias's arguments reach Lua three ways:

```lua
-- trigger pattern:  ^You have (\d+) gold\.$     (regex, language Lua)
local gold = tonumber(zs.param(1))      -- cMUD style
local gold2 = tonumber(matches[1])      -- azMUD style, same value
local g = ...                           -- the chunk's arguments
if gold > 1000 then send("deposit all") end
```

| cMUD | azMUD | Meaning |
|---|---|---|
| `zs.param(0)` | `matches[0]` | the whole match (a trigger), or all the arguments (an alias) |
| `zs.param(n)` | `matches[n]`, `...` | `%n` |
| `zs.param("name")` | `matches.name` | a named capture or `$name` parameter |
| `zs.params(n)` | | `%-n`: argument n and everything after it |
| `zs.numparam` | `#matches` | how many there are |

## Output and input

`print(...)`, `echo(...)` and `azmud.print(...)` show their arguments, separated by spaces, in the output window.
Tables are printed in nested form. Their output goes through trigger processing with `#SAY` timing: inside a trigger it
is queued until that line has been processed by all its triggers and displayed. `azmud.say(...)` is the direct form of
the same path. `Print(...)` / `azmud.Print(...)` format values the same way but write local output that triggers do not
see; `azmud.echo(...)` and `azmud.cecho(...)` are also local. `send(text)` sends a line to the MUD and `sendraw(text)`
sends it as it is.

```lua
azmud.send("n", "e", "open door")        -- each argument is a line, sent without alias processing
azmud.echo("Low HP!", "bold red")        -- local output with a style
azmud.echo("text", "yellow", "blue")     -- foreground, background
azmud.cecho("<red>Danger:<reset> run!")  -- colour markup; << is a literal <
azmud.show("A line as if from the MUD")  -- triggers fire on it
azmud.execute("kill orc;loot")           -- full command-line processing: aliases, #commands, speedwalks
azmud.wait(1.5)                          -- pause this script for 1.5 seconds; azMUD keeps running
```

A **style** is words separated by spaces. The attributes are `bold`, `italic`, `underline`, `blink`, `reverse`, `strike` and
`faint`. A colour is a name (`red`, `bright red`, `orange`...), `#rgb` or `#rrggbb`, an ANSI number 0 to 15 or `default`. A colour
after `on` is the background: `"bold yellow on #000080"`.

`azmud.send` skips aliases. `azmud.execute` runs them. Pick the one you mean.

## Variables

Your session's variables are in `zs.var` (cMUD) and `azmud.vars` (the same table). They are saved with the session like any
other variable.

```lua
azmud.vars.hp = 100
print(zs.var.hp + 10)                -- 110
zs.var["//WA/URL"] = "http://..."    -- class paths work
for name, value in pairs(zs.var) do print(name, value) end
```

| zScript value | In Lua |
|---|---|
| a number, or text that looks like one | a number |
| a string list (`a\|b\|c`) | an array: `{"a","b","c"}` |
| a record (`key=value\|...`) | a table |
| text | a string |

Assigning goes the other way. An array becomes a string list, a table becomes a record (nested tables are stored as JSON),
`true` and `false` become 1 and 0, and `nil` becomes empty.

More ways in: `azmud.getvar("hp")`, `azmud.setvar("gold", 50, "Money")` (with a class) and `azmud.delvar("gold")`.

## Settings with Lua functions

`azmud.trigger`, `azmud.alias`, `azmud.timer`, `azmud.key`, `azmud.button`, `azmud.func`, `azmud.menu`, `azmud.tab` and
`azmud.direction` create real settings. They show in the package editor and follow class enabling. Their action can be a Lua
**function**, a string of Lua, or `zscript = "..."`.

```lua
azmud.trigger("^(\\w+) hits you", function(who) azmud.echo(who .. " attacks!", "red") end,
             { regex = true, name = "hit", class = "Combat" })
azmud.alias("heal", function(target) azmud.send("cast heal " .. (target or "me")) end)
azmud.timer(30, function() azmud.send("save") end, { name = "autosave" })    -- every 30 seconds
azmud.timer{ interval = 5, once = true, zscript = "#ECHO five seconds" }    -- once, in 5
azmud.key("F5", function() azmud.send("flee") end)
azmud.func("double", function(x) return x * 2 end)                         -- @double(21) in zScript
```

Each takes `(primary, action, options)` or a single table. Trigger options include `regex`, `name` (a trigger with the same name
is replaced), `class`, `priority`, `enabled`, `prompt`, `input`, `stop`, `casesensitive`, `repeat`, `verbatim` and `type`.

The call returns a settings object with `:enable()`, `:disable()`, `:remove()` and `:execute()`. Triggers also have `:reset()`
and `:fire()`; alarms have `:suspend()`, `:resume()` and a `remaining` property.

```lua
azmud.enable("Combat")  azmud.disable("hit")  azmud.remove("hit")
```

`azmud.enable` and `azmud.disable` take a class or a setting name. For a class they also toggle every nested folder
and every setting inside those folders (triggers, aliases, variables, ...), writing their own switches. An item's
active state is read from its own switch alone: folders do not affect the settings inside them.

!!! warning "Function callbacks are not saved"
    A Lua function cannot be written to a file. A setting that calls one is marked **not saved** and is removed when the
    session closes. Create such settings again from a startup script, for example one run by the `onConnect` event. A
    setting whose script is a *string* is saved like any other.

### Events and timers

```lua
local h = azmud.on("onLevel", function(level, class) print(level, class) end)
azmud.raise("onLevel", 10, "mage")      -- same as #RAISEEVENT
azmud.off(h)
```

azMUD's own events (`onConnect`, `onDisconnect`, `onGMCP` and the rest, see [[#EVENT]]) work the same way.

For a short delay or a repeat that should leave no setting behind, use `azmud.after` and `azmud.every`. They are never saved:

```lua
local t = azmud.after(2, function() azmud.send("look") end)
local r = azmud.every(1, function() azmud.echo("tick") return false end)   -- return false to stop
t:cancel()
```

## Changing the line a trigger fired on

In a trigger, `azmud.line` describes the line. It is `nil` anywhere else.

```lua
-- trigger: ^(\w+) arrives from the (\w+)
azmud.line:color("bold yellow")        -- colour the matched text
azmud.line:sub("ORC")                  -- replace the matched text
azmud.line:insert("(he looks angry)", "red")   -- show another line after this one
azmud.line:gag()                       -- hide the line (also azmud.gag())
```

Other members: `azmud.line.text`, `.prompt`, `.matchstart`, `.matchlength`, `.matchtext`, `:replace(text)`, `:colorall(style)`,
`:stop()` (no further triggers on this line) and `:styles()`, which lists the coloured pieces of the line.

## GMCP

The `gmcp` table follows the data your MUD sends. A message `Char.Vitals {"hp":90}` becomes `gmcp.Char.Vitals.hp == 90`.
Package names are not case sensitive, and a message that carries only some keys keeps the rest.

```lua
azmud.sendgmcp("Core.Supports.Set", { "Char 1", "Room 1" })     -- a table is sent as JSON
azmud.ongmcp("Char", function(data, package, json) print(package) end)
print(gmcp.Char.Vitals.hp)
```

## The map

`azmud.map` reads and moves around the [map](../mapper/index.md):

```lua
local r = azmud.map.room()                -- the current room: id, name, zone, exits and more
print(r.name, #r.exits)
azmud.map.find("temple")                  -- search for rooms
azmud.map.path(1234)                      -- the path from here to room 1234
azmud.map.speedwalk(1234)                 -- the same as a speedwalk
azmud.map.walk(1234)                      -- walk there
azmud.map.onchange(function(id) print("now in", id) end)
```

The map's room types, properties and directions have functions too (`azmud.map.kinds`, `azmud.map.getprop`,
`azmud.map.directions` and others). Changing the map needs Edit map mode, as everywhere else.

## JSON and colours

```lua
azmud.json.encode({ a = {1, 2} })        -- '{"a":[1,2]}'
azmud.json.decode('{"hp": 5}')           -- a table
azmud.ansi("bold red")                   -- an ANSI escape sequence
azmud.stripansi(text)
azmud.color.parse("bold red on blue")    -- a table of colour fields
```

## Calling zScript from Lua

Lua can run anything zScript can.

| From Lua | What it does |
|---|---|
| `azmud.zscript("#ECHO hi")` | runs a zScript script |
| `azmud.execute("kill orc;loot")` | runs it as if typed on the command line, aliases included |
| `azmud.eval("@hp * 2")` | works out a zScript expression and returns the value |
| `zs.cmd.echo("hi")` | runs a `#command`. The arguments are already values: they are not parsed again. |
| `zs.func.upper("hi")` | calls a `%function` |
| `zs.sys.char` | reads a predefined variable (`%char`) |
| `zs.execalias("kk", "orc")` | runs an alias, with the arguments as `%1`... |
| `zs.execfunc("MySum", 1, 2)` | calls a user function and returns its value |
| `zs.echo("hi")` | shorthand: looks for a command, then a function, then a predefined variable |

```lua
zs.message("The time is: " .. zs.time())
print(zs.func.additem("item3", "item1|item2")[3])    -- lists come back as tables
local a = zs.alias("test", "#show hello")            -- commands that make settings return objects
a.value = "#show new script"
```

## Calling Lua from zScript

| From zScript | What it does |
|---|---|
| `#LUA {code}` | runs Lua in the shared state |
| `@name(args)` | calls a function whose language is Lua (or one made with `azmud.func`) and uses its `return` value |
| `#RAISEEVENT name args` | runs every handler, Lua or zScript |
| a variable | both languages read and write the same variables |

```
#LUA {function greet(name) azmud.echo("Hello, " .. name, "green") end}
#LUA {greet("Zugg")}
```

The first line defines a global Lua function and the second calls it, and `Hello, Zugg` shows in green. A Lua function you
define this way lives in the shared state until the session closes.

To use Lua for a whole function, make a function with Language Lua. Its arguments are `...` and `zs.param(n)`, and
`return` gives the value:

```lua
-- function "total", language Lua
local sum = 0
for i = 1, zs.numparam do sum = sum + tonumber(zs.param(i)) end
return sum
```

In zScript, `#ECHO @total(2,4,9)` shows `15`.

## The cMUD settings objects

For scripts written for cMUD, `zs.make<kind>{...}` creates or changes a setting (`makealias`, `makevar`, `maketrigger`,
`makeevent`, `makefunc`, `makebutton`, `makemenu`, `makepath`, `makestatus`, and `makekey`, `makealarm`, `makegauge` and
`makeclass` too), and `zs.get<kind>(name)` and `zs.num<kind>` look them up.

```lua
t = zs.maketrigger{"you get (\\d+) coins", "split %1", isregex=true}
v = zs.getvar("MyVariable")
print(v.class.name, v.name, v.value)
```

The objects have cMUD's properties (`name`, `class`, `value`, `enabled`, `priority`, `comment`...) and kind-specific ones (a
trigger's `isregex`, a button's `oncaption`...). azMUD adds `uid`, `kind`, `classpath` and `transient`. Every property you set
is saved.

## Limits and safety

- **Runaway scripts are stopped.** One run of a script may use up to 200 million Lua instructions, 5 seconds and 512 MB.
  Past that you see `script stopped: it exceeded the limit` and the script ends. `pcall` cannot catch it.
- **Sandbox.** `io`, `os.execute`, `os.exit`, `os.getenv`, `os.remove`, `os.rename`, the `debug` library (except
  `debug.traceback`), binary chunks and C modules are not available. Files can only be read from the profile's scripts
  folder and the shared `common/` folder. `os.time`, `os.clock` and `os.date` work.
- **No .NET access.** Scripts cannot reach anything outside this API.
- **Errors** name the setting, its class and the line: `Lua error in alias "heal" (Magic) line 2: attempt to call a nil value
  (global 'sned')`. Errors inside a file you loaded name the file too.

## Differences from Lua 5.1 and cMUD

cMUD embedded Lua 5.1. azMUD runs 5.4 and adds back the functions 5.4 removed (`loadstring`, `unpack`, `table.getn`,
`math.pow`, `string.gfind`, `setfenv` and others). What is still different:

- Integers and floats are separate types. `print(10/2)` shows `5`, but `10/2 .. ""` is `"5.0"`. Use `//` or `math.floor`
  when you need a whole number as text.
- In a `string.gsub` replacement, `%` must be followed by a digit or `%`.
- `module()` and `setfenv(0, ...)` are not available.
- COM objects, Windows Script Host languages and windows other than the session's are not supported.

See [Coming from cMUD or zMUD](migrating-scripts.md) for the rest.
