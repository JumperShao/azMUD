--[[
    azMUD 通用 Lua 模块

    2026.12.07
]]
require("misc_function")
require("dump")
require("ls_adapt.basic")

-- LordStar 迁移过来的公共工具
-- 顺序有依赖：misc.lua 末尾的 fullstr = fullstr_utf8 需要先加载 utf8_util
dkjson = require('util.dkjson')  -- json处理
require("util.utf8_util")
require("util.pinyin")
require("util.misc")
require("util.xterm256")

require("pkuxkx.pkuxkx_main") 

Printf("$HIY$Basic LUA module loaded.$NOR$")


