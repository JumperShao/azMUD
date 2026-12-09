
function target_short_process(str)
	-- 建康府南北城, 太长了, 做个精简的输入方式
	if string.match(str, "^jbc") then  -- jbc -> jkfbc
		str = string.gsub(str, "^jbc", "jkfbc")
	end		
	if string.match(str, "^jnc") then  -- jnc -> jkfnc
		str = string.gsub(str, "^jnc", "jkfnc")
	end		

	-- 杭州提督府
	if string.match(str, "^tdf") then  
		str = string.gsub(str, "^tdf", "hztdf")
	end		

	-- 姑苏慕容
	if string.match(str, "^mr") then  
		str = string.gsub(str, "^mr", "gsmr")
	end		

	-- 云冈石窟
	if string.match(str, "^sk") then  
		str = string.gsub(str, "^sk", "ygsk")
	end		
	
	-- 平西王府 平西王秘藏宝库
	if (str == "wfbk") then  
		str = "pxwfpxwmcbk"
	end		

	return str
end

function target_set(target)

	if (target == nil) then 
		walk.target_set = {}
        walk.last_cmd = "" -- 清上次的命令.
		print("[lua] 清除Set数据.")
		return;
	end

    --printf("[lua] 命令: target_set %s", target)
    local org_target = target
	target = address_filter(target)   -- 别名转码

    -- 先看参数是不是数字
    local id = tonumber(target)

    if id ~= nil then
        walk.last_cmd = "" -- 清上次的命令.

        -- 10一下的数字, 是多个缩写名称的快捷方式, 用 g 1, 这样直接走. 
        if (id < 10) then
            if (walk.short_list[id]) then

                if tonumber(walk.short_list[id]) then 
                    id = tonumber(walk.short_list[id])
                    if rooms[id] then
                        local addr = string.format("%s %s", rooms[id].area, rooms[id].name)
                        printf("[lua] 快捷 %s 对应房间 %d: %s %s", target, id, rooms[id].area, rooms[id].name)
                        target_set(id)  -- 再次调用, 设定为此房间
                    else
                        printf("[lua] 没有id为 %d 的房间.", id)
                    end
                else
                    local addr = walk.short_list[id]
                    -- 这里是房名, 直接用. 
                    printf("[lua] 快捷 %d 对应房间:  %s", id, addr)
                    target_set(addr)
                end
            else
                printf("[lua] 没有快捷 %d 的房间.", id)
            end
            return
        end

        if rooms[id] then
            -- 设置set为此房间
            --printf("房间 %d: %s %s", id, rooms[id].area, rooms[id].name)
            walk.target_set = {}
            walk.target_set[id] = rooms[id].name
            walk.target_set["start"] = 1
        else
            printf("[lua] 没有id为 %d 的房间.", id)
        end
        return 
    end

    if (org_target == walk.last_cmd) then
        --printf("[lua] 目标房间未改变, 继续走.")
        return
    end

    walk.last_cmd = org_target  -- 记录上次的命令.
    walk.target_set = {}


    -- 先看是不是XXX XXX这样带空格的. 
    if string.match(target, "%s") then
        -- 带空格, 就搜索整个房间列表, 找到对应的加入, 这里, 英文为物品id号.
        walk.target_set = {}
        local count = 0
        local area, name = string.match(target, "^(%S+)%s+(%S+)$")

        for id, room in pairs(rooms) do
            if (room.area == area and room.name == name) then
                count = count + 1
                walk.target_set[id] = room.name
            end

            -- 这里, 房间内的物品/人物搜索
            if room.objs then 
                for objname, jobid in pairs(room.objs) do
                    if target == jobid then
                        walk.target_set = {}
                        walk.target_set[id] = room.name
                        walk.target_set["start"] = 1
                        printf("[lua] 找到房间 %d: %s %s, 物品/人物 %s", id, room.area, room.name, objname)
                        return
                    end
                end
            end

        end
        
        if count == 0 then
            walk.last_cmd = "" -- 清上次的命令.
            printf("[lua] 没有找到符合 %s 的房间, 请检查输入.", target)
            return
        end

        walk.target_set["start"] = 1
        return

    elseif string.match(target, "^[A-Za-z]+$") then
        -- 这里, 全是字母, 对应房间名缩写
        local str = target_short_process(target)  -- 精简输入方式

        local roomid_list = {}
        local roomname_list = {}
        local diff_count = 0
        local roomname_hit
        for k,v in pairs(rooms) do
            local roomname = v.area .. v.name
            local py = getfirstpy(roomname) --区域房间名称首字母

            if py == str then
                roomid_list[k] = roomname
                roomname_hit = roomname
                if (roomname_list[roomname] == nil) then
                    roomname_list[roomname] = k
                    diff_count = diff_count + 1
                end
            end					
        end

        if diff_count == 0 then
            walk.last_cmd = "" -- 清上次的命令.
            printf("[lua] 没有找到房间名缩写为 %s 的房间.", target)
            return
        end

        if diff_count > 1 then
            walk.last_cmd = "" -- 清上次的命令.
            walk.short_list = {}
            local count = 1
            printf("$HIG$[lua] 找到 %d 组房间名缩写为 %s 的房间:", diff_count, target)

            -- 按id排序
            local keys = {}
            for k, _ in pairs(roomname_list) do
                table.insert(keys, k)
            end
            table.sort(keys, function(a, b)
                return roomname_list[a] < roomname_list[b]
            end)

            for _, name in ipairs(keys) do 
                local id = roomname_list[name]
                printf("   <%d>   %5d: %s", count, id, name)
                walk.short_list[count] = string.format("%s %s", rooms[id].area, rooms[id].name)       -- 也保存为房间地区 名称这样. 
                count = count + 1
            end

            -- for k, v in pairs(roomname_list) do
            --     printf("   <%d>   %5d: %s", count, v, k)
            --     walk.short_list[count] = v
            --     count = count + 1
            -- end
            printf("$HIM$无法确定目的地, 请重新输入.$NOR$")
            return
        end

        printf("[lua] 找到房间名缩写为 %s 的房间 %s",  target, roomname_hit)

        walk.target_set = roomid_list
        walk.target_set["start"] = 1
        return
    else
        --这是不带空格的非全字母内容, 一般为NPC名, 物品名, 区域名 比如"XXX留言板"
        local count = 0
        walk.target_set = {}

        -- 看是不是唯一房间名
        if (uniqueRoom[target]) then 
            local id = uniqueRoom[target]

            -- 如果房间名也是地区名, 这种特例, 按地区遍历处理
            if rooms[id].area ~= target then 
                walk.target_set[id] = rooms[id].name
                walk.target_set["start"] = 1
                
                printf("[lua] 找到唯一房间 %d: %s %s", id, rooms[id].area, rooms[id].name)
                return
            end
        end

        -- 看是不是区域
        for id, room in pairs(rooms) do
            if (room.area == target) then
                count = count + 1
                walk.target_set[id] = room.name
            end

            -- 这里, 房间内的物品/人物搜索
            if room.objs then 
                for objname, jobid in pairs(room.objs) do
                    if target == objname then
                        walk.target_set = {}
                        walk.target_set[id] = room.name
                        walk.target_set["start"] = 1
                        printf("[lua] 找到房间 %d: %s %s, 物品/人物 %s", id, room.area, room.name, objname)
                        return
                    end
                end
            end
        end
        

        if count == 0 then
            walk.last_cmd = "" -- 清上次的命令.
            printf("[lua] 没有找到符合 %s 的房间, 请检查输入.", target)
            return
        end

        walk.target_set["start"] = 1
    end

    --printf("target_set done!")

end

add_alias("target_set", function(p)
    target_set(p[-1])

    local count = 0;
    for id, room in pairs(walk.target_set) do
        count = count + 1 
    end
    printf("[lua] target_set %s done! 共 %d 个房间.", p[-1], count - 1)

end)

-- 这里, 为多个区域的遍历, 提供一个简单的办法. 
-- 只需要target_add 区域 <房间名> 就可以添加对应的房间到目标列表
-- 然后用walk_set_go开始遍历.
-- 可以先用g命令清理walk.target_set

add_alias("target_add", function(p)
    -- 简化处理, 只支持"地区"", 和"地区 房间名"方式

    local target = p[-1]
    local count = 0

    walk.target_set = walk.target_set or {}

    walk.target_set["start"] = 1
    for id, room in pairs(rooms) do
        if (room.area == target) then
            count = count + 1
            walk.target_set[id] = room.name
        else
            local str = string.format("%s %s", room.area, room.name)
            if (str == target) then
                count = count + 1
                walk.target_set[id] = room.name
            end
        end
    end

    local total_count = 0;
    for id, room in pairs(walk.target_set) do
        total_count = total_count + 1 
    end

    retryCount = 3  -- 增加区域的话, 重试次数恢复默认值.

    printf("[lua] target_add %s done! 添加 %d 个房间, 共 %d 个房间.", target, count, total_count - 1)

end)

-- 列出target_list里面的项目
add_alias("target_list", function()
    local key = {}
    for id, room in pairs(walk.target_set) do
        if id ~= "start" then
            table.insert(key, id)
        end
    end

    table.sort(key)
    local count = 0
    local output = ""
    for _, id in ipairs(key) do
        local str = gbk_format("%-20s", string.format("%s %s", rooms[id].area, rooms[id].name))
        output = string.format("%s%s", output, str)
        count = count + 1
        if (count > 4) then
            printf("%s", output)
            count = 0
            output = ""
        end 
    end
    printf(output)
    printf("[lua] target_list done! 共 %d 个房间.", #key)

end)