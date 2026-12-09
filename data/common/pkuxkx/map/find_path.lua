--[[
    寻路算法及相关
]]


local MinHeap = {}
MinHeap.__index = MinHeap

function MinHeap.new()
    return setmetatable({ heap = {} }, MinHeap)
end

function MinHeap:push(node)
    table.insert(self.heap, node)
    local idx = #self.heap
    while idx > 1 do
        local parent = math.floor(idx / 2)
        if self.heap[idx].cost < self.heap[parent].cost then
            self.heap[idx], self.heap[parent] = self.heap[parent], self.heap[idx]
            idx = parent
        else break end
    end
end

function MinHeap:pop()
    if #self.heap == 0 then return nil end
    local root = self.heap[1]
    self.heap[1] = self.heap[#self.heap]
    table.remove(self.heap)
    local idx, size = 1, #self.heap
    while true do
        local left, right, smallest = idx * 2, idx * 2 + 1, idx
        if left <= size and self.heap[left].cost < self.heap[smallest].cost then smallest = left end
        if right <= size and self.heap[right].cost < self.heap[smallest].cost then smallest = right end
        if smallest ~= idx then
            self.heap[idx], self.heap[smallest] = self.heap[smallest], self.heap[idx]
            idx = smallest
        else break end
    end
    return root
end


function path_get_cross_cost(dir)
	local dircost = 0

	if string.find(dir,"cross_fly") then 
		dircost = 48        -- 飞行
	end 

    if string.find(dir,"cross_che") then 
		dircost = 600		--没标记的大车, 都是600等级.
	end 

	if string.find(dir,"cross_che_gz2cz") then 
		dircost = 19		-- 算19步
	end 
	if string.find(dir,"cross_che_cz2gz") then 
		dircost = 19 		-- 算19步
	end 

    if string.find(dir,"cross_che_btyz") then 
		dircost = 1 		-- 白驼山回扬州, 1
	end 

    if string.find(dir,"cross_repeat ") then 
		dircost = 60		--没标记的repeat地点, 都是设置5秒才能过.
	end 
	if string.find(dir,"cross_repeat xiaolu") then 
		dircost = 6        -- 括苍山 小路
	end 
	if string.find(dir,"cross_repeat tong") then 
		dircost = 6        -- 括苍山 观音洞
	end 

	if string.find(dir,"cross_river") then 
		dircost = 15*6		--没标记的黄河渡口, 都是15秒
	end 
	if string.find(dir,"cross_ride") then 
		dircost = 2*6		--没标记的小渡口, 都是2秒
	end 
	if string.find(dir,"cross_busy") then 
		dircost = 3*6		--没标记的cross_busy, 都是3秒
	end 
	if string.find(dir,"cross_yuzhou_dukou") then 
		dircost = 60*6		--渝州, 过河时间长, 算90秒, 尽量不走
	end 

    if string.find(dir,"cross_npc") then 
		dircost = 3*6		-- 扔铜钱过的地方, 都是设置3秒才能过.
	end 

	return dircost

end


function find_path_set(fromid) --在房间池里找到第一个最近的要去的方便的路径,  房间池为walk.target_set

	local pool = {}  -- 未处理的房间
	local poolDone = {}  -- 计算过权重的房间.
 	local maxCost = 10000000
	local minCost = 10000000
	local minRoom = -1
	local Finish = 0
	local path = ''                       --路径
	local path_rooms = ''                 --本路径 路过房间
	local destStr = ''
	local toid = 0

	local fly_flag = 0			-- 飞行标记, 每次找路, 只飞一次

	local startTime = os.clock()

	fromid = tonumber(fromid) or 0
	
	if fromid == 0 or fromid == toid or not rooms[fromid] or (rooms[fromid].cost ~= nil and rooms[fromid].cost > 20000) then
		return "","",0,0,false
	end -- 房间权重cost 1万以上表示不能进入!!!!!!

	pool[fromid] = { ["id"] = fromid, ["from"] = -1, ["dir"] = '', ["cost"] = 0}
	--pool[531] = { ["id"] = 531, ["from"] = 530, ["dir"] = 'nw', ["cost"] = 200, ["flag"] = 0}   --测试用.

	local totalRoom = 0

	repeat 
		Finish = 0
		addRoom = 0

		-- 先找到一个最小cost的房间, 进行处理, 广度优先. 
		minCost = 10000000
		minRoom = -1

		for i, part in pairs (pool) do 
			if (part.cost <= maxCost)  then
				if part.cost < minCost then
					minCost = part.cost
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

			--print(string.format('[处理房间] id: %d, %s %s from: %d, dir: %s, cost: %d', part.id, rooms[part.id].area, rooms[part.id].name, part.from, part.dir, part.cost))

		-- 这里, 添加这个房间所有有效出口进来. 

		totalRoom = totalRoom + 1

		if rooms[part.id] then --存在这个房间
			if next(rooms[part.id].exits) ~= nil then --这个房间存在出口

				-- 飞行处理, 每次只飞一次
				if ((walk.fly_enable == 1) and (fly_flag == 0) and (rooms[part.id].outdoor == 1)) then
					fly_flag = node_fly_add(part.id)
				end

				for dir, dest in pairs(rooms[part.id].exits) do	
					if dir ~= "" and  rooms[dest] then -- 房间出口不是空白，指向路径不是来的路，出口dest房间确实存在
						
						local dircost = 0
						if  rooms[part.id].weight ~= nil and next(rooms[part.id].weight) ~= nil then
							dircost = rooms[part.id].weight[dest] or rooms[part.id].weight[dir] or 0 -- 方向权重 比如 weight['east'] = 5 说明east方向有权重，一般默认weight = {}
						end

                        -- if string.find(dir, "cross_che ") then
                        --     dircost = dircost + 20000
                        -- end


						-- 这里, 一些特殊路径, 如果没有设置权重, 都设置上缺省权重. 
						if dircost == 0 then
							dircost = path_get_cross_cost(dir)
						end

						local roomcost = rooms[dest].cost or 0 -- 房间 cost 默认值时 0
						local totalcost = part.cost + roomcost + dircost + 1 -- 总权重为 roomcost + dircost + 1 + 累计的cost, 每个走一步, 固有1 cost
						--printf("   [处理房间] id:%-8d %-20s  cost:%-5d  过来方向:%s", dest, rooms[dest].area ..' '.. rooms[dest].name, totalcost, dir)
						
						-- 先看poolDone, 如果处理过的有, 则看一下那个cost更小.
						if ((poolDone[dest]) and (totalcost >= poolDone[dest].cost)) then
							--这里, 这个房间已经处理过了, 并且cost比新的线路要小, 则这个房间不添加了. 
							--printf("   [已有房间] id:%-8d %-20s  cost:%-5d  过来方向:%s", dest, rooms[dest].area ..' '.. rooms[dest].name, totalcost, dir)
						else
							-- 删掉poolDone里的记录.
							if (poolDone[dest]) then poolDone[dest] = nil end
							if not pool[dest] then 
								--printf("   [添加房间] id:%-8d %-20s  cost:%-5d  过来方向:%s", dest, rooms[dest].area ..' '.. rooms[dest].name, totalcost, dir)
								pool[dest] = { ["id"] = dest, ["from"] = part.id, ["dir"] = dir, ["cost"] = totalcost}
							else 
								if  (totalcost < pool[dest].cost) then 
									-- 更新节点权重. 
									pool[dest] = { ["id"] = dest, ["from"] = part.id, ["dir"] = dir, ["cost"] = totalcost}
								end
							end
	
						end

						if (walk.target_set[dest]) then 
							-- 找到一个线路, 更新一下最大cost数值, 后面的搜索, 大于这个Cost的就都不搜索了. 
							if (totalcost < maxCost ) then
								maxCost = totalcost		
								toid = dest
								--printf("[找到一条线路] ================== Cost: %d ===============", maxCost)								
							end
						end

					end
				end

				if ((walk.fly_enable == 1) and (fly_flag == 1)) then
					fly_flag = 2
					node_fly_del(part.id)
				end

			end
		end
	until  (Finish == 1) or (totalRoom > 100000)
	if (poolDone[toid]) then
		local room = toid
		local deep = 1
		path = poolDone[room].dir
		roomlist = string.format("%d", room)
		while poolDone[room].from ~= fromid do
			deep = deep + 1;
			room = poolDone[room].from
			path = poolDone[room].dir .. ';' .. path
			roomlist = string.format("%d|%s", room, roomlist)
		end

		-- -- 把目的房间从表格里面去掉
		-- walk.target_set[toid] = nil

		walk.targetRoomName = rooms[toid].name
		walk.targetRoomID = toid

		Printf("[lua] find_path_set 找到线路了, cost: %d, 步数: %d, 用时: %.4f 秒", poolDone[toid].cost, deep, os.clock()- startTime);
	
		return path,roomlist,poolDone[toid].cost,totalRoom,true
	end

	return "","",0,0,false
end


-- 改用最小堆 优化后：在房间池里找到第一个最近的要去的方便的路径,  房间池为walk.target_set
-- 性能提高了一倍, 原来0.09秒的路径搜索, 现在0.04秒左右. 主要是减少了在pool里找最小cost的时间.

function find_path_set_new(fromid)
    local startTime = os.clock()
    fromid = tonumber(fromid) or 0
    
    if fromid == 0 or not rooms[fromid] or (rooms[fromid].cost or 0) > 20000 then
        return "", "", 0, 0, false
    end

    local pool = MinHeap.new()
    local poolDone = {}
    local toid = 0
    local totalRoom = 0
    local fly_flag = 0 

    pool:push({ id = fromid, from = -1, dir = '', cost = 0 })

	while #pool.heap > 0 do
	    local part = pool:pop()
        if totalRoom > 100000 then break end

        -- Lua 5.1 兼容写法：用 if 嵌套代替 goto
        -- 检查该路径是否已经失效（惰性删除逻辑）
        if not (poolDone[part.id] and poolDone[part.id].cost <= part.cost) then
            
            poolDone[part.id] = part
            totalRoom = totalRoom + 1

            -- 目标检测
            if walk.target_set[part.id] then
                toid = part.id
                break 
            end

            local roomData = rooms[part.id]
            if roomData and roomData.exits then
                
                -- 飞行处理
                if walk.fly_enable == 1 and fly_flag == 0 and roomData.outdoor == 1 then
                    node_fly_add(part.id)
                    fly_flag = 1
                end

                for dir, dest in pairs(roomData.exits) do
                    if dir ~= "" and rooms[dest] then
                        -- 计算权重
                        local dircost = (roomData.weight and (roomData.weight[dest] or roomData.weight[dir])) 
                                        or path_get_cross_cost(dir)

                        -- if string.find(dir, "cross_che ") then
                        --     dircost = dircost + 20000
                        -- end

                        
                        local totalcost = part.cost + (rooms[dest].cost or 0) + dircost + 1

                        -- 入堆检查
                        if not poolDone[dest] or totalcost < poolDone[dest].cost then
                            pool:push({ id = dest, from = part.id, dir = dir, cost = totalcost })
                        end
                    end
                end

                -- 飞行清理
                if fly_flag == 1 then
                    node_fly_del(part.id)
                    fly_flag = 2
                end
            end
        end -- 对应原本的 continue 标签位置
    end

    -- 路径回溯 (保持不变)
    if toid ~= 0 and poolDone[toid] then
        local room = toid
        local deep = 1
        local path = poolDone[room].dir
        local roomlist = string.format("%d", room)
        
        while poolDone[room].from ~= fromid do
            deep = deep + 1
            room = poolDone[room].from
            path = poolDone[room].dir .. ';' .. path
            roomlist = string.format("%d|%s", room, roomlist)
        end

        walk.targetRoomName = rooms[toid].name
        walk.targetRoomID = toid

        Printf("[lua] 路径搜索完成! Cost: %d, 步数: %d, 遍历节点: %d, 耗时: %.4f秒", 
                poolDone[toid].cost, deep, totalRoom, os.clock() - startTime)
        return path, roomlist, poolDone[toid].cost, totalRoom, true
    end

    return "", "", 0, totalRoom, false
end

-- 一个测试命令, 用于测试寻路功能.
add_alias("jproute", function(p)

    local info = p[-1]
    
    if (curRoom.id == 0) then 
        printf("当前位置未知.")
        return
    end

    id = curRoom.id

    printf("$NOR$当前位置: %s %s , id:%d", rooms[id].area, rooms[id].name, id)

	-- 设定集合
	target_set(info)
	if walk.target_set["start"] == nil then
		-- 集合没有设定成功
		return;
	end

    local path, path_rooms = find_path_set(id)

    if  path == '' then
        printf("[lua] 没有找到去%s的路径.", info)
    else         
        local str = string.format("[lua] $HIG$路径:$NOR$ ")
        for k in string.gmatch(path..";","(.-);") do
            if (getUtf8DisplayWidth(str) > 80) then 
                printf("%s", str)
                str = string.format("            %s;", k)
            else
                str = string.format("%s%s;", str, k)
            end
        end
        printf(str)
        printf("")

        str = ""
        local area = ""
        
        for k in string.gmatch(path_rooms.."|","(.-)|") do
            k = tonumber(k)
            if (area ~= rooms[k].area) then
                if (str ~= '') then
                    printf("%s", str)
                end
                area = rooms[k].area
                str = string.format("$HIG$%s:$NOR$ %s", gbk_format("%10s", area), rooms[k].name)
            else
                if (getUtf8DisplayWidth(str) > 80) then 
                    printf("%s,", str)
                    str = string.format("            %s", rooms[k].name)
                else
                    str = string.format("%s,%s", str, rooms[k].name)
                end

            end
        end
        printf("%s", str)
    end

end)

add_alias("p2p", function(p)
	local info = p[2]
	if (p[3] ~= "") then
		info = string.format("%s %s", p[2], p[3])
	end
	local id = tonumber(p[1])

	-- 设定集合
	target_set(info)
	if walk.target_set["start"] == nil then
		-- 集合没有设定成功
		return;
	end

    local path, path_rooms = find_path_set(id)

    if  path == '' then
        printf("[lua] 没有找到去%s的路径.", info)
    else         
        local str = string.format("[lua] $HIG$路径:$NOR$ ")
        for k in string.gmatch(path..";","(.-);") do
            if (getUtf8DisplayWidth(str) > 80) then 
                printf("%s", str)
                str = string.format("            %s;", k)
            else
                str = string.format("%s%s;", str, k)
            end
        end
        printf(str)
        printf("")

        str = ""
        local area = ""
        
        for k in string.gmatch(path_rooms.."|","(.-)|") do
            k = tonumber(k)
            if (area ~= rooms[k].area) then
                if (str ~= '') then
                    printf("%s", str)
                end
                area = rooms[k].area
                str = string.format("$HIG$%s:$NOR$ %s", gbk_format("%10s", area), rooms[k].name)
            else
                if (getUtf8DisplayWidth(str) > 80) then 
                    printf("%s,", str)
                    str = string.format("            %s", rooms[k].name)
                else
                    str = string.format("%s,%s", str, rooms[k].name)
                end

            end
        end
        printf("%s", str)
    end
end)


-- 这个是gt命令用的寻路算法, 分析用. 只能是2个id之间找路
add_alias("p2p2", function(p)
	local info = p[2]

	local id = tonumber(p[1])
	local info = tonumber(p[2])

	-- 设定集合
	target_set(info)
	if walk.target_set["start"] == nil then
		-- 集合没有设定成功
		return;
	end

    local path, path_rooms = find_path_set(id)

    if  path == '' then
        printf("[lua] 没有找到去%s的路径.", info)
    else         
        local str = string.format("[lua] $HIG$路径:$NOR$ ")
        for k in string.gmatch(path..";","(.-);") do
            if (getUtf8DisplayWidth(str) > 80) then 
                printf("%s", str)
                str = string.format("            %s;", k)
            else
                str = string.format("%s%s;", str, k)
            end
        end
        printf(str)
        printf("")

        str = ""
        local area = ""
        
        for k in string.gmatch(path_rooms.."|","(.-)|") do
            k = tonumber(k)
            if (area ~= rooms[k].area) then
                if (str ~= '') then
                    printf("%s", str)
                end
                area = rooms[k].area
                str = string.format("$HIG$%s:$NOR$ %s", gbk_format("%10s", area), rooms[k].name)
            else
                if (getUtf8DisplayWidth(str) > 80) then 
                    printf("%s,", str)
                    str = string.format("            %s", rooms[k].name)
                else
                    str = string.format("%s,%s", str, rooms[k].name)
                end

            end
        end
        printf("%s", str)
    end
end)
