gtf = gtf or {}
gtf.fliter = ""
gtf.trigger_list = {}
gtf.delay = 100  --200 		-- 200ms后走下一步

function walk_set_inc_range(range) -- set扩展range步数内的所有房间.

	local pool = {}  -- 未处理的房间
	local poolDone = {}  -- 计算过权重的房间.
	local poolResult = {}

	range = tonumber(range) or 0

 	local maxStep = range
	local minStep = 10000000
	local minRoom = -1
	local Finish = 0
	local path = ''                       --路径
	local path_rooms = ''                 --本路径 路过房间
	local destStr = ''
	local toid = 0
	local startTime = os.clock()
	local totalRoom = 0
	local foundRoom = 0


	local name, area, id;

    for id, _ in pairs(walk.target_set) do
        if rooms[id]then 
            pool[id] = { ["id"] = id, ["from"] = -1, ["dir"] = '', ["step"] = 0}
            poolDone[id] = id
        end        
    end

	repeat 
		Finish = 0
		addRoom = 0

		-- 先找到一个最小step的房间, 进行处理, 广度优先. 
		minStep = 10000000
		minRoom = -1

		for i, part in pairs (pool) do 
			if (part.step < maxStep)  then
				if part.step < minStep then
					minStep = part.step
					minRoom =  part.id
				end
			end
		end

		if minRoom == -1 then
			Finish = 1
			break;
		end

		local part = pool[minRoom]

		-- 移出pool
		-- 这里, 为了处理原地到原地, 游戏需要离开一下再回来, 所以, 这里把开始的房间, 不放到已经处理过的房间里面. 
		if minCost ~= 0 then
			poolDone[minRoom] = pool[minRoom]
		end 

		pool[minRoom] = nil;

		--print(string.format('[处理房间] id: %d, %s %s from: %d, step: %d', part.id, rooms[part.id].area, rooms[part.id].name, part.from, part.step))
		-- 这里, 添加这个房间所有有效出口进来. 

		totalRoom = totalRoom + 1
		if rooms[part.id] then --存在这个房间
			if next(rooms[part.id].exits) ~= nil then --这个房间存在出口

				for dir, dest in pairs(rooms[part.id].exits) do	
                    --printf(" [出口] %s, %d", dir, dest)
					if dir ~= "" and dest ~= fromid and rooms[dest] and (rooms[dest].cost < 10000) then -- 房间出口不是空白，指向路径不是来的路，出口dest房间确实存在, 且房间可以进入
                        local skip = 0
                        if string.find(dir,"cross_che") then 
                            --坐车出发的,  不走
                            skip = 1
                        end 
                        if string.find(dir,"cross_river") then 
                            --过江河的,  不走
                            skip = 1
                        end 
                        if string.find(dir,"cross_fly") then 
                            --飞行的,  不走
                            skip = 1
                        end 
                        if string.find(dir,"cross_walk") then 
                            --飞行的,  不走
                            skip = 1
                        end 
                        if string.find(dir,"enter jianxinju") then 
                            --剑心居,  不走
                            skip = 1
                        end 
						if poolDone[dest] then 
                            -- 已经走过了. 
                            skip = 1
                        end
						if skip == 0 then 
							pool[dest] = { ["id"] = dest, ["from"] = part.id, ["dir"] = dir, ["step"] = minStep + 1}
							foundRoom = foundRoom + 1
							poolResult[dest] = rooms[dest].name
                            poolDone[dest] = dest -- 添加到已处理过的房间
                            walk.target_set[dest] = rooms[dest].name
							--printf("  [添加房间] id: %d, %s %s, step: %d", dest, rooms[dest].area, rooms[dest].name, pool[dest].step)
						end
					end
				end
			end
		end
	until  (Finish == 1) or (totalRoom > 100000)

	-- local count = 0;
	-- for id, room in pairs(poolResult) do
	-- 	count = count + 1
	-- 	printf("[添加房间] %3d, id:%d %s", count, id, room)
	-- end
    --printf("[lua] 扩展范围 %d 步, 共找到 %d 个房间.", range, foundRoom)
	return poolResult, foundRoom
end

-- 参数 gtf <filter> <area> <room> <range>
add_alias("gf", function(p)

	if p[-1] ~= "again" then 

		local range = 0
		local filter = p[1]
		local target = p[2]
		local targetStr = p[2]
		if (p[2] == "") then 
			printf("$HIG$gf命令使用说明:$NOR$")
			printf("    gf <指定内容> 明州 北大街 2    -> 在明州北大街及附近2步的范围内寻找<指定内容>")
			printf("    gf <指定内容> 明州 北大街      -> 在明州北大街范围内寻找<指定内容>")
			printf("    gf <指定内容> 明州 2           -> 在明州及附近2步的范围内寻找<指定内容>")
			printf("    gf <指定内容> 明州             -> 在明州范围内寻找<指定内容>")
			printf("    gf <指定内容> 2                -> 在当前位置附近2步的范围内寻找<指定内容>")
			printf("    gf <指定内容> set              -> 在已经设定的范围内寻找<指定内容>")
			printf("    gf again                	   -> 找到一个后, 继续寻找下一个")
			printf("")
			return
		elseif (p[2] == "set") then 
			-- 在已经设定的范围内寻找,  用target_add添加区域
			targetStr = "已设定"		
			target = "set"	
		elseif (p[4] ~= "") then
			range = tonumber(p[4])
			if range == nil then 
				printf("$HIR$>>> 扩展范围必须为数字, 或者不输入 <<<$NOR$")
				return 
			end
			if (p[3] ~= "*") then 
				target = string.format("%s %s", p[2], p[3])
				targetStr = target
			end
		elseif p[3] ~= "" then 
			range = tonumber(p[3])
			if range == nil then 
				range = 0
				target = string.format("%s %s", p[2], p[3])
				targetStr = target
			end        
		else
			local rr = tonumber(p[2])
			if (rr ~= nil) then 
				-- 第二个参数是数字, 表示在当前位置搜索
				range = rr
				if (curRoom.id == 0) then 
					printf("$HIR$>>> 当前位置不确定 <<<$NOR$")
					return
				else 
					target = curRoom.id
					targetStr = "当前位置"
				end
			else
				range = 0
				target = p[2]
				targetStr = target
			end
		end

		if range == 0 then 
			printf(">>> 在 $HIG$%s$NOR$ 的范围内搜索 $HIY$%s$NOR$ <<<", targetStr, filter)
		else
			printf(">>> 在 $HIG$%s$NOR$ 及附近 $HIM$%d$NOR$ 步的范围内搜索 $HIY$%s$NOR$ <<<", targetStr, range, filter)
		end

		-- 设置范围
		if target == "set" then 
			-- 这里, 直接使用已经设置好的集合

			walk.last_cmd = "" -- 清上次的命令.
		else

			walk.target_set = {}
			walk.last_cmd = "" -- 清上次的命令.

			target_set(target)
			if walk.target_set["start"] == nil then
				printf("没有找到对应的地点.")
				return  -- 没有找到指定的房间.
			end

			if (range > 0) then 
				walk_set_inc_range(range)
			end

		end

		-- -- 这里, 测试代码, 显示一下集合的内容
		-- for id, name in pairs(walk.target_set) do
		-- 	if (id ~= "start") then 
		-- 		printf("  %5d %s %s", id, rooms[id].area, name)
		-- 	end
		-- end

		-- 为了方便用, 查找内容里面的空格, 用"_"代替, 就不会影响参数顺序
		gtf.filter = string.gsub(filter, '_', ' ')
		gtf.trigger_list = {}
	else
		-- 继续寻找
		local count = 0
		for id, room in pairs(walk.target_set) do
			if id ~= "start" then 
				count = count + 1
			end
		end

		if count == 0 then 
			printf("已经没有剩余的房间去寻找了.")
			return;
		end
	end




	add_trigger('gtf.finish', '系统回馈：R:walking done', function (p) 
		del_trigger('gtf')
		printf("[lua] 遍历寻找完成.")
		printf("$HIR$系统回馈：R:gf fail$NOR$")
	end)	

	add_trigger('gtf.move', '系统回馈：R:walking finish', function (p) 
		-- 这里, 没有寻找内容的触发, 继续.

		if (gtf.delay == 0) then
			exe("walk_set_go");
		else
			printf("... 等 %d 毫秒再走 ...", gtf.delay)
			walk_wait(gtf.delay /1000, function()
				exe("walk_set_go");
			end)
		end
	end)	

	add_trigger('gtf.fail', '系统回馈：R:walking fail', function (p) 
		-- 这里, 有进不去的房间, 跳过

		printf("[lua] $HIR$房间 %s(%d)进不去, 跳过.$NOR$", walk.targetRoomName, walk.targetRoomID)
        exe("walk_set_go");
    end)	

	add_trigger('gtf.find', gtf.filter, function (p) 
		-- 这里, 触发了
		-- 这里, 看一下触发的行内容, 是否触发过, 触发过的不要再触发.
		local trigger_line = trim(line[1])

		for _, str in pairs(gtf.trigger_list) do
			if (str == trigger_line) then
				return;
			end
		end

		table.insert(gtf.trigger_list, trigger_line)

		del_trigger('gtf')
		-- 停止后面的行走动作
	    
		-- close_trigger("walk")
	    -- del_timer("walk_wait")
	    -- del_trigger('cross.maze_enter_boat')


		local hit_line = line[1]
		
		printf("[lua] 找到目标! 触发行: %s <end>", hit_line)

		if curRoom.id == 0 then 
		    --exe("response gtf find id:0, 未跟随")
			--系统回馈：R:gf found, id:zzz
			-- 这里还没有抓到curRoom.id, 用targetRoomID代替
		    exe(string.format("response R:gf found id:%d, 未跟随", walk.targetRoomID))

		else
			--exe(string.format("response gtf find id:%d, %s", curRoom.id, curRoom.name))
		    exe(string.format("response R:gf found id:%d, %s", curRoom.id, curRoom.name))
		end
	end)	
	
	exe("walk_set_go")

end)

-- 兼容旧版本
add_alias("gtfd", function(p)
	gtf.delay = tonumber(p[1]) 
	printf("[lua] 设置gtf每步中的等待时间为 %d 毫秒.", gtf.delay)
end)

add_alias("gtrd", function(p)
    -- 和gtfd一样的功能
end)

-- 兼容旧版gtf命令
add_alias("gtf", function(p)

	-- 重新整理一下顺序
	if p[2] == "" then 
		exe("gf")
	elseif p[3] == "" then 
		exe(string.format("gf %s %s", p[2], p[1]))
	else 
		exe(string.format("gf %s %s %s", p[3], p[1], p[2]))
	end

end)

-- 兼容旧版gtrf命令
add_alias("gtrf", function(p)
	-- 重新整理一下顺序

	if p[1] == "" or p[2] == ""then 
		exe("gf")
	else 
		exe(string.format("gf %s %s", p[2], p[1]))
	end

end)
