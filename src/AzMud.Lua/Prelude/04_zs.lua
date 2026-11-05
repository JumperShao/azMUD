-- azMUD Lua prelude, part 4: the cMUD `zs` window object and the `windows` table.
local N, I, opts = ...
local W, X = I.W, I.X
local type, error, setmetatable, tostring, tonumber = type, error, setmetatable, tostring, tonumber

local zswait = function(ms) return I.wait((tonumber(ms) or 0) / 1000, 2) end

local cmdcache, funccache, syscache = {}, {}, {}
local function cmdfn(name)
  local f = cmdcache[name]
  if f == nil then
    if name == "wait" then f = zswait
    else f = function(...) return W.cmd(name, ...) end end
    cmdcache[name] = f
  end
  return f
end
local function funcfn(name)
  local f = funccache[name]
  if f == nil then
    f = function(...) return W.func(name, ...) end
    funccache[name] = f
  end
  return f
end
local function sysfn(name)
  local f = syscache[name]
  if f == nil then
    f = function() return W.sys(name) end
    syscache[name] = f
  end
  return f
end

local function lname(k)
  if type(k) ~= "string" then error("zScript names must be strings", 3) end
  return k:lower()
end

-- zs.var.name / zs.var["name"] / zs.var["//Class/name"]: persistent zScript variables.
local var = setmetatable({}, {
  __metatable = false,
  __index = function(_, k) return W.varget(k) end,
  __newindex = function(_, k, v) return W.varset(k, v) end,
  __pairs = function(t)
    local names = W.varnames()
    local i = 0
    return function()
      i = i + 1
      local k = names[i]
      if k ~= nil then return k, W.varget(k) end
    end, t, nil
  end,
  __tostring = function() return "zs.var" end,
})
I.var = var

local cmd = setmetatable({}, { __metatable = false, __index = function(_, k) return cmdfn(lname(k)) end })
local func = setmetatable({}, { __metatable = false, __index = function(_, k) return funcfn(lname(k)) end })
local sys = setmetatable({}, { __metatable = false, __index = function(_, k) return W.sys(lname(k)) end })

-- Properties (evaluated on access)
local fields = {
  name = function() return W.windowname() end,
  windowid = function() return 1 end,
  isvalid = function() return true end,
  aborted = function() return W.aborted() end,
  numparam = function() return W.numparam() end,
  curclass = function() return W.curclass() end,
  curmodule = function() return W.curmodule() end,
  module = function() return W.module() end,
}

-- Methods and sub-tables
local statics = {
  var = var, cmd = cmd, func = func, sys = sys,
  param = function(n) return W.param(n) end,
  params = function(n) return W.params(n) end,
  execalias = function(name, ...) return W.execalias(name, ...) end,
  execfunc = function(name, ...) return W.execfunc(name, ...) end,
  wait = zswait,
}

local kinds = { "alias", "trigger", "var", "event", "func", "menu", "path", "button", "status", "class", "module",
                "macro", "key", "alarm", "gauge" }
for _, kind in ipairs(kinds) do
  fields["num" .. kind] = function() return W.count(kind) end
  statics["get" .. kind] = function(id) return W.get(kind, id) end
  statics["make" .. kind] = function(t)
    if type(t) ~= "table" then error("zs.make" .. kind .. " expects a table of properties, e.g. zs.make" .. kind .. "{...}", 2) end
    return (X(2, N.make(kind, t, false, "zscript")))
  end
end

local zs = setmetatable({}, {
  __metatable = false,
  __index = function(_, k)
    local f = fields[k]
    if f then return f() end
    local s = statics[k]
    if s ~= nil then return s end
    if type(k) ~= "string" then return nil end
    local lk = k:lower()
    f = fields[lk]
    if f then return f() end
    s = statics[lk]
    if s ~= nil then return s end
    -- Shorthand: a zScript command first, then a function, then a predefined variable.
    local r = X(2, N.resolve(lk))
    if r == "cmd" then return cmdfn(lk) end
    if r == "func" then return funcfn(lk) end
    if r == "sys" then return sysfn(lk) end
    if r == "nobridge" then
      return function()
        error("zs." .. k .. ": no zScript engine is attached; only echo, print, show, send, sendraw, var, unvar, "
          .. "alias, trigger, event, class, t+, t-, gag, sub, raiseevent, sendgmcp and wait are available", 2)
      end
    end
    return nil
  end,
  __newindex = function(_, k) error("zs." .. tostring(k) .. " cannot be assigned", 2) end,
  __tostring = function() return "zs" end,
})
_G.zs = zs
I.zs = zs

windows = setmetatable({}, {
  __metatable = false,
  __index = function(_, k)
    if k == 1 then return zs end
    if type(k) == "string" and k:lower() == tostring(zs.name):lower() then return zs end
    return nil
  end,
})
