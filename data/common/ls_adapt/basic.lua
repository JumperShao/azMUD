--[[
    LordStar LUA 适配器模块, 模拟一个类似于 LordStar 的触发器/别名/计时器处理环境, 方便移植旧的 LUA 脚本.
]] 


--[[==============================================================================================================
  LordStar 的 SetVar / GetVar 兼容函数（纯 Lua 实现，读写 zScript 变量）

  - 变量名支持 "a.b" 点号路径：读写 zScript 表变量 @a 的成员 b。
  - SetVar 名字/值成对传入；GetVar 传入若干名字、返回对应的若干值。
  - 值可为 string / number / boolean / table（table 写成 zScript record）。
  - 已知限制：字符串值中不能包含换行（zScript 赋值语句按行解析，换行会截断）。
==============================================================================================================]]

-- 把 Lua 值序列化成 zScript 字面量
local function ls_literal(v)
  local t = type(v)
  if t == "number" then
    return tostring(v)
  elseif t == "boolean" then
    return v and "1" or "0"
  elseif t == "table" then
    local parts = {}
    for k, x in pairs(v) do
      parts[#parts + 1] = tostring(k) .. "=" .. ls_literal(x)
    end
    return "{" .. table.concat(parts, "|") .. "}"
  else
    -- string / nil：只转义双引号（zScript 用 "" 表示一个引号）
    local s = (v == nil) and "" or tostring(v)
    return '"' .. s:gsub('"', '""') .. '"'
  end
end

-- SetVar("a", "value of a", "b", "value of b", "c", "value of c")
function SetVar(...)
  local n = select("#", ...)
  local i = 1
  while i + 1 <= n do
    local name = tostring(select(i, ...)):gsub("^@", "")
    azmud.zscript(name .. " = " .. ls_literal(select(i + 1, ...)))
    i = i + 2
  end
end

-- a, b, c = GetVar("a", "b", "c")
function GetVar(...)
  local n = select("#", ...)
  if n == 0 then return end
  local out = {}
  for i = 1, n do
    local name = tostring(select(i, ...)):gsub("^@", "")
    out[i] = azmud.eval("@" .. name)
  end
  return unpack(out, 1, n)
end


--------------- exe ------------------------
function exe(cmd)
    azmud.after(0, function()
        azmud.execute(cmd)
    end)
end 



-------------------------------- 触发器处理 -------------------------------
--Lua 触发器表
Trigger_Table = Trigger_Table or {}

-- line={}
-- --记录100行历史
-- --line[1] 倒数第一行
-- rawline={}                              
-- --原始行信息,含颜色
-- --rawline[2] 倒数第二行

local MAX_HISTORY = 100
local history_meta = {
    -- 当用户读取 line[n] 时触发
    __index = function(t, k)
        if type(k) == "number" and k >= 1 and k <= MAX_HISTORY then
            local ptr = t._ptr
            local idx = ptr - k + 1
            if idx <= 0 then idx = idx + MAX_HISTORY end
            return t._data[idx]
        end
        return rawget(t, k)
    end,
    
    -- 禁止手动 line[1] = "xxx"，统一由专门的添加函数处理
    __newindex = function(t, k, v)
        if type(k) == "number" then
            -- 屏蔽掉原本 line[101] = nil 之类的操作，防止破坏结构
            return 
        end
        rawset(t, k, v)
    end
}

-- 初始化 line 和 rawline
line = { _ptr = 0, _data = {} }
rawline = { _ptr = 0, _data = {} }
setmetatable(line, history_meta)
setmetatable(rawline, history_meta)

-- 定义一个统一的推入函数，替代 table.insert
function PushServerLine(target_table, content)
    local new_ptr = (target_table._ptr % MAX_HISTORY) + 1
    target_table._ptr = new_ptr
    target_table._data[new_ptr] = content
end


-- 模拟lordstar的regex函数，返回匹配结果和捕获组
-- regex(text, pattern [, maxcaps]) -> matched, cap1, cap2, ...
-- matched: "1" = 符合正则，"0" = 不符合
function Regex(text, pattern, maxcaps)
  maxcaps = maxcaps or 32
  local n = maxcaps + 1            -- 多留一个变量接收"匹配长度"占位

  local names = {}
  for i = 1, n do
    names[i] = "__rx" .. i
    zs.var[names[i]] = nil         -- 清理上次残留
  end

  local pos = zs.func.regex(text, pattern, table.unpack(names))
  if not pos or pos == 0 then return "0" end

  -- 最后一个非空变量就是"匹配长度"，它的下标 = 捕获组数 + 1
  local last = 0
  for i = 1, n do
    local v = zs.var[names[i]]
    if v ~= nil and v ~= "" then last = i end
  end

  local out = { "1" }
  for i = 1, last - 1 do
    out[#out + 1] = zs.var[names[i]]
  end
  return table.unpack(out)
end


function OnReceive(server_line_raw, server_line)

	--Printf("[OnReceive] in, %s", server_line)

    PushServerLine(line, server_line)
    PushServerLine(rawline, server_line_raw)

	-- 触发处理, 先取出激活的触发id, 然后循环id去处理, 防止重入后一些id被删除导致报错
	local key = {}
	for id, _ in pairs(Trigger_Table) do
		if Trigger_Table[id].enable then 
			table.insert(key, id)
		end
	end

	for _, id in ipairs(key) do
		local trigger = Trigger_Table[id]
		
		-- 再次确认有效性
		if (trigger and trigger.enable and trigger.regex) then 
			local source = string.find(id, "for_color") and rawline or line
			local lines_count = trigger.lines_needed or 1
			local for_trigger_line

			-- 根据预存行数进行拼接
			if lines_count > 1 then
				local segments = {}
				-- 按照从旧到新的顺序放入 segments
				for i = lines_count, 1, -1 do
					table.insert(segments, source[i] or "")
				end
				-- 使用 <CR> 一次性合并
				for_trigger_line = table.concat(segments, "<CR>")
			else
				for_trigger_line = source[1] -- 单行直接赋值，性能最高
			end

			-- 正则匹配逻辑...
			local params = { Regex(for_trigger_line, trigger.regex) }

			if params[1] ~= "0" then
				table.remove(params,1)

				params[-1] = for_trigger_line
				params[0] = for_trigger_line

				Trigger_Table[id].func(params) 
	
				if string.find(id,"_oneShot") then    -- jumper, 单次触发处理, 触发后直接删除, 简化代码. 
					del_trigger(id)
				end
			end
		end
	end
	
end

function add_trigger(id, Trigger_Regex_string, Trigger_Actions_function)
    -- 1. 兼容以前写法, 把\n处理为<CR>
    Trigger_Regex_string = string.gsub(Trigger_Regex_string, "\n", "<CR>")

    -- 2. 玩家名称/ID替换
    -- Trigger_Regex_string = string.gsub(Trigger_Regex_string, "#PLAYER_NAME#", player_name)
    -- Trigger_Regex_string = string.gsub(Trigger_Regex_string, "#PLAYER_ID#", player_id)

    -- 3. 【新增优化】统计行数
    -- gsub 的第二个返回值是替换次数，次数 + 1 即为需要的总行数
    local _, cr_count = string.gsub(Trigger_Regex_string, "<CR>", "")
    local lines_needed = cr_count + 1

    Trigger_Table[id] = {
        enable = true,
        regex = Trigger_Regex_string,
        func = Trigger_Actions_function,
        lines_needed = lines_needed, -- 预存行数
    }
end


function is_trigger_on(id) 
	if Trigger_Table[id] and Trigger_Table[id].enable then 
		return true
	else
		return false
	end
end

function open_trigger(id)   --打开触发, 处理新的分组模式
	for k, _ in pairs(Trigger_Table) do
		-- 把id, id.***开头的都打开.
		if k == id or k:find(id .. ".", 1, true) == 1 then
			Trigger_Table[k].enable = true
		end
	end
end

function del_trigger(id) 	--删除触发
	-- 这里, 不能在循环中直接删...
	local key = {}
	for k, _ in pairs(Trigger_Table) do
		if k == id or k:find(id .. ".", 1, true) == 1 then
			table.insert(key, k)
		end
	end

	for _, k in pairs(key) do
		Trigger_Table[k] = nil
	end
end

function close_trigger(id)  --临时关闭触发
	for k, _ in pairs(Trigger_Table) do
		-- 把id, id.***开头的都关闭.
		if k == id or k:find(id .. ".", 1, true) == 1 then
			Trigger_Table[k].enable = false
		end
	end
end


-- 服务器发送内容拦截
azmud.trigger(".*", function()
    local line = azmud.line
    if not line then return end

    -- 参数2：原始纯文本；参数1：带 ANSI 颜色控制符的文本
    local server_line_mono  = line.text or ""
    local server_line_color =style_to_ansi(line:styles())

    OnReceive(server_line_color, server_line_mono)   

end, {
    name = "ls_adaptor_onReceive",
    class = "ls_adaptor",
    regex = true,
    matchcolor = true,        -- matches[0] 取到含颜色控制符的行
    online = true,            -- 普通行
    prompt = true,            -- prompt 行也要
    priority = -2000000000,   -- 数字越小越先执行，默认触发器是 0
})

----------------------------- 别名处理 -------------------------------
--Lua 别名表Alias
Alias_Actions = Alias_Actions or {}

-- 记录上一次的命令
user_last_cmd = ""

-- 拦截所有即将发送的命令（等价于 #ONINPUT）
azmud.trigger(".*", function()
    local cmd = azmud.line.text   -- 即将发送的命令原文

    --Printf(">>> OnInput: %s <<<", cmd)

	user_last_cmd = cmd

	local key = string.match(cmd, "%S+")

	if (key and Alias_Actions[key]) then

		azmud.zscript("#NOINPUT")   -- 清空命令，什么都不发

        local i = 0
		local params={"","","","","","","","","","","","","",""}	-- 这里先保留, 毕竟好多代码判断是不是没有参数, 用的是""来比较.

		for matchs in string.gmatch(cmd,"(%S+)") do
			params[i] = matchs
			i = i + 1
		end
		
		params[-1] = string.match(cmd, " %s*(.+)")   -- 完整命令行参数, 保留原始空格信息
			
		Alias_Actions[key](params)
	end

end, {
        name = "ls_adaptor_onSend",
        class = "ls_adaptor",
        regex = true,
        input = true,                      -- 关键：标记为 OnInput 触发
        priority = -2000000000,            -- 尽量第一个执行
})

function add_alias(id,action)
    Alias_Actions[id] = action;
end

function del_alias(id)
	Alias_Actions[id] = nil;
end

---------------------------- 计时器相关函数 --------------------------------

Timer_Actions = Timer_Actions or {}

function add_timer(id, delay, action)

    -- 如果已经存在, 则先删除旧的
    if 	Timer_Actions[id] ~= nil then
        Timer_Actions[id]:cancel();
    end

    Timer_Actions[id] = azmud.after(delay, action)

end

function del_timer(id)	
    if 	Timer_Actions[id] ~= nil then
        Timer_Actions[id]:cancel();
    end
end

function set_timer(id,delay,action)
    -- 如果已经存在, 则先删除旧的
    if 	Timer_Actions[id] ~= nil then
        Timer_Actions[id]:cancel();
    end

    Timer_Actions[id] = azmud.every(delay, action)

end


----------------------------- GMCP 相关函数 --------------------------------

azmud.on("onGMCP", function(package, json)
    json = string.gsub(json, "\\u001b", "\27")  -- 将字面 \u001b 转为真实 ESC 字节
    print(package .. " " .. json)
end)


azmud.on("gmcp.GMCP.raw_i2", function(pkg, json)
end)

-------------------------------------------------------------


add_alias('t+', function(p)
	local id = p[-1] or ""
	if id == "" then
		printf("用法: t+ <trigger_id>")
		return
	end

	open_trigger(id)
	printf("$HIG$打开触发: %s$NOR$", id)
end)

add_alias('t-', function(p)
	local id = p[-1] or ""
	if id == "" then
		printf("用法: t- <trigger_id>")
		return
	end

	close_trigger(id)
	printf("$HIR$关闭触发: %s$NOR$", id)
end)



Printf("LordStar adaptor module loaded.")

-- add_alias("aaa", function(params)
--     Printf(">>> OnAlias: %s <<<", params[-1])

--     local instr = "    这里明显的出口有 up 和 west。"
--     local regstr = "这里(明显|隐约)的(出口|方向)有 (.*) 和 (.*)。"
--     local t = { Regex(instr, regstr) }
--     Printf("result is %s", dump(t))
-- end)


-- add_trigger("jpt_test_for_color", "初春", function(params)
--     Printf(">>>  hit!!!!  OnTrigger: %s <<<", params[-1])
-- end)