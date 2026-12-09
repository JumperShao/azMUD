
-- 可以触发的格式化输出
function printf(fmt, ...)
    print(string.format(fmt, ...))
end

-- 不可以触发的格式化输出
function Printf(fmt, ...)
    Print(string.format(fmt, ...))
end

function trim(s)
    return s:match("^%s*(.-)%s*$")
end


-- style恢复为原始的带Ansi颜色控制符的文本
function style_to_ansi(segs)
    local attrs = {
    { "bold", 1 }, { "faint", 2 }, { "italic", 3 }, { "underline", 4 },
    { "blink", 5 }, { "reverse", 7 }, { "strike", 9 },
    }

    local function color_code(color, is_bg)
    if not color or color == "default" then
        return is_bg and "49" or "39"
    end
    local r, g, b = color:match("^#(%x%x)(%x%x)(%x%x)$")
    if not r then return is_bg and "49" or "39" end
    return string.format("%d;2;%d;%d;%d",
        is_bg and 48 or 38,
        tonumber(r, 16), tonumber(g, 16), tonumber(b, 16))
    end

    local out = {}
    for _, seg in ipairs(segs) do
    local codes = { "0" }
    for _, a in ipairs(attrs) do
        if seg[a[1]] then codes[#codes + 1] = a[2] end
    end
    codes[#codes + 1] = color_code(seg.fg, false)
    codes[#codes + 1] = color_code(seg.bg, true)
    out[#out + 1] = "\27[" .. table.concat(codes, ";") .. "m" .. seg.text
    end

    return table.concat(out) .. "\27[0m"
end
