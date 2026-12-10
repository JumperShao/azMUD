-- azMUD Lua prelude, part 5: the native `azmud` API and the `gmcp` table.
local N, I, opts = ...
local W, X, tostr = I.W, I.X, I.tostr
local type, error, setmetatable, getmetatable, pairs, tostring, tonumber, select =
      type, error, setmetatable, getmetatable, pairs, tostring, tonumber, select
local tpack, tunpack = table.pack, table.unpack

local azmud = {}
local callbacks = {}
I.callbacks = callbacks

local dynamic = {
  line = function() if W.hasline() then return I.line end return nil end,
  source = function() return W.source() end,
}
setmetatable(azmud, {
  __metatable = false,
  __index = function(_, k)
    local d = dynamic[k]
    if d then return d() end
    return nil
  end,
  __tostring = function() return "azmud" end,
})
_G.azmud = azmud
azmud.version = opts.version

-- Body of settings created with a Lua function: `return azmud._invoke("<setting id>", ...)`.
function azmud._invoke(id, ...)
  local f = callbacks[id]
  if f == nil then
    error("the Lua function behind this setting no longer exists (settings created with Lua functions are removed "
      .. "when the session closes; create them again from your startup script)", 2)
  end
  return f(...)
end

------------------------------------------------------------------------------------------------------------------
-- Output and input
------------------------------------------------------------------------------------------------------------------
function azmud.echo(text, fg, bg) return W.echo(tostr(text), fg, bg) end
function azmud.cecho(markup) return W.cecho(tostr(markup)) end
function azmud.say(text) return W.say(tostr(text)) end
function azmud.send(...)
  local n = select("#", ...)
  for i = 1, n do X(2, N.sendline(tostr((select(i, ...))))) end
end
function azmud.sendraw(text) return W.sendraw(tostr(text)) end
function azmud.show(text) return W.show(tostr(text)) end
function azmud.mxp(text) return W.mxp(tostr(text)) end
function azmud.execute(text) return W.execute(tostr(text)) end
function azmud.zscript(code) return W.zscript(tostr(code)) end

-- UTF-8/Unicode <-> GBK byte strings. u2g returns a byte string (use #s / string.byte to inspect the GBK bytes);
-- g2u decodes such a byte string back to a normal UTF-8 Lua string. Global aliases are provided too.
azmud.u2g = W.u2g
azmud.g2u = W.g2u
u2g = W.u2g
g2u = W.g2u

-- Reads a text file inside a configured script directory (shared or profile).
-- Paths are relative to those roots. Raises an error if the file is missing or outside a root.
function azmud.readfile(path) return W.readfile(tostr(path)) end
-- Writes a text file inside a configured script directory (shared or profile), in one pass.
-- Paths are relative to those roots; the function returns the full path actually written.
function azmud.writefile(path, contents) return W.writefile(tostr(path), tostr(contents)) end
azmud.eval = W.eval
azmud.print = print
azmud.Print = Print
azmud.status = W.status
azmud.sound = W.sound
function azmud.beep() return W.sound(nil) end
azmud.clear = W.clear
azmud.connect = W.connect
azmud.disconnect = W.disconnect
azmud.isconnected = W.isconnected
azmud.profile = W.profile
azmud.time = W.time
function azmud.wait(seconds) return I.wait(tonumber(seconds) or seconds, 2) end
azmud.aborted = W.aborted

-- Current-line shortcuts (triggers)
function azmud.gag() return W.lineset("gagged", true) end
function azmud.sub(text, start, length) return W.linesub(text, start, length) end

------------------------------------------------------------------------------------------------------------------
-- Variables
------------------------------------------------------------------------------------------------------------------
azmud.vars = I.var
azmud.getvar = W.varget
function azmud.setvar(name, value, class) return W.varset(name, value, class) end
azmud.delvar = W.vardelete

------------------------------------------------------------------------------------------------------------------
-- Settings: triggers, aliases, timers (alarms), events, classes
------------------------------------------------------------------------------------------------------------------
local primary = { trigger = "pattern", alias = "name", timer = "interval", alarm = "interval", event = "event",
                  key = "key", macro = "key", button = "caption", var = "name", path = "name", class = "name",
                  func = "name", menu = "caption", tab = "name", dir = "name" }

local function makesetting(kind, a, b, c)
  local spec
  if type(a) == "table" and getmetatable(a) == nil then
    spec = {}
    for k, v in pairs(a) do spec[k] = v end
  else
    spec = {}
    if type(c) == "table" then for k, v in pairs(c) do spec[k] = v end end
    spec[primary[kind] or "name"] = a
    if b ~= nil then spec.action = b end
  end
  local action = spec.action
  if action == nil then action = spec.fn end
  spec.action, spec.fn = nil, nil
  local fn
  if type(action) == "function" then fn = action
  elseif action ~= nil then spec.script = action end
  local obj, id = X(2, N.make(kind, spec, fn ~= nil, "lua"))
  if fn then callbacks[id] = fn end
  return obj
end
I.makesetting = makesetting

function azmud.trigger(a, b, c) return makesetting("trigger", a, b, c) end
function azmud.alias(a, b, c) return makesetting("alias", a, b, c) end
function azmud.timer(a, b, c) return makesetting("alarm", a, b, c) end
function azmud.key(a, b, c) return makesetting("macro", a, b, c) end
function azmud.button(a, b, c) return makesetting("button", a, b, c) end
function azmud.func(a, b, c) return makesetting("func", a, b, c) end
function azmud.menu(a, b, c) return makesetting("menu", a, b, c) end
function azmud.tab(a, b, c) return makesetting("tab", a, b, c) end
function azmud.direction(a, b, c) return makesetting("dir", a, b, c) end
function azmud.on(event, fn, c) return makesetting("event", event, fn, c) end
function azmud.off(handle)
  if type(handle) == "table" and handle.remove then return handle:remove() end
  error("azmud.off expects the handle returned by azmud.on", 2)
end
function azmud.raise(name, ...) return W.raise(name, ...) end
azmud.get = W.find
function azmud.remove(target, kind)
  local obj = target
  if type(target) ~= "table" then obj = X(2, N.find(target, kind)) end
  if obj == nil then return false end
  obj:remove()
  return true
end
function azmud.enable(target, kind) return W.setenabled(target, true, kind) end
function azmud.disable(target, kind) return W.setenabled(target, false, kind) end
azmud.isenabled = W.isenabled
azmud.class = W.classobj
azmud.resettriggers = W.resettriggers

------------------------------------------------------------------------------------------------------------------
-- Timers (transient, not settings): azmud.after / azmud.every
------------------------------------------------------------------------------------------------------------------
local timers = {}
local timermethods = {}
local timermeta = { __index = timermethods, __metatable = false,
                    __tostring = function(t) return "timer " .. tostring(t.id) end }
function timermethods.cancel(t)
  if type(t) ~= "table" or t.id == nil then error("use timer:cancel()", 2) end
  X(2, N.cancel(t.id))
  timers[t.id] = nil
end
function timermethods.active(t) return timers[t.id] ~= nil end

local function checkfn(fn, name)
  if type(fn) ~= "function" then error(name .. ": expected a function as argument #2", 3) end
end
function azmud.after(seconds, fn, ...)
  checkfn(fn, "azmud.after")
  local args = tpack(...)
  local id = X(2, N.schedule(seconds, false))
  timers[id] = function() return fn(tunpack(args, 1, args.n)) end
  return setmetatable({ id = id }, timermeta)
end
function azmud.every(seconds, fn)
  checkfn(fn, "azmud.every")
  local id = X(2, N.schedule(seconds, true))
  timers[id] = fn
  return setmetatable({ id = id }, timermeta)
end
function azmud.cancel(t) return timermethods.cancel(t) end

-- Called by the engine (in a fresh execution) when a timer is due.
function I.firetimer(id, once)
  local f = timers[id]
  if once then timers[id] = nil end
  if f then
    local r = f()
    if r == false and not once then
      N.cancel(id)
      timers[id] = nil
    end
  end
end

------------------------------------------------------------------------------------------------------------------
-- JSON
------------------------------------------------------------------------------------------------------------------
local arraymt = { __jsontype = "array" }
local objectmt = { __jsontype = "object" }
I.plainmeta[arraymt], I.plainmeta[objectmt] = true, true
local jsonnull = setmetatable({}, { __tostring = function() return "null" end, __metatable = false })
I.jsonarray, I.jsonobject, I.jsonnull = arraymt, objectmt, jsonnull
azmud.json = {
  encode = W.jsonencode,
  decode = W.jsondecode,
  null = jsonnull,
  array = function(t) return setmetatable(t or {}, arraymt) end,
  object = function(t) return setmetatable(t or {}, objectmt) end,
}

------------------------------------------------------------------------------------------------------------------
-- Colours
------------------------------------------------------------------------------------------------------------------
azmud.ansi = W.ansi
azmud.stripansi = W.stripansi
azmud.color = {
  parse = W.colorparse,
  ansi = W.ansi,
  names = W.colornames,
  rgb = function(r, g, b) return string.format("#%02x%02x%02x", r, g, b) end,
  frombgr = W.frombgr,
  tobgr = W.tobgr,
}

------------------------------------------------------------------------------------------------------------------
-- GMCP: the `gmcp` table is refreshed from the host before every script execution.
------------------------------------------------------------------------------------------------------------------
-- Package names are case-insensitive (Aardwolf sends char.vitals, IRE Char.Vitals): the package tables find a key
-- written in any case; the table keeps the casing the server first used.
local gmcpmeta = {
  __index = function(t, k)
    if type(k) ~= "string" then return nil end
    local lk = k:lower()
    for key, v in next, t do
      if type(key) == "string" and key:lower() == lk then return v end
    end
    return nil
  end,
}
I.plainmeta[gmcpmeta] = true
I.gmcpmeta = gmcpmeta
local gmcproot = setmetatable({}, gmcpmeta)
gmcp = gmcproot
I.gmcp = gmcproot

local function gmcpnode(package)
  local t = gmcproot
  for seg in tostring(package):gmatch("[^%.]+") do
    if type(t) ~= "table" then return nil end
    t = t[seg]
  end
  return t
end

function azmud.sendgmcp(package, data) return W.sendgmcp(package, data) end
function azmud.ongmcp(package, fn)
  if type(package) ~= "string" then error("azmud.ongmcp: expected a package name", 2) end
  checkfn(fn, "azmud.ongmcp")
  local lp = package:lower()
  return makesetting("event", { event = "onGMCP", comment = "azmud.ongmcp " .. package,
    action = function(pkg, json)
      local l = tostring(pkg):lower()
      if l == lp or l:sub(1, #lp + 1) == lp .. "." then return fn(gmcpnode(pkg), pkg, json) end
    end })
end
azmud.gmcp = {
  send = azmud.sendgmcp, on = azmud.ongmcp, get = gmcpnode,
  -- The packages the server was told about (Core.Supports), and changing them on this connection.
  supports = function() return W.gmcpsupports() end,
  add = function(...) return W.gmcpsupport("add", ...) end,
  remove = function(...) return W.gmcpsupport("remove", ...) end,
}

------------------------------------------------------------------------------------------------------------------
-- Map (IMapService)
------------------------------------------------------------------------------------------------------------------
local roomlisteners = {}
local nextlistener = 0
local map = {
  available = W.mapavailable,
  current = W.mapcurrent,
  room = W.maproom,
  find = W.mapfind,
  path = W.mappath,
  speedwalk = W.mapspeedwalk,
  walk = W.mapwalk,
  setroom = W.mapsetroom,
  getprop = W.mapgetprop,
  setprop = W.mapsetprop,
  kinds = W.mapkinds,
  setkind = W.mapsetkind,
  removekind = W.mapremovekind,
  kindprop = W.mapkindprop,
  pathrooms = W.mappathrooms,
  move = W.mapmove,
  cancelmove = W.mapcancelmove,
  confirmmove = W.mapconfirmmove,
  directions = W.mapdirections,
}
function map.onchange(fn)
  checkfn(fn, "azmud.map.onchange")
  X(2, N.maplisten())
  nextlistener = nextlistener + 1
  local id = nextlistener
  roomlisteners[id] = fn
  return { cancel = function() roomlisteners[id] = nil end }
end
function I.fireroom(id)
  for _, fn in pairs(roomlisteners) do fn(id) end
end
azmud.map = map
