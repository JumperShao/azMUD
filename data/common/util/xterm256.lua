-- 将 0-255 的 RGB 转成 xterm 256 色编号
function rgb_to_xterm256(r, g, b)
    -- 6级颜色映射
    local function to_6cube(v)
        if v < 48 then return 0 end
        if v < 114 then return 1 end
        return math.floor((v - 35) / 40)
    end

    -- 彩色立方
    local r6 = to_6cube(r)
    local g6 = to_6cube(g)
    local b6 = to_6cube(b)
    local color_cube = 16 + 36 * r6 + 6 * g6 + b6

    local function cube_value(n)
        if n == 0 then return 0 end
        return 55 + n * 40
    end

    local cr = cube_value(r6)
    local cg = cube_value(g6)
    local cb = cube_value(b6)

    local cube_dist =
        (cr - r)^2 +
        (cg - g)^2 +
        (cb - b)^2

    -- 灰度
    local gray = math.floor((r + g + b) / 3)
    local gray_index = math.floor((gray - 8) / 10)
    if gray_index < 0 then gray_index = 0 end
    if gray_index > 23 then gray_index = 23 end

    local gray_value = 8 + gray_index * 10
    local gray_dist =
        (gray_value - r)^2 +
        (gray_value - g)^2 +
        (gray_value - b)^2

    if gray_dist < cube_dist then
        return 232 + gray_index
    else
        return color_cube
    end
end

-- 输出为 $Cxx$ 格式
function rgb(r, g, b)
    r = tonumber(r) or 0
    g = tonumber(g) or 0 
    b = tonumber(b) or 0
    local idx = rgb_to_xterm256(r, g, b)
    return string.format("$C%02X$", idx)
end