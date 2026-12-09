uniqueRoom = {} -- 唯一名称房间列表
uniqueAreaRoom = {}  -- 唯一地区+房间的列表


function set_pathweight(from,to,n) --设置某条路径权重
--if from == 0 or to == 0 then print('0000') end
    if from and to and rooms and rooms[from] and rooms[to] then
	    for k,v in pairs(rooms[from].exits) do
		    if v == to then
			 --   local dir = k
				n = tonumber(n) or 0
				if n > 0 then
				--weight
				    rooms[from].weight[to] = n --某条路径权重
				--	print(from..' to '..to..dir)
			--	print(table.getn(rooms[from].weight))
				end
			end
		end
    end
end


function set_roomlink(from,to,dir) --设置房间链接
    if from and to and rooms and rooms[from] and rooms[to] then
        for k,v in pairs(rooms[from].exits) do
		    if v == to then
			   rooms[from].exits[k] = nil -- 先删除老的路径
			end
		end
    end
    if from and to and rooms and rooms[from] and rooms[to] then
        rooms[from].exits[dir] = to -- 添加新的路径
    end   
	--printf(">>> link %d -> %d, %s", from, to , dir)
end

-- 给房名唯一的房间, 做一个uniname标记
function map_unique_roomname_mark()
    local name_table = {}
    local an_table = {}
    local unique_table = {}
    local unique_count = 0

    local unique_an_table = {}
    local unique_an_count = 0


    local total_count = 0

    for id, room in pairs(rooms) do
        
        total_count = total_count + 1

        if (not name_table[room.name]) then

            name_table[room.name] = 1
            unique_table[room.name] = id
            unique_count = unique_count + 1
        else
            name_table[room.name] = name_table[room.name] + 1
            if (unique_table[room.name]) then
                unique_table[room.name] = nil
                unique_count = unique_count - 1    
            end
        end

        local mark = string.format("%s %s", room.area, room.name)
        if (not an_table[mark]) then
            an_table[mark] = 1
            unique_an_table[mark] = id
            unique_an_count = unique_an_count + 1
        else
            an_table[mark] = an_table[mark] + 1
            if (unique_an_table[mark]) then
                unique_an_table[mark] = nil
                unique_an_count = unique_an_count - 1    
            end
        end


        -- 这里, 重建一些缺省数据...
        room.id = id    
        room.cost = room.cost or 0
        room.objs = room.objs or {}
        room.weight = room.weight or {}

    end

    --printf("唯一名称房间共 %d 个", unique_count)

    local unique_count = 0

    for name, id in pairs(unique_table) do

		-- if (rooms[id].area == "无锡") then
        -- 	printf("id:%5d %s %s", id, rooms[id].area, name)
		-- end

        unique_count = unique_count + 1
        rooms[id].uniname = 1
		uniqueRoom[name] = id
    end

    local unique_an_count = 0
    for name, id in pairs(unique_an_table) do
        local mark = string.format("%s %s", rooms[id].area, rooms[id].name)
        unique_an_count = unique_an_count + 1
		uniqueAreaRoom[mark] = id
    end

    --printf("共 %d 个", unique_an_count)

    --printf("总共 %d 个房间, 唯一名称房间共 %d 个, 唯一地区+房间共 %d 个", total_count, unique_count, unique_an_count)  -- 6767个房间, 2023.7.13

end

map_unique_roomname_mark()



-- 如果就一个参数, 是房间匹配内容, 如果是2个, 是地区 和 房间
add_alias("jpfr", function(p)

	if (p[-1] == nil) then 
		print("没有参数")
		return;
	end


    local a = ''
    local r = ''

    if (p[2] == '') then
        r = p[1]
    else
        a = p[1]
        r = p[2]
    end

    if (r == '*') then r = ''  end

    local max_count = 0;
    local list = {}
    local maxid  = 0;

    printf("[lua] 查找中...")
    for id, room in pairs(rooms) do
        if ((string.find(room.area, a)) and (string.find(room.name, r))) then
            local ar = string.format("%s %s", room.area, room.name)
            if (list[ar] == nil) then 
                list[ar] = string.format("%d", room.id)
            else 
                list[ar] = string.format("%s,%d", list[ar], room.id)
            end
            --printf("   id:%-5d   %s %s", id, room.area, room.name)
            max_count = max_count + 1
            maxid = math.max(maxid, id)
        end
    end


    local keys = {}
    for k, _ in pairs(list) do
        table.insert(keys, k)
    end
    table.sort(keys)

    walk.short_list = {}
    local count = 1
    for _, k in ipairs(keys) do
        --print(k, map[k])
        local _, room_count = string.gsub(list[k], ",", "")
        local room_count_text = ""
        if (room_count > 0) then 
            room_count_text = string.format(" (共%d个)", room_count + 1)
        end

        -- list[k] 排序
        local t = {}
        for num in string.gmatch(list[k], "[^,]+") do
        table.insert(t, tonumber(num))
        end

        -- 2. 按数字大小排序
        table.sort(t, function(a, b)
            return a < b -- 升序
        end)

        -- 3. 拼回字符串
        list[k] = table.concat(t, ",")        

        printf("   <%2d>  %s: %s%s", count, gbk_format("%-20s", k), list[k], room_count_text)
        walk.short_list[count] = k
        count = count + 1    
    end	

    printf("总共 %d 个房间, 最大id: %d.", max_count, maxid)  -- 6767个房间, 2023.7.13

end)


-- 找描述 如果就一个参数, 是房间匹配内容, 如果是2个, 是地区 和 房间
add_alias("jpfd", function(p)

    local a = ''
    local r = ''

    if (p[2] == '') then
        r = p[1]
    else
        a = p[1]
        r = p[2]
    end

    if (r == '*') then r = ''  end

    local count = 0;
    local list = {}
    local maxid  = 0;

    printf("[info] 查找描述中有 <%s> 的房间中...", r)
    for id, room in pairs(rooms) do
        if ((string.find(room.area, a)) and (string.find(room.desc, r))) then
            local ar = string.format("%s %s", room.area, room.name)
            if (list[ar] == nil) then 
                list[ar] = string.format("%d", room.id)
            else 
                list[ar] = string.format("%s,%d", list[ar], room.id)
            end
            --printf("   id:%-5d   %s %s", id, room.area, room.name)
            count = count + 1
            maxid = math.max(maxid, id)
        end
    end

    local keys = {}
    for k, _ in pairs(list) do
        table.insert(keys, k)
    end
    table.sort(keys)
    for _, k in ipairs(keys) do
        --print(k, map[k])
        printf("   %s %s", k, list[k])
    end	

    printf("总共 %d 个房间, 最大id: %d.", count, maxid)  -- 6767个房间, 2023.7.13

end)


add_alias("ttt_room", function()
    local pool = {}
    local out = {}
    local count = 0;
    for id, room in pairs(rooms) do
        local key = string.format("%s %s %s %s", room.name, room.desc, room.relation, room.links)
        if pool[key] == nil then 
            pool[key] = {id}
        else 
            table.insert(pool[key], id)
            out[key] = pool[key]
            count = count + 1
        end
    end

    printf("共有%d个房间不可以直接定位.", count)

    for _, tbl in pairs(out) do
        printf("id: %5d 数量 %2d, %s %s", tbl[1], #tbl, rooms[tbl[1]].area, rooms[tbl[1]].name)
    end

end)


-- 临时处理代码
add_alias("map_xiyu", function(p)
    if (p[1] == "on") then 
        rooms[4575].weight[14236] = 100
        rooms[4579].weight[14343] = 100
        printf("西域地图线路开启")
    else
        rooms[4575].weight[14236] = 1000
        rooms[4579].weight[14343] = 1000
        printf("西域地图线路关闭")
    end
end)