-- azMUD Lua prelude, part 3: settings objects (zScript objects), the matches table and the current line object.
local N, I, opts = ...
local W, X = I.W, I.X
local type, error, rawget, setmetatable, tostring, next = type, error, rawget, setmetatable, tostring, next

------------------------------------------------------------------------------------------------------------------
-- Settings objects. A proxy is { [HANDLE] = <int> }; properties are read/written through natives.
-- C# creates the proxies itself (I.HANDLE, I.objmeta, I.objcache) so natives can return them directly.
------------------------------------------------------------------------------------------------------------------
local HANDLE = setmetatable({}, { __tostring = function() return "handle" end })
local cache = setmetatable({}, { __mode = "v" })
local methods = {}
local meta = { __metatable = false, __name = "zsobject" }
I.HANDLE, I.objcache, I.objmeta, I.objmethods = HANDLE, cache, meta, methods

local function handleof(o, level)
  local h = type(o) == "table" and rawget(o, HANDLE)
  if not h then error("expected a settings object (call methods with ':', e.g. obj:enable())", level + 1) end
  return h
end
I.handleof = handleof

meta.__index = function(o, k)
  local m = methods[k]
  if m ~= nil then return m end
  return W.sget(rawget(o, HANDLE), k)
end
meta.__newindex = function(o, k, v) return W.sset(rawget(o, HANDLE), k, v) end
meta.__tostring = function(o) return W.sdescribe(rawget(o, HANDLE)) end

function methods.beginupdate(o) handleof(o, 2) end
function methods.endupdate(o) return W.snotify(handleof(o, 2)) end
function methods.enable(o) X(2, N.sset(handleof(o, 2), "enabled", true)) return o end
function methods.disable(o) X(2, N.sset(handleof(o, 2), "enabled", false)) return o end
function methods.remove(o)
  local id = X(2, N.sremove(handleof(o, 2)))
  if id then I.callbacks[id] = nil end
end
function methods.execute(o, ...) return W.sexecute(handleof(o, 2), ...) end
-- Multi-state triggers (IClientHost.TriggerControl)
function methods.reset(o) return W.strigger(handleof(o, 2), "reset") end
function methods.fire(o) return W.strigger(handleof(o, 2), "fire") end
function methods.setcondition(o, state, value) return W.strigger(handleof(o, 2), "setcondition", state, value) end
-- Triggers and alarms (TriggerControl / AlarmControl)
function methods.suspend(o) return W.strigger(handleof(o, 2), "suspend") end
function methods.resume(o) return W.strigger(handleof(o, 2), "resume") end

------------------------------------------------------------------------------------------------------------------
-- matches: %0..%n and named captures of the current execution (read-only view).
------------------------------------------------------------------------------------------------------------------
matches = setmetatable({}, {
  __metatable = false,
  __index = function(_, k) return W.match(k) end,
  __newindex = function() error("matches is read-only", 2) end,
  __len = function() return W.matchcount() end,
  __pairs = function(t)
    local keys = W.matchkeys()
    local i = 0
    return function()
      i = i + 1
      local k = keys[i]
      if k ~= nil then return k, W.match(k) end
    end, t, nil
  end,
  __tostring = function() return "matches" end,
})

------------------------------------------------------------------------------------------------------------------
-- azmud.line: the line being processed by the current trigger (nil outside triggers).
------------------------------------------------------------------------------------------------------------------
local linemethods = {}
I.line = setmetatable({}, {
  __metatable = false,
  __index = function(_, k)
    local m = linemethods[k]
    if m ~= nil then return m end
    return W.lineget(k)
  end,
  __newindex = function(_, k, v) return W.lineset(k, v) end,
  __tostring = function() return W.lineget("text") end,
})
local line = I.line
local function self_ok(s) return s == line end
-- Methods accept both line:gag() and line.gag().
function linemethods.gag(s, v) if not self_ok(s) then v = s end X(2, N.lineset("gagged", v ~= false)) return line end
function linemethods.stop(s) X(2, N.lineset("stop", true)) return line end
function linemethods.sub(s, text, start, length)
  if not self_ok(s) then text, start, length = s, text, start end
  X(2, N.linesub(text, start, length)) return line
end
function linemethods.replace(s, text)
  if not self_ok(s) then text = s end
  X(2, N.linesub(text, 1, -1)) return line
end
function linemethods.color(s, fg, bg, start, length)
  if not self_ok(s) then fg, bg, start, length = s, fg, bg, start end
  X(2, N.linecolor(fg, bg, start, length)) return line
end
function linemethods.colorall(s, fg, bg)
  if not self_ok(s) then fg, bg = s, fg end
  X(2, N.linecolor(fg, bg, 1, -1)) return line
end
function linemethods.insert(s, text, fg, bg)
  if not self_ok(s) then text, fg, bg = s, text, fg end
  X(2, N.lineinsert(text, fg, bg)) return line
end
function linemethods.styles(s) return W.linestyles() end
