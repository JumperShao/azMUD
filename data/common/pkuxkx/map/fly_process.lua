
local path_fly_table = { }

-- 给节点增加/删除飞行路径
function node_fly_add(id)
	local org_dir = {}
	local ret = 0
	--id = tonumber(id)

	-- 飞行点附近房间, 不加这个飞行点数据
	for _, t_id in pairs(rooms[id].exits) do 
		org_dir[t_id] = 1
	end

	for t_name, t_id in pairs(path_fly_table) do
		if (org_dir[t_id] == nil) then 
			set_roomlink(id, t_id, "cross_fly ".. t_name)  
			ret = 1;
			--Printf("add: %d, %s", t_id, t_name)
		else
			--Printf("skip: %d, %s", t_id, t_name)
		end
	end

	if (ret == 1) then 
		walk.fly_takeoff = id
	end

	return ret
end

function node_fly_del(id)
	for dir, _ in pairs(rooms[id].exits) do 
		if (string.find(dir, "cross_fly")) then 
			--Printf("remove %s", dir)
			rooms[id].exits[dir] = nil
		end
	end
end

-- 加入白雕的飞行路径
add_alias("walk_fly", function(p)
    local mode = 0
	if (p[-1] == nil) then 
        mode = 1
    end

	if (p[1] == "show") then 
        mode = 2
    end

    if (mode ~= 0) then 
		-- 这里, 启用飞行, 在地图数据中找到降落点, 建立表格. 
		path_fly_table = {}
		for id, room in pairs(rooms) do
			for objname, cmd in pairs(room.objs or {}) do
				local _, _, key = string.find(cmd, "^fly%s+(%S+)$")
				if key and string.find(objname, "降落点") then 
					path_fly_table[key] = id
					--Printf("find fly point: %s -> %d", key, id)
				end
			end
		end

        count = 1
		if (mode == 2) then 
			for path, id in pairs(path_fly_table) do
				if rooms[id] then
					printf("可飞地点%2d: %-10s -> (%5d) %s %s", count, path, id, rooms[id].area, rooms[id].name)
					count = count + 1
				end
			end
		else
			printf("启用白雕飞行路径")
		end
		walk.fly_enable = 1
    else
		walk.fly_enable = 0
        printf("清除白雕飞行路径")
    end
end)

add_alias("ttt_fly", function()
	for key, id in pairs(path_fly_table) do
		room = rooms[id]
		printf("节点: %-10s, %s %s", key, rooms[id].area, rooms[id].name)
		room.objs = room.objs or {}
		room.objs[string.format("%s降落点", room.area)] = string.format("fly %s", key)
	end
end)