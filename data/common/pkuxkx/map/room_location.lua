--[[
	get_room_id() 根据房间信息来确定房间的id
	别名m: 手动确定房间id, 更新房间数据.
]]

room_location_debug = false
--room_location_debug = true


-- 建立房间名称索引, 根据房间名, 减少查找范围. 这个函数在加载房间数据后, 以及更新房间数据后调用.
room_name_maping = {}
function build_room_index()
	local count = 0
    room_name_maping = {}
    for id, room in pairs(rooms) do
        room_name_maping[room.name] = room_name_maping[room.name] or {}
        table.insert(room_name_maping[room.name], id)
		count = count + 1
    end
	--printf("房间索引建立完成, 共 %d 个不同的房间名.", count)
end


build_room_index() -- 加载房间数据后, 建立索引


function room_location_checkdesc(desc, room_id)

	room_id = tonumber(room_id)
	local room = rooms[room_id]

	local equ_desc = (desc == room.desc)	-- 这里, 只计算一次
	if (equ_desc) then return equ_desc end

	--printf("cp1, %s", room.name)
	-- 如果不一样, 看看有没有multi_desc
	if not room.multi_desc then return false end

	--printf(">>> multi !!! <<<")
	equ_desc = false
	for _, v in pairs(room.multi_desc) do
		--printf(">>>%s", v)
		equ_desc = (v == desc)
		if equ_desc then return equ_desc end
	end

	return equ_desc;
end

function get_room_id(name, desc, exits, relation)
--           房间名称  房间描述  出口     周围信息

	-- Printf("[debug] name: %s", name)
	-- Printf("[debug] desc: %s", desc)
	-- Printf("[debug] relation: %s", relation)

    if name=="" and desc=="" and exits=="" and relation=="" then
		return 0, {}
	end

	if (relation == "") then 
		relation = "不可能出现的描述文字, 用来排除一些空描述导致的误判"
	end

	exits = exits or ""
	
	local n = 0
	local tbl_name = {}
	local tbl_name_exits = {}
	local tbl_name_desc = {}
	local tbl_name_relation = {}
	local tbl_exits_desc = {}

    local tbl_name_desc_relation = {}
    local tbl_name_exits_desc = {}
	local tbl_name_exits_relation = {}

	local tbl_name_desc_exits_relation = {}

	local min_number = 100
	local min_table = {}

    local equ_desc
	local equ_name
	local equ_relation
	local equ_linkcount

	--增加唯一房间名的快捷出口
	if (uniqueRoom[name] ~= nil) then
        if room_location_debug then
            printf("$CYN$定位成功:源自 唯一房间: %d$NOR$", uniqueRoom[name])
        end
		return uniqueRoom[name], {uniqueRoom[name]}
	end

	-- 增加西域特殊路段的设置, 直接设置为无法定位, 靠随机移动走到能定位的地方.
	if string.find(desc, "两侧的景色几乎完全没有变化，除了天上盘旋的秃鹫之外，你几乎看不到任何活物") then
		return 0, {}
	end

	-- 米铺特殊处理, 如果房间名里包含mipu_room_alias里面的数据, 修改房间名为 "米铺", 这样就可以定位到唯一的米铺了.
	-- for _, room_alias in ipairs(mipu_room_alias) do
	-- 	if string.find(name, room_alias) then	
	-- 		Printf("[debug] 房间名包含米铺别名: %s, 修改房间名为 米铺", room_alias)
	-- 		name = "米铺"
	-- 		break;
	-- 	end
	-- end

    local startTime = os.clock()

	--for id, room in pairs(rooms) do

	-- 只遍历名字相同的部分，减少查找时间
	local candidate_ids = room_name_maping[name] or {}
	for _, id in ipairs(candidate_ids) do
        local room = rooms[id]		

		equ_desc = room_location_checkdesc(desc, id)
		equ_name = (name == room.name)
		equ_relation = (relation == room.relation)
		equ_linkcount = (exits == room.links)

		-- if equ_name then 
        --     local equ_relation_str = "周边不相同"
        --     local equ_desc_str = "描述不相同"
        --     local equ_linkcount_str = "出口不相同"
			
		-- 	if equ_relation then
		-- 		equ_relation_str = "周边相同"
		-- 	end
		-- 	if equ_desc then
		-- 		equ_desc_str = "描述相同"
		-- 	end
		-- 	if equ_linkcount then
		-- 		equ_linkcount_str = "出口相同"
		-- 	end
		-- 	printf("id: %d, name: %s, %s, %s, %s", id, room.name, equ_desc_str, equ_relation_str, equ_linkcount_str)

		-- end

		if equ_name then
		    table.insert(tbl_name, id)
			--printf("房间名相同")
		end

		if equ_name and equ_linkcount then
			table.insert(tbl_name_exits, id)
			--printf("房间名相同, 出口相同")
		end

		if equ_name and equ_desc then
			table.insert(tbl_name_desc, id)
			--printf("房间名相同, 描述相同")
		end
		
		if equ_name and equ_relation then
			table.insert(tbl_name_relation, id)
			--printf("房间名相同, 周边相同")
		end

		if equ_desc and equ_linkcount then
			table.insert(tbl_exits_desc, id)
			--printf("描述相同, 出口相同")
		end

		if equ_name and equ_desc and equ_linkcount then
            table.insert(tbl_name_exits_desc, id)
			--printf("房间名相同, 描述相同, 出口相同")
		end

		if equ_name and equ_relation and equ_linkcount then
			table.insert(tbl_name_exits_relation, id)
			--printf("房间名相同, 周边相同, 出口相同")
		end

		if equ_name and equ_relation and equ_desc then
			table.insert(tbl_name_desc_relation, id)
			--printf("房间名相同, 周边相同, 描述相同")
		end


		if equ_name and equ_desc and equ_relation and equ_linkcount then
			table.insert(tbl_name_desc_exits_relation, id)
			--printf("$HIG$房间名相同, 描述相同, 周边相同, 出口相同$NOR$")
		end

	end

    --printf(">>>查找用时: %d <<<", os.clock() - startTime)


--1	这里其实应该已经被前面唯一房间拦截过了. 
	n = #tbl_name
	if n > 0 and n < min_number then min_number = n min_table = tbl_name end
	--print("tbl_name:" .. n)

	if n == 1 then
	    if room_location_debug then
            printf("$CYN$定位成功:源自 name: %d$NOR$", tbl_name[1])
		end
		return tbl_name[1], min_table
	end

--2	四项内容都匹配
	n = #tbl_name_desc_exits_relation
	if n > 0 and n <= min_number then min_number = n min_table = tbl_name_desc_exits_relation end
	--print("tbl_name_desc_exits_relation:" .. n)
	
	if n==1 then
	    if room_location_debug then
            printf("$CYN$  定位成功:源自 name desc exits relation: %d$NOR$", tbl_name_desc_exits_relation[1])
		end
		return tbl_name_desc_exits_relation[1], min_table
	end

-- 3 房间名 + 出口 + 周边
	n = #tbl_name_exits_relation
	if n > 0 and n < min_number then min_number = n min_table = tbl_name_exits_relation end
	--print("tbl_name_exits_relation:" .. n)
	
	if n==1 then
	    if room_location_debug then
            printf("$CYN$  定位成功:源自 name exits relation: %d$NOR$", tbl_name_exits_relation[1])            
		end
		return tbl_name_exits_relation[1], min_table
	end
-- 4 房间名 + 出口 + 描述
	n = #tbl_name_exits_desc
	if n > 0 and n < min_number then min_number = n min_table = tbl_name_exits_desc end
	--print("tbl_name_exits_desc:" .. n)
	
	if n==1 then
		if room_location_debug then
            printf("$CYN$  定位成功:源自 name desc exits: %d$NOR$", tbl_name_exits_desc[1])            
		end
		return tbl_name_exits_desc[1], min_table
	end

-- 4 房间名 + 周边 + 描述
	n = #tbl_name_desc_relation
	if n > 0 and n < min_number then min_number = n min_table = tbl_name_exits_desc end
	--print("tbl_name_exits_desc:" .. n)
	
	if n==1 then
		if room_location_debug then
            printf("$CYN$  定位成功:源自 name desc relation: %d$NOR$", tbl_name_desc_relation[1])            
		end
		return tbl_name_desc_relation[1], min_table
	end

--5 房间名 + 周边
	n = #tbl_name_relation
	if n > 0 and n < min_number then min_number = n min_table = tbl_name_relation end
	--print("tbl_name_relation:" .. n)

	if n==1 then
	    if room_location_debug then
            printf("$CYN$  定位成功:源自 name relation: %d$NOR$", tbl_name_relation[1])
		end
		return tbl_name_relation[1], min_table
	end

--6 房间名 + 描述 
	n = #tbl_name_desc
	if n > 0 and n < min_number then min_number = n min_table = tbl_name_desc end
	--print("tbl_name_desc:" .. n)
	
	if n==1 then
	    if room_location_debug then
            printf("$CYN$  定位成功:源自 name desc: %d$NOR$", tbl_name_desc[1])
		end
		return tbl_name_desc[1], min_table
	end


--7 房间名 + 出口
	n = #tbl_name_exits
	if n > 0 and n < min_number then min_number = n min_table = tbl_name_exits end
	--print("tbl_name_exits:" .. n)
	
	if n==1 then
	    if room_location_debug then
            printf("$CYN$  定位成功:源自 name exits: %d$NOR$", tbl_name_exits[1])
		end
		return tbl_name_exits[1], min_table
	end

--8 出口 + 描述
	n = #tbl_exits_desc
	if n > 0 and n < min_number then min_number = n min_table = tbl_exits_desc end
	--print("tbl_exits_desc:" .. n)
	
	if n==1 then
	    if room_location_debug then
            printf("$CYN$  定位成功:源自 desc exits: %d$NOR$", tbl_exits_desc[1])            
		end
		return tbl_exits_desc[1], min_table
	end

	return 0, min_table

end

--[[
	m, 识别当前位置
	m u, 识别并更新当前位置
	m +, 识别并更新当前位置, 如果描述不同, 添加多重描述
]]
add_alias("m",function(p)

	local update = false;
	local multi = false;

	if (p[-1]) then 
		if (string.find(p[-1], "u")) then 
			update = true
		end
		if (string.find(p[-1], "+", 1, 1)) then 
			update = true
			multi = true
		end
	end

	add_trigger("mhere_room_info_oneShot", "<GA RoomInfo>.*id: (.*)<", function(p)
		local gps_table = {}
		local update_flag = 0

        if (curRoom.id == 0) then 
            curRoom.id ,gps_table = get_room_id(curRoom.name, curRoom.desc, curRoom.exit, curRoom.minimap) 
        end

		if curRoom.id == 0 then
            printf("$RED$位置确认失败")
            printf("$CYN$        name = \"$YEL$%s$CYN$\",", curRoom.name )
            printf("$CYN$        desc = \"$YEL$%s$CYN$\",", curRoom.desc )
			printf("$CYN$        relation = \"$YEL$%s$CYN$\",", curRoom.minimap )
			printf("$CYN$        links = \"$YEL$%s$CYN$\",$NOR$",curRoom.exit)

			printf('$RED$位于:$HIW$%s$NOR$', table.concat(gps_table,'|'))		
		else

            local room = rooms[curRoom.id]
		    printf("$HIG$位置确认成功, id: %d", curRoom.id)
            printf("$HIG$        name = \"$CYN$%s\"$HIG$  area = $CYN$%s$NOR$", curRoom.name, room.area)
			printf("$HIG$        desc = \"$CYN$%s$HIG$\",", curRoom.desc )			
			printf("$HIG$        relation = \"$CYN$%s$HIG$\",", curRoom.minimap )
			printf("$HIG$        links = \"$CYN$%s$HIG$\",$NOR$",curRoom.exit)

			-- 如果有和数据库不同的地方, 显示一下
			if curRoom.name ~= room.name then
				printf("$RED$        nameDB $YEL$\"%s\"", room.name)
				if update then 
					update_flag = 1
					room.name = curRoom.name
				end
			end
			
			if curRoom.desc ~= room.desc then
			   local diff = 1
			   if room.multi_desc then
					for index, v in pairs(room.multi_desc) do
						if curRoom.desc == v then
							diff = 0;
						end
					end
				end
				if (diff == 1) then
					printf("$RED$       descDB $YEL$\"%s\"", room.desc)
					if update then 
						update_flag = 1	
						if multi then 
							if room.multi_desc then 
								table.insert(room.multi_desc, curRoom.desc)
							else
								room.multi_desc = {curRoom.desc}
							end
						else
							room.desc = curRoom.desc
						end
					end
				end
			end

			if curRoom.minimap ~= room.relation then
				printf("$RED$        relationDB $YEL$\"%s\"", room.relation)
				if update then 
					update_flag = 1
					room.relation = curRoom.minimap
				end

			end

			if curRoom.exit ~= room.links then
				printf("$RED$        linksDB $YEL$\"%s\"", room.links)
				if update then 
					update_flag = 1
					room.links = curRoom.exit
				end
			end
			printf("$NOR$")
			
		end

		if curRoom.markdown ~= "" then
			printf("  $HIM$markdown: %s$NOR$", curRoom.markdown)
		end

		if (update_flag == 1) then
			printf("$HIY$>>> 房间内容更新! <<<$NOR$")
		end


	end)

	exe("look")

end)


-- 定义一个空函数, 使用的时候重载
after_gps = function() end

-- 定位当前房间... 沿用以前函数名称
-- 定位完成后, 会调用 after_gps() 函数
function gps()

	if (curRoom.id == 0) then
		add_trigger("gps.room_info", "<GA RoomInfo>.*id: (.*)<", function(p)
			del_trigger("gps")
			check_gps() -- 检查gps 是否成功		
		end)

		-- 你是一个瞎子，看不见东西。
		add_trigger("gps.blind", "^[> ]*你是一个瞎子，看不见东西。", function(p)
			printf(">>>> 瞎了, 等5秒再看 <<<")
			walk_wait(5, function()
				exe("look")
			end)			
		end)

		exe("look")
	else 
		printf("$HIY$[lua] gps 已经知道位置了, 不需要再look$NOR$")
		check_gps() -- 检查gps 是否成功	
	end
end

function check_gps()
	if (curRoom.id == 0) then
		printf("$RED$[lua] gps 位置确认失败.$NOR$")
		-- 这里根据情况, 四处走走去找能定位的位置.
		gps_fail()
	else
		gps_fail_times = 0	-- 定位成功后, 重置失败计数
		printf("$HIG$[lua] gps 位置确认成功, id: %d.$NOR$", curRoom.id)
		after_gps()
	end
end

add_alias("gps", gps)	-- 兼容旧代码

add_alias("need_relocation", function(p)
	printf("[lua] 需要重新定位了, 重置curRoom.id")
	curRoom.id = 0
end)