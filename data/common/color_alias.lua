--[[
    color_alias.lua - MUD 的 $TOKEN$ 颜色别名 -> ANSI 控制符

    移植自 mud.electron/util/ansi_color.js 的 parse()/strip()。

    支持：
      普通前景   $BLK$ $RED$ $GRN$ $YEL$ $BLU$ $MAG$ $CYN$ $WHT$   -> ESC[30..37m
      普通背景   $B_BLK$ ... $B_WHT$                                -> ESC[40..47m
      高亮前景   $HIK$ $HIR$ $HIG$ $HIY$ $HIB$ $HIM$ $HIC$ $HIW$   -> ESC[90..97m
      重置       $NOR$                                              -> ESC[0m
      256 前景   $C<n>$   ($C8$ / $CF4$ / $C244$)                   -> ESC[38;5;<n>m
      256 背景   $BC<n>$  ($BC8$ / $BCF4$ / $BC244$)                -> ESC[48;5;<n>m

    未识别的 token 原样保留。末尾会追加一个 RESET（与 JS 版一致）。
]]

local M = {}

local ESC = "\27["
local RESET = ESC .. "0m"

-- 16 色别名表：普通前景 + 背景（前景码 +10）+ 高亮前景 + 重置
local MAP16 = {}
local FG = { BLK = 30, RED = 31, GRN = 32, YEL = 33, BLU = 34, MAG = 35, CYN = 36, WHT = 37 }
for k, code in pairs(FG) do
    MAP16[k] = ESC .. code .. "m"
    MAP16["B_" .. k] = ESC .. (code + 10) .. "m"
end
local HI_FG = { HIK = 90, HIR = 91, HIG = 92, HIY = 93, HIB = 94, HIM = 95, HIC = 96, HIW = 97 }
for k, code in pairs(HI_FG) do
    MAP16[k] = ESC .. code .. "m"
end
MAP16.NOR = RESET

-- 256 色数值：1-3 位先按十进制，否则按十六进制；限定 0-255
local function to256(s)
    local v
    if s:match("^%d%d?%d?$") then
        v = tonumber(s, 10)
    elseif s:match("^[0-9A-Fa-f][0-9A-Fa-f]?[0-9A-Fa-f]?$") then
        v = tonumber(s, 16)
    end
    if v and v >= 0 and v <= 255 then return v end
    return nil
end

--- 把 $TOKEN$ 别名转成 ANSI 控制符；未识别的 token 原样保留。
function M.parse(text)
    if not text or text == "" then return "" end
    text = tostring(text):gsub("%$(.-)%$", function(token)
        -- 16 色固定别名
        if MAP16[token] then return MAP16[token] end
        -- 256 前景 $Cxx$（注意：BC 开头不会被这条正则匹配）
        local raw = token:match("^C([0-9A-Fa-f]+)$")
        if raw then
            local v = to256(raw)
            if v then return ESC .. "38;5;" .. v .. "m" end
        end
        -- 256 背景 $BCxx$
        raw = token:match("^BC([0-9A-Fa-f]+)$")
        if raw then
            local v = to256(raw)
            if v then return ESC .. "48;5;" .. v .. "m" end
        end
        -- 未识别：原样返回（含两侧 $）
        return "$" .. token .. "$"
    end)
    return text .. RESET
end

--- 转码后剥掉所有 ANSI 控制符，得到纯文本。
function M.strip(text)
    return (M.parse(text):gsub("\27%[[0-9;]*m", ""))
end

return M
