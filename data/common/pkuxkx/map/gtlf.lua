gtlf = {}
gtlf.delay = 100 --200    -- 看物品前的延时
gtlf.trigger_list = {}      -- 触发的物品名称+ID
gtlf.look_id = ""
gtlf.foundName = ""
gtlf.foundID = ""
gtlf.trigger_line = ""


-- 参数 glf <filter> <area> <room> <range>
add_alias("glf", function(p)

	local look_list = {}	-- 保存look的id和名称

	if p[-1] ~= "again" then 

		local range = 0
		local filter = p[1]
		local target = p[2]
		local targetStr = p[2]
		if (p[2] == "") then 
			printf("$HIG$glf命令使用说明:$NOR$")
			printf("    glf <指定内容> 明州 北大街 2    -> 在明州北大街及附近2步的范围内看物品寻找<指定内容>")
			printf("    glf <指定内容> 明州 北大街      -> 在明州北大街范围内看物品寻找<指定内容>")
			printf("    gtf <指定内容> 明州 2           -> 在明州及附近2步的范围内看物品寻找<指定内容>")
			printf("    gtf <指定内容> 明州             -> 在明州范围内看物品寻找<指定内容>")
			printf("    gtf <指定内容> 2                -> 在当前位置附近2步的范围内看物品寻找<指定内容>")
			printf("    gtf again                	    -> 找到一个后, 继续寻找下一个")
			printf("")

			return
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
			Printf(">>> 在 $HIG$%s$NOR$ 的范围内看物品搜索 $HIY$%s$NOR$ <<<", targetStr, filter)
		else
			Printf(">>> 在 $HIG$%s$NOR$ 及附近 $HIM$%d$NOR$ 步的范围内看物品搜索 $HIY$%s$NOR$ <<<", targetStr, range, filter)
		end

		-- 设置范围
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

		-- -- 这里, 测试代码, 显示一下集合的内容
		-- for id, name in pairs(walk.target_set) do
		-- 	if (id ~= "start") then 
		-- 		printf("  %5d %s %s", id, rooms[id].area, name)
		-- 	end
		-- end

		-- 为了方便用, 查找内容里面的空格, 用"_"代替, 就不会影响参数顺序
		gtlf.filter = string.gsub(filter, '_', ' ')
		gtlf.trigger_list = {}
        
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

    gtlf.foundID = ""
    gtlf.foundName = ""


	add_trigger('gtlf.finish', '系统回馈：R:walking done', function (p) 
		del_trigger('gtlf')
		printf("[lua] 遍历寻找完成.")
		printf("$HIR$系统回馈：R:glf fail$NOR$")
	end)	

	add_trigger('gtlf.move', '系统回馈：R:walking finish', function (p) 

        local cmd = ""

		look_list = {}

        for name, id in pairs(curRoom.objs) do
            --printf(">>>>item %s(%s)", name, id)
            if valid_item_to_look(name, id) then 
				look_list[id] = name
                cmd = string.format("%sresponse R:lookitem %s;look %s;", cmd,  id, id)
            end
        end

        cmd = cmd .. "response R:lookroom done"
        gtlf.foundName = ""
        gtlf.foundID = ""
        open_trigger("gtlf.look")

        exe(cmd)
	end)	

	add_trigger('gtlf.fail', '系统回馈：R:walking fail', function (p) 
		-- 这里, 有进不去的房间, 跳过

		printf("[lua] $HIR$房间 %s(%d)进不去, 跳过.$NOR$", walk.targetRoomName, walk.targetRoomID)
        exe("walk_set_go");
    end)	

	add_trigger('gtlf.look.find', gtlf.filter, function (p) 
		-- 这里, 触发了
		-- 这里, 看一下触发的行内容, 是否触发过, 触发过的不要再触发.

		local trigger_line = string.format("%s %s", curRoom.name, gtlf.look_id)

		for _, str in pairs(gtlf.trigger_list) do
			if (str == trigger_line) then
				return;
			end
		end

        gtlf.foundID = gtlf.look_id
        gtlf.foundName = curRoom.objs[gtlf.foundID]
        gtlf.trigger_line = trim(rawline[1])

		table.insert(gtlf.trigger_list, trigger_line)


	end)	
	
    add_trigger('gtlf.look.id', "系统回馈：R:lookitem (.*)", function(p)
        gtlf.look_id = p[1]
    end)

    add_trigger('gtlf.look.finish', "系统回馈：R:lookroom done", function(p)
        if gtlf.foundID == "" then 
            -- 继续走
            printf("这个房间没有, 继续走...")
            close_trigger("gtlf.look")
            if (gtlf.delay == 0) then
                exe("walk_set_go");
            else
                printf("... 等 %d 毫秒再走 ...", gtlf.delay)
                walk_wait(gtlf.delay /1000, function()
                    exe("walk_set_go");
                end)
            end
            return
        end

        -- 这里, 找到了. 
		del_trigger('gtlf')	
		printf("[lua] 找到目标! 观察ID:%s, %s, 触发行: %s", gtlf.foundID, look_list[gtlf.foundID], gtlf.trigger_line or '')
		printf("$HIG$系统回馈：R:glf found$NOR$")
    end)

    close_trigger('gtlf.look')
	exe("walk_set_go")

end)

-- 兼容旧版代码
add_alias("gtld", function(p)

	gtlf.delay = tonumber(p[1]) 
	printf("[lua] 设置gtlf每步中的等待时间为 %d 毫秒.", gtlf.delay)

end)

-- 兼容旧版gtlf命令
add_alias("gtlf", function(p)

	-- 重新整理一下顺序
	if p[2] == "" then 
		exe("glf")
	elseif p[3] == "" then 
		exe(string.format("glf %s %s", p[2], p[1]))
	else 
		exe(string.format("glf %s %s %s", p[3], p[1], p[2]))
	end

end)
