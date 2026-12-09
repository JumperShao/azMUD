walk = {}               -- 行走的相关数据

function walk_init()
    walk.target_set = {}
    walk.short_list = {}
    walk.last_cmd = ""
    walk.last_room = 0
    walk.targetRoomName = ""
    walk.targetRoomID = 0
    walk.retryCount = 3

    walk.fly_takeoff = 0    -- 起飞点id
    
    walk.route = ""

    walk.act = ""
    walk.act_raw = ""
    
    walk.now_step = 0       -- 当前步长

    walk.error = 0
end

walk.step_count = 6
walk.step_wait = 100   -- 200

walk.fly_enable = 0
walk_init()

-- 继续行走, 沿用旧的名称, 兼容以前脚本.
function keepwalk(flag)
    if flag == nil then 
        walk.error = 0  -- 
        --Printf("清除错误标记, 继续行走")
    else
        walk.error = 1  -- 
        --Printf("设置错误标记, 继续行走")
    end
    --printf("$HIY$系统回馈$NOR$：R:walking check")    
    exe("response R:walking check") -- 这里, 发命令稳妥一些
end

-- 带参数的, 是设置错误标记, 就是要重新定位后行走. 
add_alias("keepwalk", function(p)
    local flag = p[1]
    if (p[1] == "") then 
        flag = nil
    end
    keepwalk(flag)
end)

function step_wait(steps, action)        -- 延时走step步的时间

	local step_wait = walk.step_wait or 200
    local step_count = walk.step_count or 6
    if step_count < 1 then step_count = 1 end

	local delay = math.ceil(steps * step_wait / step_count /1000)  -- 秒

	add_timer('walk_wait', delay, action)
end

function walk_wait(wait, action)        -- 延时wait秒

	add_timer('walk_wait', wait, action)
end


wait1 = step_wait
wait2 = step_wait
wait3 = step_wait


-- 获取下一段行走的命令, 按步数拆分, 遇到 cr* 命令则提前结束
function walk_next_path()   

    walk.now_step = 0
    local walk_step = math.max(1, walk.step_count or 6)  -- 至少走1步, 默认6步

    if not walk.route or walk.route == "" then
        return ""
    end

    -- 拆分一次
    local tokens = {}
    for s in string.gmatch(walk.route, "[^;]+") do
        table.insert(tokens, s)
    end

    -- 第一个就是 cr*
    if tokens[1]:sub(1, 2) == "cr" then
        local cmd = tokens[1]
        table.remove(tokens, 1)
        walk.route = table.concat(tokens, ";")
        return cmd
    end

    -- 这里, 如果是遍历寻找模式, 则在临近目标范围若干步长时, 就切换为一步一check...
    if is_trigger_on("gtf.find") and (#tokens < 6) then 
        --printf("$HIM$>>>>> 进入搜索步行模式 <<<<<$NOR$")
        walk_step = 1
    end


    -- 普通提取
    local out = {}
    local count = math.min(walk_step, #tokens)

    for i = 1, count do
        -- 中途遇到 cr，提前结束
        if tokens[i]:sub(1, 2) == "cr" then
            break
        end
        walk.now_step = walk.now_step + 1
        table.insert(out, tokens[i])
    end

    --printf(">>>>>>>>>>>>>> now_step: %d <<<<<<<<<<<<<<", walk.now_step)

    -- 删除已取部分
    for _ = 1, #out do
        table.remove(tokens, 1)
    end

    walk.route = table.concat(tokens, ";")
    return table.concat(out, ";")
end

-- 合并多个走路命令为一个条"# , , , #"命令
function pkuxkx_path_process(input)
    -- 匹配方向单词
    local directions = {"n", "s", "e", "w", "nw", "ne", "sw", "se", 
			"north", "east", "south", "west", "northeast", "northwest", "southeast", "southwest", 
			"northup", "eastup", "southup", "westup", 
			"northdown", "eastdown", "southdown", "westdown", 
			"nu", "nd", "eu", "ed", "su", "sd", "wu", "wd",
			"enter", "out", "up", "down", "u", "d"}

	local direction_set = {}
	for _, d in ipairs(directions) do
		direction_set[d] = true
	end
	
	local result = {}
	local temp = {}
	
	for dir in input:gmatch("[^;]+") do
		if direction_set[dir] then
			table.insert(temp, dir)
		else
			if #temp > 1 then
				table.insert(result, "~#" .. table.concat(temp, ",") .. "~#")
			elseif #temp == 1 then
				table.insert(result, temp[1])
			end
			temp = {}
			table.insert(result, dir)
		end
	end
	
	-- 处理最后的方向组
	if #temp > 1 then
		table.insert(result, "~#" .. table.concat(temp, ",") .. "~#")
	elseif #temp == 1 then
		table.insert(result, temp[1])
	end

    local output = table.concat(result, ";")
    --print(output)
	return output
end


add_alias("walk_set_go", function()


    if (walk.target_set == nil) then 
		printf("[lua] 房间列表错误")
        return 
    end

    local count = 0;
    local lastRoomid = 0;   -- 这里设置一个变量, 用来记录最后一个房间ID, 在只剩一个房间的时候, 根据这个房间是不是唯一房间来确定是不是重复行走.


    for id, room in pairs(walk.target_set) do
        if id ~= "start" then 
            count = count + 1
            lastRoomid = id
        end
	end

	if count == 0 then 
		printf("[lua] 房间列表为空")
        printf("$HIY$系统回馈$NOR$：R:walking done")
		return  
	end

	if (count == 1) then 
		-- 一个房间的话, 直接设置不重复走标记     
        if uniqueAreaRoom[string.format("%s %s", rooms[lastRoomid].area, rooms[lastRoomid].name)] then 
    		-- printf("$RED$>>> 地区唯一房间, 可以重复行走...$NOR$")
    		walk.last_cmd = ''
        end
	end

    -- 这里, 就直接 地区名 房间名
    function after_gps()
        walk.route = find_path_set(curRoom.id)		
        if  walk.route == '' then
			printf("[lua] 房间列表内为无法到达的房间了.")
			exe("response R:walking done")				
        else        
            local id = walk.targetRoomID 
            printf(string.format("go $HIG$%s %s$NOR$ 目标房间定位 完成, id:%d", rooms[id].area, rooms[id].name, id))
			dowalk()					--行走
        end
    end 

	if (walk.target_set["start"]) or (curRoom.id == 0) then 
		walk.target_set["start"] = nil
		printf("[lua] 开始, 总共$HIG$%d$NOR$个房间", count )
		gps()        --执行gps() 原因是go 函数 定位
	else
		printf("[lua] 继续, 还有$HIG$ %d $NOR$个房间, 现在位置%s %d", count or 0, rooms[curRoom.id].name or "", curRoom.id or 0)
		after_gps()
	end

end)


-- 行走需要的2个触发器
add_trigger("walk.error_check.gmcp", "^[> ]*GMCP.Move.*false", function(p)
    -- 这里, 判断一下, 如果是湟中打铁铺, 那里MUDLIB会错误的多发一个false出来. 
    if (walk.targetRoomName == "打铁炉") and (curRoom.name == "打铁炉") then
        walk.error = 0  
        return
    end

    walk.error = 1
end)


add_trigger("walk.check", "^[> ]*系统回馈：R:walking check", function()
    if walk.error ~= 0 then
        walk.error = 0
        --printf("$HIY$系统回馈$NOR$：R:$HIR$walking error$NOR$")
        walk_error_process()
    else
        -- 这里, 如果只走了一步, 而且每步等待<1000就不等待了...
        if (walk.now_step < 2)  and (walk.step_wait < 1000) then 
            check_auto_kill(dowalk)
        else 
            walk_wait( walk.step_wait/1000, function()
                check_auto_kill(dowalk)
            end)
        end
    end
end)

close_trigger("walk.check")
close_trigger("walk.error_check")   

function dowalk()
    walk.error = 0 

    --printf("[lua] walk path %s", walk.route)

    local act = walk_next_path() or ""


    if act == "" then
        -- 这里, 检查房间名是否到是达目标房间
        local finish_check = true
        
        if walk.targetRoomName ~= curRoom.name then
            finish_check = false
            -- 例外情况
            if string.find(walk.targetRoomName, "泥人") and string.find(curRoom.name, "泥人") then 
                finish_check = true
            end

            -- 米铺, 先不校验
            if string.find(walk.targetRoomName, "米铺") then 
                finish_check = true
            end


        end

        if finish_check then
            -- 这里顺利完成, 把当前房间id从记录里去除
            walk.target_set[walk.targetRoomID] = nil
            after_gps = function() end  -- 取消gps后续动作
            close_trigger("walk")
            if (curRoom.id == 0) then 
                -- 如果最后一步没有抓到id, 则当前id设置为终点id
                curRoom.id = walk.targetRoomID

                -- 也设置房间信息到lastRoom
                curRoom.move_flag = 0
                lastRoom.id = curRoom.id
                lastRoom.name = curRoom.name


            end
            printf("$HIY$系统回馈：R:walking finish$NOR$")
            return
        end
        -- 这里, 终点房间校验未过, 重新定位走.
        walk_error_process()
        return
    end

    walk.act_raw = act              -- 原始走路命令
    act = pkuxkx_path_process(act)
    walk.act = act

    open_trigger("walk.check")
    if string.find(act, "^cr") then
        exe(act)    
    else
        open_trigger("walk.error_check")
        exe(act .. ";response R:walking check")
    end
end


function walk_error_process()
    curRoom.id = 0  -- 重新定位!
	if (walk.retryCount <= 0) then 
		after_gps = function() end  --清理
        -- 目的房间从集合里面去掉
        walk.target_set[walk.targetRoomID] = nil

		printf("[lua] $HIR$走路出错, 目的: %s, id: %d, 放弃继续走路$NOR$", walk.targetRoomName, walk.targetRoomID);
        printf("系统回馈：R:walking fail")
	else 
		-- jumper, 出错后, 重新寻找路线.
        walk.retryCount = walk.retryCount  - 1

        printf("$BNK$$HIM$$REV$$HIW$[lua] 走路出错, 重试 %d 次, 要去 %s, 当前: %s, 等几秒后继续走$NOR$", walk.retryCount, walk.targetRoomName, curRoom.name)
		walk_wait(3, function()
			-- 这里, 等个3秒, 可以杀一下拦路的NPC
            exe("walk_set_go")
        end)
	end
end

function walk_after_reloction()
    curRoom.id = 0
    printf("$HIC$[lua] 重新定位后继续走$NOR$")
    exe("walk_set_go")
end


function gt_stop()

    after_gps = function() end

    close_trigger("walk")
    close_trigger("gtf")
    close_trigger("gtlf")

    --close_trigger("cross")  -- 关闭所有的cross触发器. 这里, 有些是需要删除的, 但是为了安全, 就只关闭.

    -- 神龙岛 & 桃花岛 海船
    del_trigger('cross.maze_enter_boat')

    walk_init() -- walk数据清空

    del_timer("walk_wait")

	printf("$HIR$[lua] 停止后续的行走.$NOR$")
end

add_alias("gs", function(p)
	gt_stop()
end)


local gt_note = [[
g命令使用说明:
    这个走路的命令, 包含了同名房间的遍历功能. 重复输入同样的命令, 就会遍历同名的房间. 
    比如, g 扬州 东大街, 到达后, 再次输入 g 扬州 东大街, 就会去走到下一个扬州东大街. 
    同样, 一直使用 g 扬州, 就会逐个遍历扬州的所有房间,  每次g命令发现参数不同, 就会
    清除原来的遍历池, 重新开始遍历. 单独发g命令, 也会清除遍历池.


    g 扬州 东大街               -- 去最近的一个扬州东大街
    g 扬州                      -- 去扬州
    g yzddj                     -- 去首拼音字母为yzddj的地址(扬州东大街), 如果有多个符合的不同房间名, 显示对应的列表
    g <数字>                    -- 去id为对应数值的房间
    g <1-9>                     -- 出现列表选项后, 去列表中对应编号的位置
    g                           -- 清除上次行走的房间池.
    g <物品名称>                -- 去到有这个物品的房间. 物品名称为中文. 一般用来走到各个地方的留言板.
                                   或者自己在某些房间数据里面添加个物品名, 也可以用这个物品名来走到这个房间
    g <英文> <英文>             -- 趣到有这个物品ID的房间, id中间必须有空格, 比如 g yue buqun

    g help                      -- 显示本帮助信息
    
]]

add_alias("g", function(p)

    if (p[1] == "help") then 
        print(gt_note)
        return 
    end

    if (p[1] == "") then 
		walk.target_set = {}
        walk.retryCount = 3
        walk.last_cmd = "" -- 清上次的命令.
		print("[lua] 清除Set数据.")
		return;
    end

    local info = p[-1]
    walk.retryCount = 3

    target_set(info)

    exe("walk_set_go")
end)

-- 兼容旧版本
add_alias("gtww", function(p)
	if (p[1] == "") then
		printf("[lua] walk wait: %d", walk.step_wait)
		return;
	end
	local step = tonumber(p[1])
	if step == nil then
		printf("[lua] usage: gtww <walk_wait_mm_second>")
		return;
	end

	walk.step_wait = step;
	printf("[lua] 设置 gt 中间停顿 %d 毫秒", walk.step_wait)
end)


add_alias("gtss", function(p)
	if (p[1] == "") then
		printf("[lua] gt step: %d", walk.step_count)
		return;
	end
	local step = tonumber(p[1])
	if step == nil then
		printf("[lua] usage: gtss <step-number>")
		return;
	end

	walk.step_count = step;
	printf("[lua] 设置 gt 每秒走 %d 步", walk.step_count)
end)


add_alias("gtl",function(p)
    exe("g " .. (p[-1] or ""))
end)
