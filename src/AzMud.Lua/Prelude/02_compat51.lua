-- azMUD Lua prelude, part 2: Lua 5.1 compatibility (cMUD embedded Lua 5.1; azMUD runs Lua 5.4).
local N, I, opts = ...
if not opts.lua51 then return end

local type, pairs, error, select = type, pairs, error, select
local dbg = I.debug

loadstring = function(s, chunkname)
  if type(s) ~= "string" then error("bad argument #1 to 'loadstring' (string expected, got " .. type(s) .. ")", 2) end
  return load(s, chunkname)
end
unpack = unpack or table.unpack

table.getn = function(t) return #t end
table.setn = function() error("'setn' is obsolete", 2) end
table.maxn = function(t)
  local m = 0
  for k in pairs(t) do
    if type(k) == "number" and k > m then m = k end
  end
  return m
end
table.foreach = function(t, f)
  for k, v in pairs(t) do
    local r = f(k, v)
    if r ~= nil then return r end
  end
end
table.foreachi = function(t, f)
  for i = 1, #t do
    local r = f(i, t[i])
    if r ~= nil then return r end
  end
end

math.pow = function(x, y) return x ^ y end
math.mod = math.fmod
math.log10 = function(x) return math.log(x, 10) end
math.atan2 = function(y, x) return math.atan(y, x) end
math.ldexp = function(m, e) return m * 2.0 ^ e end
math.frexp = function(x)
  if x == 0 or x ~= x or x == math.huge or x == -math.huge then return x, 0 end
  local e = math.floor(math.log(math.abs(x), 2)) + 1
  local m = x / 2.0 ^ e
  if math.abs(m) >= 1 then m, e = m / 2, e + 1 elseif math.abs(m) < 0.5 then m, e = m * 2, e - 1 end
  return m, e
end
math.cosh = function(x) return (math.exp(x) + math.exp(-x)) / 2 end
math.sinh = function(x) return (math.exp(x) - math.exp(-x)) / 2 end
math.tanh = function(x) local a, b = math.exp(x), math.exp(-x) return (a - b) / (a + b) end

string.gfind = string.gmatch

gcinfo = function() return collectgarbage("count") end

-- getfenv/setfenv emulated through the _ENV upvalue.
local getupvalue, upvaluejoin, getinfo = dbg.getupvalue, dbg.upvaluejoin, dbg.getinfo
local function envindex(f)
  local i = 1
  while true do
    local name = getupvalue(f, i)
    if name == "_ENV" then return i end
    if name == nil then return nil end
    i = i + 1
  end
end
local function resolve(f, level)
  if f == nil then f = 1 end
  if type(f) == "number" then
    if f < 0 then error("bad argument #1 (level must be non-negative)", level) end
    if f == 0 then return nil end
    local info = getinfo(f + 2, "f")
    if not info then error("bad argument #1 (invalid level)", level) end
    return info.func
  end
  if type(f) ~= "function" then error("bad argument #1 (number or function expected)", level) end
  return f
end
getfenv = function(f)
  local fn = resolve(f, 3)
  if fn == nil then return _G end
  local i = envindex(fn)
  if i == nil then return _G end
  local _, env = getupvalue(fn, i)
  return env
end
setfenv = function(f, t)
  if type(t) ~= "table" then error("bad argument #2 to 'setfenv' (table expected)", 2) end
  local fn = resolve(f, 3)
  if fn == nil then error("setfenv of the global environment is not supported", 2) end
  local i = envindex(fn)
  if i ~= nil then
    upvaluejoin(fn, i, function() return t end, 1)
  end
  return fn
end
