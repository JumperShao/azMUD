-- 仿真 LordStar 的 onReceive() 回调函数

azmud.trigger(".*", function()
    local line = azmud.line
    if not line then return end

    -- 参数2：原始纯文本；参数1：带 ANSI 颜色控制符的文本
    local server_line_mono  = line.text or ""
    --local server_line_color = matches[0] or server_line_mono
    local server_line_color =style_to_ansi(line:styles())


    --Printf(">>> OnREC0: %s <<<", server_line_color)
    -- Printf(">>> OnREC1: %s <<<", server_line_mono)


    -- local fn = rawget(_G, "onReceive")
    -- if type(fn) == "function" then
    --     fn(server_line_color, server_line_mono)
    -- end
end, {
    name = "__ServerLineHook",
    regex = true,
    matchcolor = true,        -- matches[0] 取到含颜色控制符的行
    online = true,            -- 普通行
    prompt = true,            -- prompt 行也要
    priority = -2000000000,   -- 数字越小越先执行，默认触发器是 0
})

Printf("[debug] LordStar adaptor module loaded.")