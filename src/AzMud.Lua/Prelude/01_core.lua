-- azMUD Lua prelude, part 1: native wrapping, execution limits, sandbox, print/echo/send.
-- Each prelude chunk receives (N, I, opts):
--   N    raw natives implemented in C#. They never raise errors; they return (true, results...) or (false, message).
--   I    private table shared between prelude chunks and the C# engine (never reachable from user scripts).
--   opts engine options.
local N, I, opts = ...

local type, select, error, rawget, rawset, setmetatable, getmetatable, pairs, ipairs, tostring, next =
      type, select, error, rawget, rawset, setmetatable, getmetatable, pairs, ipairs, tostring, next
local tconcat, tpack, tunpack, tsort = table.concat, table.pack, table.unpack, table.sort
local sformat, mtype, mfloor = string.format, math.type, math.floor

-- Raise a native's failure at the caller. Used as `return check(native(...))`: because that is a tail call,
-- level 2 is the Lua code that called the wrapper, so error messages carry the user's script line.
local function check(ok, ...)
  if ok then return ... end
  error((...), 2)
end

-- X(level, native(...)): like error(msg, level) called from the function that calls X.
local function X(level, ok, ...)
  if ok then return ... end
  error((...), level + 1)
end

local function wrap(f)
  return function(...) return check(f(...)) end
end

-- W.name is the wrapped (error-raising) version of native N.name.
local W = setmetatable({}, { __index = function(t, k)
  local f = N[k]
  if f == nil then error("azMUD internal error: unknown native '" .. tostring(k) .. "'", 2) end
  local w = wrap(f)
  rawset(t, k, w)
  return w
end })
I.W, I.X, I.wrap = W, X, wrap

------------------------------------------------------------------------------------------------------------------
-- Execution limits. The hook is a Lua function installed with debug.sethook, so the error it raises unwinds only
-- through native Lua frames (never through .NET frames).
------------------------------------------------------------------------------------------------------------------
local dbg = debug
I.debug = dbg
local sethook = dbg.sethook
local over = N.over
local budget_hook
budget_hook = function()
  local _, msg = over()
  if msg then
    -- From now on check every instruction, so a loop that swallows the error with pcall cannot stay in phase
    -- with the check interval: the error is raised again as soon as control is back in unprotected code.
    sethook(budget_hook, "", 1)
    error(msg, 2)
  end
end

local cocreate, coresume, corunning, coyield, coisyieldable =
      coroutine.create, coroutine.resume, coroutine.running, coroutine.yield, coroutine.isyieldable
local interval = opts.checkInterval

local function newco(fn)
  local co = cocreate(fn)
  if interval > 0 then sethook(co, budget_hook, "", interval) end
  return co
end

-- Every script execution runs in its own coroutine so it can be suspended by azmud.wait / zs.wait (#WAIT).
local exec_threads = setmetatable({}, { __mode = "k" })
function I.spawn(fn)
  local co = newco(fn)
  exec_threads[co] = true
  return co
end

-- User coroutines get the limit hook too.
coroutine.create = function(fn)
  if type(fn) ~= "function" then error("bad argument #1 to 'create' (function expected)", 2) end
  return newco(fn)
end
coroutine.wrap = function(fn)
  if type(fn) ~= "function" then error("bad argument #1 to 'wrap' (function expected)", 2) end
  local co = newco(fn)
  return function(...)
    local r = tpack(coresume(co, ...))
    if r[1] then return tunpack(r, 2, r.n) end
    error(r[2], 0)
  end
end

local WAIT = setmetatable({}, { __tostring = function() return "wait" end, __metatable = false })
I.WAIT = WAIT

-- Suspends the current script execution for `seconds`. `level` is the error level for misuse.
function I.wait(seconds, level)
  if type(seconds) ~= "number" or seconds ~= seconds or seconds < 0 then
    error("wait: expected a non-negative number of seconds", level)
  end
  local co, ismain = corunning()
  if ismain or not exec_threads[co] then
    error("wait can only be used in a script body, not inside a coroutine", level)
  end
  if not coisyieldable() then
    error("wait cannot be used here (inside a metamethod, iterator or callback called from native code)", level)
  end
  return coyield(WAIT, seconds)
end

------------------------------------------------------------------------------------------------------------------
-- Sandbox
------------------------------------------------------------------------------------------------------------------
local allow = opts.allow
if not allow.io then
  io = nil
  package.loaded.io = nil
end
if not allow.osprocess then
  os.execute, os.exit, os.getenv, os.setlocale = nil, nil, nil, nil
end
if not allow.osfiles then
  os.remove, os.rename, os.tmpname = nil, nil, nil
end
if not allow.debug then
  local safe = { traceback = dbg.traceback }
  debug = safe
  package.loaded.debug = safe
end

local rawload = load
I.rawload = rawload
if not allow.bytecode then
  load = function(chunk, name, mode, ...)
    if select("#", ...) > 0 then return rawload(chunk, name, "t", (...)) end
    return rawload(chunk, name, "t")
  end
end
local sandload = load

local readfile = N.readfile
loadfile = function(path, mode, ...)
  local ok, src, cname = readfile(path)
  if not ok then return nil, src end
  if select("#", ...) > 0 then return sandload(src, cname, "t", (...)) end
  return sandload(src, cname, "t")
end
dofile = function(path)
  local f, err = loadfile(path)
  if not f then error(err, 2) end
  return f()
end

local preload_searcher = package.searchers[1]
local findmodule = N.findmodule
local function scripts_searcher(name)
  local ok, src, cname = findmodule(name)
  if not ok then error(src, 3) end
  if src == nil then return "\n\t" .. cname end
  local f, err = rawload(src, cname, "t")
  if not f then
    error(sformat("error loading module '%s' from file '%s':\n\t%s", name, cname, err), 3)
  end
  return f, cname
end
if allow.nativemodules then
  package.searchers = { preload_searcher, scripts_searcher, package.searchers[3], package.searchers[4] }
else
  package.searchers = { preload_searcher, scripts_searcher }
  package.loadlib = nil
  package.cpath = ""
end
package.path = ""

------------------------------------------------------------------------------------------------------------------
-- Value formatting (Lua 5.1 style numbers, nested tables) and print/echo/send.
------------------------------------------------------------------------------------------------------------------
local function numstr(v)
  if mtype(v) == "float" and v == mfloor(v) and v > -1e15 and v < 1e15 then return sformat("%d", v) end
  return tostring(v)
end
I.numstr = numstr

local plainmeta = {}   -- metatables that should still be dumped as plain tables (json.array/json.object markers)
I.plainmeta = plainmeta

local function keystr(k)
  if type(k) == "string" then
    if k:match("^[%a_][%w_]*$") then return k end
    return "[" .. sformat("%q", k) .. "]"
  end
  if type(k) == "number" then return "[" .. numstr(k) .. "]" end
  return "[" .. tostring(k) .. "]"
end

local function keyorder(a, b)
  local ta, tb = type(a), type(b)
  if ta ~= tb then return ta < tb end
  if ta == "number" or ta == "string" then return a < b end
  return tostring(a) < tostring(b)
end

local dump
local function dumpval(v, depth, seen)
  if type(v) == "string" then return sformat("%q", v) end
  return dump(v, depth, seen)
end

dump = function(v, depth, seen)
  local t = type(v)
  if t == "number" then return numstr(v) end
  if t ~= "table" then return tostring(v) end
  local mt = getmetatable(v)
  if mt ~= nil and not plainmeta[mt] then return tostring(v) end
  if seen[v] or depth > 10 then return "{...}" end
  seen[v] = true
  local parts, n = {}, #v
  for i = 1, n do parts[i] = dumpval(v[i], depth + 1, seen) end
  local keys = {}
  for k in next, v do
    if not (mtype(k) == "integer" and k >= 1 and k <= n) then keys[#keys + 1] = k end
  end
  tsort(keys, keyorder)
  for _, k in ipairs(keys) do parts[#parts + 1] = keystr(k) .. " = " .. dumpval(v[k], depth + 1, seen) end
  seen[v] = nil
  return "{" .. tconcat(parts, ", ") .. "}"
end

-- tostr: how print/echo/send display any value.
local function tostr(v)
  if type(v) == "string" then return v end
  return dump(v, 0, {})
end
I.tostr, I.dump = tostr, function(v) return dump(v, 0, {}) end

local function joinargs(...)
  local n = select("#", ...)
  if n == 1 then return tostr((...)) end
  local parts = {}
  for i = 1, n do parts[i] = tostr((select(i, ...))) end
  return tconcat(parts, " ")
end
I.joinargs = joinargs

-- cMUD: print/echo are redirected to #ECHO, so triggers see the output (nested tables are printed).
-- They use #SAY timing: inside a trigger the line is queued until that line is fully processed and shown.
-- Print is azMUD's local counterpart: same formatting, but triggers do not fire on it.
-- send → #SEND; sendraw → #SENDRAW.
print = function(...) return W.say(joinargs(...)) end
echo = print
Print = function(...) return W.echo(joinargs(...)) end
send = function(...) return W.sendline(joinargs(...)) end
sendraw = function(...) return W.sendraw(joinargs(...)) end
