-- UTF-8 字符串处理工具（兼容 Lua 5.1，无外部库）


-- 将 UTF-8 字符串拆成字符数组
function utf8_to_chars(str)
    local chars = {}
    local i = 1
    while i <= #str do
        local c = str:byte(i)
        local len = 1
        if c >= 0xF0 then len = 4
        elseif c >= 0xE0 then len = 3
        elseif c >= 0xC0 then len = 2
        end
        table.insert(chars, str:sub(i, i + len - 1))
        i = i + len
    end
    return chars
end

-- UTF-8 安全的子串提取
function utf8_sub(str, i, j)
    local chars = utf8_to_chars(str)
    local len = #chars

    i = i or 1
    j = j or len

    if i < 0 then i = len + i + 1 end
    if j < 0 then j = len + j + 1 end

    if i < 1 then i = 1 end
    if j > len then j = len end
    if i > j then return "" end

    local result = {}
    for k = i, j do
        table.insert(result, chars[k])
    end
    return table.concat(result)
end

-- UTF-8 安全的字符串查找（返回字符索引）
function utf8_find(str, pattern, init)
    init = init or 1
    local chars = utf8_to_chars(str)
    local pat_chars = utf8_to_chars(pattern)
    local len = #chars
    local pat_len = #pat_chars

    for i = init, len - pat_len + 1 do
        local match = true
        for j = 1, pat_len do
            if chars[i + j - 1] ~= pat_chars[j] then
                match = false
                break
            end
        end
        if match then
            return i, i + pat_len - 1
        end
    end

    return nil
end

-- UTF-8 安全的替换（纯文本）
function utf8_gsub(str, pattern, repl, n)
    local chars = utf8_to_chars(str)
    local pat_chars = utf8_to_chars(pattern)
    local pat_len = #pat_chars

    local result = {}
    local i = 1
    local count = 0

    while i <= #chars do
        local matched = true
        for j = 1, pat_len do
            if chars[i + j - 1] ~= pat_chars[j] then
                matched = false
                break
            end
        end

        if matched and (not n or count < n) then
            -- 从原始字符中提取实际匹配的字符串
            local match_chars = {}
            for j = 0, pat_len - 1 do
                table.insert(match_chars, chars[i + j])
            end
            local match_str = table.concat(match_chars)

            --printf("[debug] match_str: %s", match_str)

            local replacement
            if type(repl) == "function" then
                replacement = repl(match_str) or match_str
            elseif type(repl) == "table" then
                replacement = repl[match_str] or match_str
            else
                replacement = repl
            end

            table.insert(result, replacement)
            i = i + pat_len
            count = count + 1
        else
            table.insert(result, chars[i])
            i = i + 1
        end
    end

    return table.concat(result), count
end

-- UTF-8 安全的字符串长度（返回字符数）
function utf8_len(str)
    local length = 0
    local i = 1
    while i <= #str do
        local c = str:byte(i)
        local len = 1
        if c >= 0xF0 then len = 4
        elseif c >= 0xE0 then len = 3
        elseif c >= 0xC0 then len = 2
        end
        length = length + 1
        i = i + len
    end
    return length
end

-- 判断 UTF-8 字符的宽度（中文、表情符等为 2，其它为 1）
function utf8_char_width(char)
    local b = char:byte(1)
    -- 简单粗略判断：多字节字符通常是宽字符（中文、日文、Emoji）
    if b >= 0xC0 then
        return 2
    else
        return 1
    end
end

-- 获取字符串的“显示宽度”
function getUtf8DisplayWidth(str)
    local width = 0
    for _, ch in ipairs(utf8_to_chars(str)) do
        width = width + utf8_char_width(ch)
    end
    return width
end

-- 补齐字符串到目标宽度
function fullstr_utf8(str, length, padChar, padRight)
    str = tostring(str)
    length = tonumber(length)
    padChar = padChar or " "

    local strWidth = getUtf8DisplayWidth(str)
    if strWidth >= length then
        return str
    end

    local padCount = length - strWidth
    local padStr = string.rep(padChar, padCount)

    if padRight and padRight ~= 0 then
        return str .. padStr
    else
        return padStr .. str
    end
end


-- 遍历字符串的每个 UTF-8 字符；
-- 判断它是否是“宽字符”（CJK 文字、全角符号等）；
-- 按宽度计算当前总宽度；
-- 决定需要补多少空格。

-- Lua 5.1 版：判断 UTF-8 字符是否为宽字符（CJK 或全角）
local function is_wide(ch)
    local b1, b2, b3, b4 = string.byte(ch, 1, 4)
    local code = 0

    if not b1 then
        return false
    elseif not b2 then
        code = b1
    elseif not b3 then
        code = (b1 - 0xC0) * 0x40 + (b2 - 0x80)
    elseif not b4 then
        code = (b1 - 0xE0) * 0x1000 + (b2 - 0x80) * 0x40 + (b3 - 0x80)
    else
        code = (b1 - 0xF0) * 0x40000 + (b2 - 0x80) * 0x1000 + (b3 - 0x80) * 0x40 + (b4 - 0x80)
    end

    -- 中文、日文、韩文、全角符号等宽度为 2
    return (code >= 0x2E80 and code <= 0x9FFF)
        or (code >= 0xFF00 and code <= 0xFFEF)
end

-- 计算字符串的 GBK 可视宽度
local function gbk_width(str)
    local width = 0
    for uchar in string.gmatch(str, "[%z\1-\127\194-\244][\128-\191]*") do
        width = width + (is_wide(uchar) and 2 or 1)
    end
    return width
end

-- 右对齐
local function gbk_rpad(str, width)
    local w = gbk_width(str)
    local pad = width - w
    if pad > 0 then
        return string.rep(" ", pad) .. str
    else
        return str
    end
end

-- 左对齐
local function gbk_lpad(str, width)
    local w = gbk_width(str)
    local pad = width - w
    if pad > 0 then
        return str .. string.rep(" ", pad)
    else
        return str
    end
end

-- 模拟 %Ns
-- 这个用 gbk_format("%20s", 中文字符), 可以让utf8字符串模仿在gbk模式下的, 汉字按2个字节的精确输出对齐

function gbk_format(fmt, str)

    local width = fmt:match("%%%-?(%d+)s")
    width = tonumber(width)
    if width == nil then 
        return string.format(fmt, str)
    else 
        if fmt:find("%-") then
            return gbk_lpad(str, width)
        else
            return gbk_rpad(str, width)
        end    
    end

end



function gbk_find(str, pattern)
    -- 预处理字符串，标记每个GBK字符的起始位置
    local starts = {}
    local i = 1
    while i <= #str do
        starts[i] = true
        local b1 = str:byte(i)
        if b1 >= 0x81 and b1 <= 0xFE then
            if i + 1 <= #str and str:byte(i+1) >= 0x40 and str:byte(i+1) <= 0xFE then
                i = i + 2
            else
                i = i + 1
            end
        else
            i = i + 1
        end
    end

    -- 分解pattern为GBK字符数组
    local patChars = {}
    local j = 1
    while j <= #pattern do
        local b = pattern:byte(j)
        if b >= 0x81 and b <= 0xFE and j + 1 <= #pattern then
            table.insert(patChars, pattern:sub(j, j+1))
            j = j + 2
        else
            table.insert(patChars, pattern:sub(j, j))
            j = j + 1
        end
    end

    -- 在str中逐字符匹配
    for startPos = 1, #str do
        if starts[startPos] then
            local currentPos = startPos
            local matched = true
            for _, pc in ipairs(patChars) do
                local endPos = currentPos + #pc - 1
                if endPos > #str or str:sub(currentPos, endPos) ~= pc then
                    matched = false
                    break
                end
                currentPos = endPos + 1
                -- 移动到下一个字符的起始位置
                while currentPos <= #str and not starts[currentPos] do
                    currentPos = currentPos + 1
                end
            end
            if matched then
                return startPos, currentPos - 1
            end
        end
    end
    return nil
end

-- 辅助函数：将GBK字符串分解为字符数组（保持不变）
local function split_gbk(str)
    local chars = {}
    local i = 1
    while i <= #str do
        local b = str:byte(i)
        if b >= 0x81 and b <= 0xFE then
            if i + 1 <= #str then
                local next_b = str:byte(i+1)
                if next_b >= 0x40 and next_b <= 0xFE then
                    table.insert(chars, str:sub(i, i+1))
                    i = i + 2
                else
                    table.insert(chars, str:sub(i, i))
                    i = i + 1
                end
            else
                table.insert(chars, str:sub(i, i))
                i = i + 1
            end
        else
            table.insert(chars, str:sub(i, i))
            i = i + 1
        end
    end
    return chars
end

function gbk_gsub(str, pattern, repl, n)
    local replace_count = n or math.huge
    if replace_count <= 0 then return str end
    
    -- 分解字符串和模式
    local str_chars = split_gbk(str)
    local pat_chars = split_gbk(pattern)
    local repl_chars = split_gbk(repl)
    
    local result = {}
    local i = 1
    local len = #str_chars
    local pat_len = #pat_chars
    
    while i <= len do
        -- 尝试匹配模式
        local match = true
        for j = 0, pat_len-1 do
            if i + j > len or str_chars[i + j] ~= pat_chars[j+1] then
                match = false
                break
            end
        end
        
        if match and replace_count > 0 then
            -- 替换逻辑（替代 table.move）
            for k = 1, #repl_chars do
                result[#result+1] = repl_chars[k]
            end
            
            i = i + pat_len
            replace_count = replace_count - 1
        else
            -- 直接复制字符
            result[#result+1] = str_chars[i]
            i = i + 1
        end
    end
    
    return table.concat(result)
end

-- lc.dll 转换后, 会多一个\0字符, 需要去掉.
function lc_a2u(str)
    local str = lc.a2u(str or "")
    str = str or ""
    if #str > 0 then
        str = string.sub(str, 1, -2)
    end
    return str
end

function lc_u2a(str)
    local str = lc.u2a(str or "")
    str = str or ""
    if #str > 0 then
        str = string.sub(str, 1, -2)
    end
    return str
end


-- 写个gbk 参数的直接打印
function printf_gbk(fmt, ...)
    local args = {...}
    for i = 1, #args do
        if type(args[i]) == "string" then
            args[i] = lc_a2u(args[i]) or ""
        end
    end
    print(string.format(fmt, unpack(args)))
end


function getGBKLength(str)
    local len = 0
    local i = 1
    while i <= #str do
        local byte = string.byte(str, i)
        if byte > 127 then
            i = i + 2  -- GBK 汉字占 2 字节
        else
            i = i + 1  -- ASCII 字符占 1 字节
        end
        len = len + 1
    end
    return len
end

function fullstr_gbk(str, length, padChar, padRight)
    str = tostring(str)  -- 确保输入是字符串
    length = tonumber(length)
    padChar = padChar or " "  -- 默认填充字符为空格
    
    local strLen = getGBKLength(str)
    if strLen >= length then
        return str  -- 如果原字符串长度已经达到或超过目标长度，则直接返回
    end
    
    local padLength = length - strLen
    local padding = string.rep(padChar, padLength)
    
    if padRight and padRight ~= 0 then
        return str .. padding  -- 右侧填充
    else
        return padding .. str  -- 左侧填充
    end
end
