local fangxiang_short = {
	["east"]="e",
	["west"]="w",
	["south"]="s",
	["north"]="n",
	["enter"]="enter",
	["out"]="out",
	["up"]="u",
	["down"]="d",
	["e"]="e",
	["w"]="w",
	["s"]="s",
	["n"]="n",
	["u"]="u",
	["d"]="d",

	["southeast"]="se",
	["southwest"]="sw",
	["northwest"]="nw",
	["northeast"]="ne",
	["se"]="se",
	["sw"]="sw",
	["nw"]="nw",
	["ne"]="ne",

	["southeastup"]="seu",
	["southwestup"]="swu",
	["northwestup"]="nwu",
	["northeastup"]="neu",
	["seu"]="seu",
	["swu"]="swu",
	["nwu"]="nwu",
	["neu"]="neu",
	
	["southeastdown"]="sed",
	["southwestdown"]="swd",
	["northwestdown"]="nwd",
	["northeastdown"]="ned",
	["sed"]="sed",
	["swd"]="swd",
	["nwd"]="nwd",
	["ned"]="ned",

	["southdown"]="sd",
	["southup"]="su",	
	["eastdown"]="ed",	
	["eastup"]="eu",
	["northdown"]="nd",
	["northup"]="nu",
	["westdown"]="wd",
	["westup"]="wu",
	["sd"]="sd",
	["su"]="su",	
	["eu"]="eu",
	["ed"]="ed",	
	["nd"]="nd",
	["nu"]="nu",
	["wd"]="wd",
	["wu"]="wu",
	
    ["zhailu"]="zhailu",
    ["xialu"]="xialu",
	["biandao"]="biandao",	
	["xiaodao"]="xiaodao",
	["xiaolu"]="xiaolu",
	["xiaojing"]="xiaojing",
	["yelu"]="yelu",
	["qian"]="qian",
	["hou"]="hou",
	["zuo"]="zuo",
	["you"]="you",
}


local fangxiang_long = {
	["east"]="east",
	["west"]="west",
	["south"]="south",
	["north"]="north",
	["enter"]="enter",
	["out"]="out",
	["up"]="up",
	["down"]="d",
	["e"]="east",
	["w"]="west",
	["s"]="south",
	["n"]="north",
	["u"]="up",
	["d"]="down",

	["southeast"]="southeast",
	["southwest"]="southwest",
	["northwest"]="northwest",
	["northeast"]="northeast",
	["se"]="southeast",
	["sw"]="southwest",
	["nw"]="northwest",
	["ne"]="northeast",

	["southeastup"]="southeastup",
	["southwestup"]="southwestup",
	["northwestup"]="northwestup",
	["northeastup"]="northeastup",
	["seu"]="southeastup",
	["swu"]="southwestup",
	["nwu"]="northwestup",
	["neu"]="northeastup",

	["southeastdown"]="southeastdown",
	["southwestdown"]="southwestdown",
	["northwestdown"]="northwestdown",
	["northeastdown"]="northeastdown",
	["sed"]="southeastdown",
	["swd"]="southwestdown",
	["nwd"]="northwestdown",
	["ned"]="northeastdown",

	["southdown"]="southdown",
	["southup"]="southup",	
	["eastdown"]="eastdown",	
	["eastup"]="eastup",
	["northdown"]="northdown",
	["northup"]="northup",
	["westdown"]="westdown",
	["westup"]="westup",
	["sd"]="southdown",
	["su"]="southup",	
	["eu"]="eastup",
	["ed"]="eastdown",	
	["nd"]="northdown",
	["nu"]="northup",
	["wd"]="westdown",
	["wu"]="westup",
	
    ["zhailu"]="zhailu",
    ["xialu"]="xialu",
	["biandao"]="biandao",	
	["xiaodao"]="xiaodao",
	["xiaolu"]="xiaolu",
	["xiaojing"]="xiaojing",
	["yelu"]="yelu",
	["qian"]="qian",
	["hou"]="hou",
	["zuo"]="zuo",
	["you"]="you",
}


local fan_fangxiang = {
	["east"]="west",
	["west"]="east",
	["south"]="north",
	["north"]="south",
	["enter"]="out",
	["out"]="enter",
	["up"]="down",
	["down"]="up",
	["e"]="w",
	["w"]="e",
	["s"]="n",
	["n"]="s",
	["u"]="d",
	["d"]="u",

	["southeast"]="northwest",
	["southwest"]="northeast",
	["northwest"]="southeast",
	["northeast"]="southwest",
	["se"]="nw",
	["sw"]="ne",
	["nw"]="se",
	["ne"]="sw",

	["southeastup"]="northwestdown",
	["southwestup"]="northeastdown",
	["northwestup"]="southeastdown",
	["northeastup"]="southwestdown",
	["seu"]="nwd",
	["swu"]="ned",
	["nwu"]="sed",
	["neu"]="swd",
	
	["southeastdown"]="northwestup",
	["southwestdown"]="northeastup",
	["northwestdown"]="southeastup",
	["northeastdown"]="southwestup",
	["sed"]="nwu",
	["swd"]="neu",
	["nwd"]="seu",
	["ned"]="swu",

	["southdown"]="northup",
	["southup"]="northdown",	
	["eastdown"]="westup",	
	["eastup"]="westdown",
	["northdown"]="southup",
	["northup"]="southdown",
	["westdown"]="eastup",
	["westup"]="eastdown",
	["sd"]="nu",
	["su"]="nd",	
	["eu"]="wd",
	["ed"]="wu",	
	["nd"]="su",
	["nu"]="sd",
	["wd"]="eu",
	["wu"]="ed",
	
    ["zhailu"]="zhailu",
    ["xialu"]="xialu",
	["biandao"]="biandao",	
	["xiaodao"]="xiaodao",
	["xiaolu"]="xiaolu",
	["xiaojing"]="xiaojing",
	["yelu"]="yelu",
	["qian"]="hou",
	["hou"]="qian",
	["zuo"]="you",
	["you"]="zuo",
}

function get_short_fangxiang(dir)
    local ret = fangxiang_short[dir]
    if ret == nil then 
        ret = dir 
    end
    return ret
end

function get_long_fangxiang(dir)
    local ret = fangxiang_long[dir]
    if ret == nil then 
        ret = dir 
    end
    return ret
end


function get_fan_fangxiang(dir)
    local ret = fan_fangxiang[dir]
    if ret == nil then 
        ret = dir 
    end
    return ret
end

function is_fangxiang(dir)
	if fangxiang_short[dir] ~= nil then 
		return true
	end
	return false
end

function have_fangxiang(exits, dir) -- "east;south" "southup"
	if string.find(exits..";", dir .. ";") then 
		return true
	else
		return false
	end
end

-- 兼容以前代码, 返回的是排序后的字符串, 不是数值
function fangxiang_to_count(str)
    -- 默认分隔符为 ";"
    sep = sep or ";"
    
    -- 存储分割后的字符串列表
    local parts = {}
    
    -- 处理空字符串的情况
    if str == "" then
        return ""
    end
    
    -- 分割字符串（兼容首尾有分隔符、连续分隔符的情况）
    for part in string.gmatch(str, "([^" .. sep .. "]*)") do
        -- 过滤空字符串（避免连续分隔符产生空元素）
        if part ~= "" then
            table.insert(parts, part)
        end
    end
    
    -- 对分割后的字符串列表进行排序（Lua 默认按字符串字典序排序）
    table.sort(parts)
    
    -- 将排序后的列表用分隔符重新连接
    return table.concat(parts, sep)
end

-- 简化路径, 去掉相邻的反方向. 例如 "east;west;south" → "south"
function simplify_path(path_str)
    local path = {}
    for dir in string.gmatch(path_str, "[^;%s]+") do
        local last = path[#path]
        if last and get_fan_fangxiang(last) == dir then
            table.remove(path)  -- 相邻反方向 → 抵消
        else
            table.insert(path, dir)
        end
    end

    return table.concat(path, ";")
end

-- 得到返回的路线, 例如 "east;south" → "north;west"
function reverse_path(path_str)
    local path = {}
    for dir in string.gmatch(path_str, "[^,%s;]+") do
        table.insert(path, dir)
    end

    local reversed = {}
    for i = #path, 1, -1 do
        local dir = path[i]
        local rev = get_fan_fangxiang(dir) or dir
        table.insert(reversed, rev)
    end

    return table.concat(reversed, ";")
end
