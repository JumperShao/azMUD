--5,cross_try dir  尝试进入dir这个方向，进不去就 走其他的
--                 该方向只能有一个房间，不能多个房间
add_alias('cross_try',function(p) --行走尝试某个方向 
                                  --1, 该方向一定name 和 当前方向不同才行
                                  --2, 进不去的房间只有一个，没有后续房间
								  
    local dir = p[-1]
	
	var.cross_try_roomname =curRoom.name or '' --当前房间name
	var.cross_try_dir = dir

--	add_trigger("crush_wait_2","^[> ]*\\S{1,2}正在【尝试进入有人房间】",function(p)
	add_trigger("cross_try_1", "系统回馈：R:Walking try", function(p)
	    del_timer('input')
		--var.migong = 0 --脱离迷宫
		var.wrong_way = 0
		local name_now =curRoom.name or ''
		local name_from = var.cross_try_roomname or 'none'
		
		if name_now == name_from then --房间名相同 行走失败
		    if name_from == 'aaaaaa' then --很多后续房间的特殊地点
			    del_trigger("cross_try_1")

			    exe('gps')
			else
			    del_trigger("cross_try_1")

			    --remove_cross_try_rooms(1) --删除一个后续房间
				
				if var.cross_try_dir and var.cross_try_dir == 'move stone' then --少林古洞有busy
				    check_busy(keepwalk)
				else
				    keepwalk() --继续走
				end
			
			end
		
		else -- 房间名称不同，行走成功
		    if var.cross_try_dir and var.cross_try_dir == 'move stone' then
				    check_busy(keepwalk)
			else
				    keepwalk() --继续走
			end
		end
	end)


	--exec(var.crush_wait_dir..";pro 你正在【尝试进入有人房间】")
	local dir = string.gsub(var.cross_try_dir,'|',';')
	--var.migong = 1 --假设进入迷宫
	exe(dir)
	exe("response R:Walking try")

end)

function remove_cross_try_rooms(num)
    local num = num or 1  --目前考虑一层房间
	if num == 1 then
	    local path = walk.route or ''
		if path ~= '' then
		   if string.find(path,';') then
               local dir = string.match(path,'^(.-);') or ''
			   
			   if string.find(dir,'busy') then
			       path = string.match(path,'^.-;.-;(.+)$') or '' --先处理一下后续 路径问题，try 只有只有一个room的话 删除第一个路径即可，表示没进去  
				   walk.route = path
			   else			   
				   path = string.match(path,'^.-;(.+)$') or ''--先处理一下后续 路径问题，try 只有只有一个room的话 删除第一个路径即可，表示没进去  
				   walk.route = path
			   end
		   else
		       walk.route = ''
		   end 
		end
		
		
		if var.path_rooms ~= nil and var.path_rooms[2] then
			var.follow_room = var.path_rooms[2]
			table.remove(var.path_rooms,1)
			table.remove(var.path_rooms,1)

		end
		
	else 
	--剩下多个房间，情况复杂，不要这么写
	
	
	end
	   	

end



add_alias('cross_busy',function() --行走busy
    check_busy(keepwalk)
end)


add_alias('cross_delay',function(p) --行走延时等待
    local delay = p[1] or '0'
    delay = tonumber(delay) or 0

    if delay == 0 then
	    keepwalk()
	else
	    walk_wait(delay, function()
            keepwalk()
		end)
	end
end)

--3,cross_neili 行走等待内力足够
add_alias('cross_neili',function() --行走内力不够

    -- 至少内力要1000
    if (gmcp.status.neili > 1000) then 
        keepwalk()
        return
    end

    -- 这里, 打坐max恢复内力
    -- 你现在内力接近圆满状态。
    -- 你运功完毕，深深吸了口气，站了起来。

    add_trigger('cross.neili.recover','^[> ]*(你现在内力接近圆满状态。|你运功完毕，深深吸了口气，站了起来。)',function()
        del_trigger('cross_neili')
        exe("yun recover")  
        walk_wait(1, function()
            keepwalk()
        end)
        keepwalk()
    end)
    exe("yun recover;dazuo max")
end)

-- 重新写个cross_repeat, 用GMCP信息确认是否成功, 减少发送命令
-- 这里的trigger()用了新的分组方式, 简易代码编写.
add_alias('cross_repeat',function(p) 
	local repeat_dir = p[-1]
	add_trigger("cross.repeat.fail","^[> ]*GMCP.Move.*false",function(p)
		walk_wait(1.1,function()
			exe(repeat_dir)
		end)
	end)
	add_trigger("cross.repeat.succ","^[> ]*GMCP.Move.*true",function(p)
		--printf(">>>  cross_repeat success  <<<")
		del_trigger("cross.repeat")
		keepwalk()
	end)

    add_trigger("cross.repeat.wrong", "(这个方向没有出路。|什么？)", function()
        -- 这里, 路线错了, 重新定位. 
		del_trigger("cross.repeat")
        del_timer("walk_wait")
        walk.wrong = 1
        exe("response R:walking check")
    end)

	exe(repeat_dir)

end)


add_alias('cross_che',function(p)  -- 坐马车
    local tocity = p[-1]
   
	add_trigger("cross.che.1","^[> ]*你身上没有车资.*车夫拒绝开车。",function() --没钱

    end)
	add_trigger("cross.che.2","^[> ]*你登上了一辆马车",function() 
        --exe("yun recover;dazuo max")
    end)
	add_trigger("cross.che.3","^[> ]*.{0,2}大车停稳了下来，你可以下车",function() 
		exe("halt;yun recover;xia")
	end)

    add_trigger("cross.che.4","^[> ]*(\\S+)不是已经到了吗",function()
        del_trigger("cross.che")
        exe("halt;yun recover;xia")
		keepwalk()
	end)

	add_trigger("cross.che.5","^[> ]*.{0,2}到达了目的地(\\S+)，你从马车上走了下来",function()
        del_trigger("cross.che")
		keepwalk()
	end)       

    add_trigger("cross.che.6","^[> ]*看来你的目的地已经到了，下车就是了。",function()
        del_trigger("cross.che")
		exe("halt;yun recover;xia")
        keepwalk()
	end)       

    exe("gu che;qu "..tocity)

end)

-- 广州 <-> 潮州
add_alias("cross_che_cz2gz", function()
	--exe("#echo --- cross_cz2gz ---")
	exe("sw;nw;w;wu;w;nw;wd;sw;wu;sw;eu;s;wu;sw;sd;sw;wd;sw;w;keepwalk")
end)

add_alias("cross_che_gz2cz", function()
	exe("e;ne;eu;ne;nu;ne;ed;n;wd;ne;ed;ne;eu;se;e;ed;e;se;ne;keepwalk")
end)


-- 能ride的渡江处理
add_alias("cross_ride",function(p)  
    local ride_dir = p[1] or ''
																																																						                                                               
	add_trigger("cross.ride.1","^[> ]*(江中无处借力，你把体内真气催发至极限。|灵江东岸 - |灵江西岸 - |快到对岸之际，你已力竭，落在水中，溅起一大团水花。|你在羊皮筏子顶上轻轻一点，继续借力向岸边纵去。|慢慢地你终于又有了知觉....|你在小船顶上轻轻一点，继续借力向岸边纵去。|你朝船夫挥了挥手便跨上岸去。|你沿着踏板走了上去。|小舟终于划到近岸，你从船上走了出来。|不一会儿就到了神龙岛，你纵身跃上码头。|不一会儿就到了天津塘沽口，你走上码头。|你从小船上跳了下来|洋河南渡口 - |洋河北渡口 - )",function()
		--printf("[cross_ride] cp2")
		del_trigger("cross.ride")	
		check_busy(keepwalk)	

	end)

	add_trigger("cross.ride.2","^[> ]*(你跳上了.*向.*划去。|你纵身而起，向.*跃去……)",function()
	end)

    add_trigger("cross.ride.zong", "(就凭你的纵跃能力也想|崎头洋实不是人力所能直接纵跃而过的)", function()

		if ride_dir == 'west' or ride_dir == 'w' then
			exe("ride west")
		elseif ride_dir == 'north' or ride_dir == 'n' then
			exe("ride north")	
		else
			exe('ride')			
		end
		--printf("[cross_ride] cp4")
	end)

	--printf("[cross_ride] cp1")

	if ride_dir == 'west' or ride_dir == 'w' then
		exe("zong west")
	elseif ride_dir == 'north' or ride_dir == 'n' then
		exe("zong north")	
	else
		exe('zong')			
	end
			
end)


-- 过江处理, 默认有行旅通且资金够

can_not_leap = 0;

function leap_river()
	add_trigger("leap_river_oneShot", "经离岸边很近了，你长吸一口气，跳上了岸。", function()
        can_not_leap = 0
		check_busy(keepwalk)
	end)

    add_trigger("leap_river_error_oneShot", "带人渡江？你是不是太高估自己了？", function()
        can_not_leap = 1
        exe("cross_river")
    end)


	exe("leap river")
end

-- 带人渡江？你是不是太高估自己了？


-- function cross_river_boat()
-- 	add_trigger("cross.river.boat.1","艄公一把拉住你，你还没付钱呢？",function()


--     end)

-- 	add_trigger("cross.river.boat.2", "艄公要继续做生意了，所有人被赶下了渡船。",function()
-- 		del_trigger("cross.river")
-- 		exe("halt;yun recover;keepwalk")
--     end)
-- 	add_trigger("cross.river.boat.3", "艄公说“到啦，上岸吧”，",function()
-- 		del_trigger("cross.river")
-- 		exe("halt;out;yun recover;keepwalk")
-- 	end)

-- 	-- 这里, 也验证一下是否上船了...
-- 	add_trigger("cross.river.boat.wrong","^[> ]*GMCP.Move.*false",function(p)
-- 		del_trigger("cross.river")
-- 		printf("$HIR$>>> 上船失败, 重新喊船 <<<$NOR$")
-- 		exe("cross_river")
-- 	end)

-- 	add_trigger("cross.river.boat.move_oneShot","^[> ]*GMCP.Move.*true",function(p)
-- 		printf(">>> 成功上船, 等待渡江中... <<<")
-- 		del_trigger("cross.river.boat.wrong")
-- 	end)


--     exe("enter")
--     -- 这里, 是在船上的动作, 休息恢复内力
--     exe("yun recover;dazuo max")

-- end

function cross_river_boat()
    can_not_leap = 0

	add_trigger("cross.river.boat.1","艄公一把拉住你，你还没付钱呢？",function()


    end)

    add_trigger("cross.river.boat.4", "渡船发生了些问题，你被疏散到了这里。", function()
		del_trigger("cross.river")
        -- 这里, 可能还是原来的岸边, 重新定位一下. 
        walk.error = 1
		exe("halt;yun recover;response R:walking check")  
    end)

	add_trigger("cross.river.boat.2", "艄公要继续做生意了，所有人被赶下了渡船。",function()
		del_trigger("cross.river")
        -- 这里, 可能还是原来的岸边, 重新定位一下. 
        walk.error = 1
		exe("halt;yun recover;response R:walking check")
    end)
	add_trigger("cross.river.boat.3", "艄公说“到啦，上岸吧”，",function()
		del_trigger("cross.river")

		exe("halt;out;yun recover;keepwalk")
	end)

	-- 这里, 也验证一下是否上船了...
	add_trigger("cross.river.boat.wrong","^[> ]*什么？",function(p)
		del_trigger("cross.river")
		printf("$HIR$>>> 上船失败, 等3秒重新喊船 <<<$NOR$")
        walk_wait(3, function()
    		exe("cross_river")
        end)
	end)

	add_trigger("cross.river.boat.move_oneShot","^[> ]*你的行旅通上余额为",function(p)
		--printf(">>> 成功上船, 等待渡江中... <<<")
		del_trigger("cross.river.boat.wrong")
        -- 这里, 是在船上的动作, 休息恢复内力
        exe("yun recover;dazuo max")
	end)

    add_trigger("cross.river.boat.busy", "^[> ]*你正欲前行，忽觉后颈微微一凉，似有高手将你死死锁定！", function()
        walk_wait(1, function()
            exe("enter")
        end)
    end)


    exe("enter")
end

add_alias("cross_river", function()
    local boat_arrived = false
    local boat_entried = false

    add_trigger("cross.river.check_boat.busy", "^[> ]*你.*一声.*\n只听得江面上隐隐传来：“别急嘛，这儿正忙着呐", function()
        -- 内力够10万, 直接一苇渡江...
        if (gmcp.status.neili > 100000) and (can_not_leap == 0) then 
            del_trigger("cross.river")
            leap_river()
        else
            -- 这里, 没喊道, 等一秒继续喊.
            walk_wait(1, function()
                exe("yell boat;response R:cross river check boat")
            end)

        end
    end)

    add_trigger("cross.river.check_boat.1", "^[> ]*岸边一只渡船上的\\S+正等着你呢", function()
        boat_arrived = true
        del_trigger("cross.river")
        cross_river_boat()
    end)
    add_trigger("cross.river.check_boat.2","^[> ]*一叶扁舟缓缓地驶了过来",function()
        boat_arrived = true
        del_trigger("cross.river")
        cross_river_boat()
    end)	
   
    -- add_trigger("cross.river.check_boat.check","^[> ]*系统回馈：R:cross river check boat",function()
    --     if boat_arrived then
    --         -- 这里, 上船
    --         del_trigger("cross.river")
    --         cross_river_boat()
    --     else
    --         -- 内力够10万, 直接一苇渡江...
    --         if (gmcp.status.neili > 100000) then 
    --             del_trigger("cross.river")
    --             leap_river()
    --         else
    --             -- 这里, 没喊道, 等一秒继续喊.
    --             walk_wait(1, function()
    --                 exe("yell boat;response R:cross river check boat")
    --             end)

    --         end

    --     end

    -- end)	
    -- exe("yell boat;response R:cross river check boat")

    exe("yell boat")

end)


add_alias("cross_fly", function(p)
	local target = p[1];
	add_trigger("cross.fly.call_diao_oneShot", "^[> ]*白雕从远处飞了过来，降在地上。", function()
		add_trigger("cross.fly.to_target_oneShot", "^[> ]*白雕飞行了一段时间，把你带到了.*，径直飞回了天空。", function()
            del_trigger("cross.fly")
			exe("keepwalk")		
		end)
        walk.fly_takeoff  = 0   -- 正常起飞就清除掉
		exe(string.format("ride bai diao;fly %s;yh;rec", target))		
	end)

    add_trigger("cross.fly.call_diao_fail", "^[> ]*你不能在这里召唤白雕。", function()
        del_trigger("cross.fly")
        if rooms[walk.fly_takeoff] then
            printf("$HIR$>>> 召唤白雕失败, 设置当前位置 %s %s(%d)无法起飞后, 重新走 <<<$NOR$", rooms[walk.fly_takeoff].area, rooms[walk.fly_takeoff].name, walk.fly_takeoff)
            rooms[walk.fly_takeoff].outdoor = nil
            curRoom.id = walk.fly_takeoff
            exe("walk_set_go")
        end
    end)



	exe("say 雕儿")

end)

add_alias("cross_walk", function(p)
	local target = p[1];

	-- 你开始往处州府[瓯江南渡口]方向飞奔过去
	-- 你开始往义兴县方向飞奔而去……
	-- 你因为种种原因停了下来，可以用walk继续进行。

	add_trigger("cross_walk.pause", "^[> ]*你因为种种原因停了下来，可以用walk继续进行。", function(p)
		walk_wait(1, function()
			exe("walk")
		end)
	end)

	-- 你到达了处州府[瓯江南渡口]。
	add_trigger("cross_walk.end", "[> ]*(你到达了|这里是一座渡口，坐船过珠江就是佛山了。|这里位于老林边缘，往北走通往壮族山寨，往西过老林或者穿过盘龙峡都通往梧州。|从这里坐船过珠江就是广州府了。)", function(p)
		del_trigger("cross_walk")
		keepwalk()
	end)
	
	exe(string.format("walk %s", target))

end)



--[[
    "⛰⛰🌊💀🟩💀⛰🟩🟩🟩",
    "🟩🟩⛰🟩🟩🟩🟩⛰🟩🟩",
    "⛰⛰🟩🟩🟩⛰💀🟩⛰⛰",
    "🟩🟩🟩🟩🟩🟩⛰🟩💀⛰",
    "🟩🟩💀🌊⛰⛰🟩🟩🟩🟩",
    "⛰💀🟩🟩🟩⛰🟩🟩💀😉",
    "🟩⛰🟩⛰🟩🟩🟩🟩🟩🟩",
    "⛰💀🟩⛰⛰🟩🟩🟩⛰💀",
    "🟩🟩🟩🟩🟩🟩💀🟩🟩🌊",
    "🏁💀🟩🟩⛰🟩🟩🟩⛰⛰",


    这里没有任何明显的出口。
    
    🟨⛰🟨🟨🏁
    ⛰🟨🌊🟨🪓
    🟨🟨🟨🟨⛰
    🟨🟨🟨🪓🟨
    😉🟨⛰🟨⛰
以你目前的轻功造诣，最多可以连走2格。命令举例ne*2，或者e表示往东走。


]]

-- 表情迷宫自动通过 2025.6.16
-- 💀🟩⛰🏁😉🌊
-- 📍🪨  这2个被替换掉了, 也加到程序里

local function emoji_maze_check_line(str)
    str = trim(str)
    return str:match("^[📍🪨💀🟩🟨⛰🪓🏁😉🌊]*$") ~= nil
end



--以你目前的轻功造诣，最多可以连走2格。命令举例ne*2，或者e表示往东走。
add_trigger("cross.emoji_maze", "^[> ]*以你目前的轻功造诣，最多可以连走(.*)格。", function(p)
    local max_step = tonumber(p[1]) or 1;
    local line_count = 1
    -- 往上查找若干行
    line_end = 0
    local cur = ""
    
    local raw_maze = {}


    while line_end == 0 do
        cur = line[1+line_count]
        cur = trim(cur)
        if (emoji_maze_check_line(cur) == false) then
            line_end = 1;
            break;        
        end
        raw_maze[line_count] = cur
        --Printf("line %d: %s", line_count, cur)
        line_count = line_count + 1
    end


    -- 替代 utf8.codes() 的迭代器（返回位置和字符）
    function utf8codes(s)
        local i = 1
        local n = #s
        return function()
            if i > n then return nil end
            local c = s:byte(i)

            local len = 1
            if c >= 0xF0 then len = 4
            elseif c >= 0xE0 then len = 3
            elseif c >= 0xC0 then len = 2
            end

            local char = s:sub(i, i + len - 1)
            i = i + len
            return i - len, char
        end
    end

    -- 构建 maze[y][x]
    local maze = {}
    local maze_height = #raw_maze
    local maze_width = 0
    for row = 1, #raw_maze do
        maze[maze_height + 1 - row] = {}  -- 把第1行放到maze[10]，第2行放到maze[9]，以此类推
        local col = 1
        for _, ch in utf8codes(raw_maze[row]) do
            maze[maze_height + 1 - row][col] = ch
            col = col + 1
        end
        if col - 1 > maze_width then
            maze_width = col - 1
        end
    end

    -- 定义方向及偏移
    local directions = {
        n  = {-1,  0}, ne = {-1,  1}, e  = { 0,  1}, se = { 1,  1},
        s  = { 1,  0}, sw = { 1, -1}, w  = { 0, -1}, nw = {-1, -1}
    }

    -- 判断是否能走  📍
    local function is_valid(x, y)
        return x >= 1 and x <= maze_width and y >= 1 and y <= maze_height
        and (maze[y][x] == "🟩" or maze[y][x] == "🏁" or maze[y][x] == "🟨" or maze[y][x] == "📍")
    end

    -- Printf("迷宫大小: %d行 x %d列, 最多连走%d格", maze_height, maze_width, max_step)

    -- -- 显示一下迷宫
    -- for y = 1, maze_height do
    --     local line_str = ""
    --     for x = 1, maze_width do
    --         line_str = line_str .. (maze[y][x] or " ")
    --     end
    --     Printf("%s", line_str)
    -- end

    --
    -- 查找起点😉
    local function find_start()
        for y = 1, maze_height do
            for x = 1, maze_width do
                if maze[y][x] == "😉" then
                    -- Printf("起点位置: (%d, %d)", x, y)
                    return x, y
                end
            end
        end
    end

    -- 广度优先搜索路径
    local function bfs()
        local sx, sy = find_start()
        local queue = { {sx, sy, {}} }
        local visited = {}
        visited[sy .. "," .. sx] = true

        while #queue > 0 do
            local node = table.remove(queue, 1)
            local x, y, path = node[1], node[2], node[3]

            for dir, offset in pairs(directions) do
                for step = 1, max_step do
                    local nx = x + offset[2] * step
                    local ny = y + offset[1] * step
                    local key = ny .. "," .. nx
                    if is_valid(nx, ny) and not visited[key] then
                        local new_path = {}
                        for i = 1, #path do new_path[i] = path[i] end

                        local step_str = step == 1 and dir or (dir .. "*"..step)
                        table.insert(new_path, step_str)

                        if maze[ny][nx] == "🏁" then
                            return new_path
                        end
                        visited[key] = true
                        table.insert(queue, {nx, ny, new_path})
                    end
                end
            end
        end
        return nil
    end

    -- 执行搜索
    local result = bfs()
    if result then
        close_trigger("cross.emoji_maze")
        print("路径：" .. table.concat(result, ";"))
        exe(table.concat(result, ";"))
        --keepwalk()
    else
        print("没有找到路径。")
    end

end)
close_trigger("cross.emoji_maze")

add_alias("cross_emoji_maze", function()
    open_trigger("cross.emoji_maze")

    add_trigger("cross.emoji_maze_dunhuang.enter_oneShot", "^[> ]*你走出了.*，来到了", function()
        printf("[cross_emoji_maze_dunhuang] 通过表情迷宫成功")
        keepwalk()
    end)

    exe("enter")
end)

add_alias("cross_ssb_guolin_out", function(p)
	local target_room = "后山"
	if p[1] == "south" then
		target_room = "大道"
	end
	
	add_trigger("cross.ssb.check", "系统回馈：R:ssb check", function()
		if (curRoom.name == "后山") then
			if (target_room == "后山") then 
				del_trigger("cross.ssb.check")
				keepwalk()
			else
				walk_wait(1, function()
					exe("s;e;response R:ssb check")
				end)
			end
			return
		end

		if (curRoom.name == "大道") then
			if (target_room == "大道") then 
				del_trigger("cross.ssb.check")
				keepwalk()
			else
				walk_wait(1, function()
					exe("n;e;response R:ssb check")
				end)
			end
			return
		end

		-- 这里, 还在里面
		walk_wait(1, function()
			exe("e;s;response R:ssb check")
		end)

	end)

	exe("e;s;response R:ssb check")

end)


add_alias("cross_breakin", function(p)
    add_trigger("cross.breakin_oneShot", "你真的要闯进去", function()
        exe("breakin;keepwalk");
    end)
    exe(string.format("%s", p[-1]))
end)


add_alias("cross_banghui_mishi", function(p)
    add_trigger("cross.banghui_mishi_oneShot", "这里.*的出口有 (.*)。", function(p)
        exe(string.format("%s;abusy keepwalk", p[1]))
    end)
    exe("unlock door;look")
end)


add_alias("cross_climb_wlsyd",function() -- 无量山崖洞
    add_trigger("cross.climb_wlsyd.1","^[> ]*你终于爬到崖洞中", function()
        add_trigger("cross.climb_wlsyd.2", "^[> ]*崖洞 -", function()
            del_trigger("cross.climb_wlsyd")
            walk_wait(1, keepwalk)
        end)
    end)
    exe("climb")
	
end)

--~~~~~~~~~~~~~~~~--
--  灵鹫宫
--~~~~~~~~~~~~~~~~--
add_alias("crossljg",function()

    add_trigger("cross.ljg.1","^[> ]*你终于来到了对面，心里的石头终于落地。",function()
        add_trigger("cross.ljg.2", "^[> ]*(仙愁门 - |百丈涧 - )", function()
            del_trigger("cross.ljg")
            walk_wait(1, keepwalk)
        end)
        add_trigger("cross.ljg.3", "^[> ]*┌.*仙愁门.*┐", function()
            del_trigger("cross.ljg")
            walk_wait(1, keepwalk)
        end)
        add_trigger("cross.ljg.4", "^[> ]*┌.*百丈涧.*┐", function()
            del_trigger("cross.ljg")
            walk_wait(1, keepwalk)
        end)
    end)
    exe("zou tiesuo")	
end)


-- 在野外迷宫里面, 用这个走出迷宫.
add_alias("cross_leave_maze", function(p)
    local lua_cross_maze_node_cur = {}
    local lua_cross_maze_node_next = {}
    local lua_cross_maze_exits = {}
    local lua_cross_maze_rev = ""
    local lua_cross_maze_step = 0
    local lua_cross_maze_path = ""

    add_trigger('cross.leave_maze','系统回馈：R:leave maze look',function(p)

        --printf("Room: %s, exit: %s", curRoom.name, curRoom.exit )

        -- 先看看是不是出了maze
        if not string.find(curRoom.desc, "人迹罕至，也不知道你怎么会来到这里的。") then
            del_trigger("cross.leave_maze")
            printf("$HIG$>>> 走出迷宫! <<<$NOR$")
            walk_after_reloction();
            return
        end

        -- 出口方向加入next表格
        for dir in string.gmatch(curRoom.exit, "[^;%s]+") do
            local path = dir;
            if (lua_cross_maze_path ~= "") then
                path = lua_cross_maze_path .. ";" .. dir
            end

            path = simplify_path(path)
            -- 如果path 比lua_cross_maze_path短, 则不加入到next表格
            if (string.len(path) > string.len(lua_cross_maze_path)) then
                table.insert(lua_cross_maze_node_next, path)
                --printf("  >>>加入节点路径: %s", path)
            else 
                --printf("  >>>忽略方向%s", dir)
            end
        end


        -- 如果走cur表里剩下的, 如果为空, 则把next表内容放到cur表里面.
        local target_path = table.remove(lua_cross_maze_node_cur)
        if (target_path == nil) then
            -- 把next表内容放到cur表里面.
            lua_cross_maze_node_cur = lua_cross_maze_node_next
            lua_cross_maze_node_next = {}
            target_path = table.remove(lua_cross_maze_node_cur)
            if (target_path == nil) then
                printf("$HIR$cur表已空, next表也空了, 走不动了$NOR$")
                del_trigger("cross.leave_maze")
                exe("res R:leave maze look end")
                return
            end
            --printf("  >>>cur表已空, 把next表内容放到cur表, cur表路径: %s", target_path)
        end

        -- 计算出去target的命令.
        lua_cross_maze_step = lua_cross_maze_step + 1
        --printf("  $HIM$>>>第%d步, 要去的路径: %s $NOR$", lua_cross_maze_step, target_path)

        local rev = reverse_path(lua_cross_maze_path)
        local cmd = target_path
        if (rev ~= "") then
            cmd = rev .. ";" .. target_path
        end
        cmd = simplify_path(cmd)
        cmd = pkuxkx_path_process(cmd)
        --printf("  >>>计算出去target的命令: %s", cmd)
        lua_cross_maze_path = target_path
        walk_wait(0.2, function()
            -- 每走一步, 等待0.2秒
            exe(cmd)
            exe("look;res R:leave maze look")
        end)
    end)

    exe("look;res R:leave maze look")

end)


-- 你费了九牛二虎之力，终于爬到了谷底！
add_alias("cross_wmg_climb", function(p)
    add_trigger("cross.wmg.climb_oneShot", "^[> ]*(你费了九牛二虎之力，终于爬到了谷底！|你轻轻松松地爬了上来。)", function()
        keepwalk()
    end)

    exe(string.format("climb %s",p[1]))
end)


add_alias("cross_jkf", function(p)
    local cross_jkf_move = ""
    add_trigger("cross.jkf.success", "^[> ]*GMCP.Move.*true", function()
        del_trigger("cross.jkf")
        keepwalk()
    end)

	add_trigger("cross.repeat.block","^[> ]*都统制府侍卫拦住了你的去路。",function(p)
        exe("ask shiwei about 通传");
        walk_wait(2, function()
            exe(cross_jkf_move)
        end)
    end)
    cross_jkf_move = p[1]
    exe(string.format("%s",p[1]))
end)