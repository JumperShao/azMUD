--[[
  dump(value, opts) —— 显示任意 Lua 5.4 变量的内容

  opts 可选字段：
    indent    = 2      每层缩进的空格数
    depth     = 10     最大展开层数
    metatable = false  是否显示元表

  直接调用 dump(x) 会打印结果，并返回同一个字符串。
]]

function dump(value, opts)
    opts = opts or {}
    local step      = opts.indent or 2
    local max_depth = opts.depth or 10
    local show_mt   = opts.metatable == true
    local seen      = {}

    local function meta_of(v)
        if debug and debug.getmetatable then
            return debug.getmetatable(v)
        end
        return getmetatable(v)
    end

    -- 表 key 的显示：合法标识符直接写，否则写 [key]
    local function key_text(k)
        if type(k) == "string" and k:match("^[%a_][%w_]*$") then
            return k
        end
        return "[" .. tostring(k) .. "]"
    end

    -- 非 table 类型按类型分别处理
    local function scalar(v)
        local t = type(v)

        if t == "nil" then
            return "nil"
        elseif t == "boolean" then
            return v and "true" or "false"
        elseif t == "number" then
            if v ~= v then return "nan" end
            if v == math.huge then return "inf" end
            if v == -math.huge then return "-inf" end
            local s = tostring(v)
            if math.type(v) == "float" and not s:find("[%.eE]") then
                s = s .. ".0"
            end
            return s
        elseif t == "string" then
            return string.format("%q", v)
        elseif t == "function" then
            if debug and debug.getinfo then
                local info = debug.getinfo(v, "S")
                if info and info.what == "C" then
                    return "function: C"
                end
                if info and info.short_src then
                    return string.format("function @%s:%d",
                        info.short_src, info.linedefined or -1)
                end
            end
            return tostring(v)
        elseif t == "userdata" then
            local mt = meta_of(v)
            local name = mt and mt.__name
            if type(name) == "string" then
                return string.format("%s: %s", name, tostring(v))
            end
            return tostring(v)
        end

        return tostring(v)  -- thread 等其他类型
    end

    local function walk(v, depth, indent)
        local t = type(v)
        if t ~= "table" then
            return scalar(v)
        end
        if seen[v] then
            return "<循环引用>"
        end
        if depth >= max_depth then
            return "<层数过深>"
        end
        seen[v] = true

        local keys = {}
        for k in pairs(v) do
            keys[#keys + 1] = k
        end
        table.sort(keys, function(a, b)
            local ta, tb = type(a), type(b)
            if ta == "number" and tb == "number" then return a < b end
            if ta == "string" and tb == "string" then return a < b end
            return tostring(a) < tostring(b)
        end)

        if #keys == 0 then
            seen[v] = nil
            return "{}"
        end

        -- 纯数组 {1..n} 显示为列表，否则显示为 key = value
        local is_array = true
        for i = 1, #keys do
            if type(keys[i]) ~= "number" or keys[i] ~= i then
                is_array = false
                break
            end
        end

        local pad  = string.rep(" ", indent)
        local pad2 = string.rep(" ", indent + step)
        local parts = {}

        for i = 1, #keys do
            local k = keys[i]
            local val = v[k]
            local text
            if type(val) == "table" and seen[val] then
                text = "<循环引用>"
            else
                text = walk(val, depth + 1, indent + step)
            end

            if is_array then
                parts[#parts + 1] = pad2 .. text
            else
                parts[#parts + 1] = pad2 .. key_text(k) .. " = " .. text
            end
        end

        if show_mt then
            local mt = meta_of(v)
            if mt then
                parts[#parts + 1] = pad2 .. "<metatable> = "
                    .. walk(mt, depth + 1, indent + step)
            end
        end

        seen[v] = nil
        return "{\n" .. table.concat(parts, ",\n") .. "\n" .. pad .. "}"
    end

    local result = walk(value, 0, 0)
    --Print(result)
    return result
end

--[[
如果是带点号的路径（如 "a.b" 或 "a.b.c"），不能直接用 _G["a.b"] 取值（那会把 "a.b" 当成单个键名），
而是要从 _G 开始逐层拆解路径往下索引。
同时也要支持a[100]、a["foo"]、a['foo']、a[foo]等形式的索引。
]]

local function parse_path(path)
    if type(path) ~= "string" or path == "" then
        return nil
    end

    local tokens = {}
    local i = 1
    local len = #path

    while i <= len do
        local ch = path:sub(i, i)

        if ch == "." then
            i = i + 1
        elseif ch == "[" then
            local close_pos = path:find("]", i + 1, true)
            if not close_pos then
                return nil -- 缺少闭合的 ']'
            end

            local inner = path:sub(i + 1, close_pos - 1):match("^%s*(.-)%s*$")
            if inner == "" then
                return nil
            end

            -- 去掉引号包裹的字符串键，例如 ['foo'] 或 ["foo"]
            local unquoted = inner:match("^'(.*)'$") or inner:match('^"(.*)"$')
            if unquoted then
                tokens[#tokens + 1] = unquoted
            elseif tonumber(inner) then
                -- 数字索引转为 number，匹配 Lua 表的数字键（如 a[100]）
                tokens[#tokens + 1] = tonumber(inner)
            else
                -- 未加引号的标识符键，例如 [foo]
                tokens[#tokens + 1] = inner
            end

            i = close_pos + 1
        else
            local next_dot = path:find(".", i, true)
            local next_br = path:find("[", i, true)
            local stop = len + 1

            if next_dot and next_dot < stop then stop = next_dot end
            if next_br and next_br < stop then stop = next_br end

            local seg = path:sub(i, stop - 1):match("^%s*(.-)%s*$")
            if seg == "" then
                return nil
            end

            tokens[#tokens + 1] = seg
            i = stop
        end
    end

    return tokens
end

function get_global_expr(expr, root)
    local tokens = parse_path(expr)
    if not tokens then
        return nil
    end

    local cur = root or _G
    for _, key in ipairs(tokens) do
        if type(cur) ~= "table" and type(cur) ~= "userdata" then
            return nil
        end
        cur = cur[key]
        if cur == nil then
            return nil
        end
    end

    return cur
end



-- 用法示例：
-- local t = { name = "Lua", 10, 20, nested = { a = 1, list = { true, false } }, f = print }
-- t.self = t
-- dump(t)
-- dump(nil)
-- dump(3.0)
-- dump("hello\nworld", { indent = 2, depth = 5, metatable = false })

-- 实际在alias中, 这样使用:
-- Printf("%s = %s", matches[0], dump(get_global_expr(matches[0])))