--[[
	别名sr: 保存地图数据到文件, 不带参数是覆盖原文件
]]

local id_map = {}

for id=1,100000 do
		id_map[id] = id
end


function save_rooms(filename) --保存rooms信息到 rooms.lua

	-- azMUD: io and debug.getinfo are removed by the Lua sandbox. Write through
	-- azmud.writefile() with a path relative to the script root, in one pass
	-- (a 5+ MB map would be very slow via #FILE/#WRITE line by line).
	local fname


	local prefix = "pkuxkx/map/"
	if not filename or filename == '' then
		fname = prefix .. "rooms.lua"
	else
		fname = prefix .. "rooms" .. filename .. ".lua"
	end

	local out = {}
	table.insert(out, "-- 生成日期 " .. os.date("%Y/%m/%d %H:%M:%S") .. "\n")
	table.insert(out, "rooms = {\n")

	local arr = {}
	for k, v in pairs(id_map) do
		table.insert(arr, { key = k, value = v })
	end

	table.sort(arr, function(a, b)
		return a.value < b.value -- 从小到大
	end)	

	for _, item in ipairs(arr) do

		id = item.key
	-- 	print(item.key, item.value)
	-- end

	-- for id=1,100000 do
		local output = ""


		if rooms[id] then
		    output = output .. ("    ["..get_mapping_id(id).."] = {\n")
			--output = output .. ("        id = "..rooms[id].id..",\n")
			output = output .. ('        name = "'..rooms[id].name..'",\n')

			local area = rooms[id].area or ''
			if area == '' then
				print('area nil:'..id..rooms[id]..name)
			end
			output = output .. ('        area = "'..area..'",\n')

			local desc = rooms[id].desc or ''
			--local desc = string.gsub(desc,'%"','%\\"')
			desc = string.gsub(desc, '"', '\\"')
			
			if desc == '' and rooms[id].area ~= "none" then
				print('desc nil:'..id..rooms[id].name..' zone:'..rooms[id].area)
			end
			output = output .. ('        desc = "'..desc..'",\n')
			local area = rooms[id].area or ''
			if area == '' then
				print('area nil:'..id..rooms[id]..name)
			end
			
			output = output .. ('        relation = "'..rooms[id].relation..'",\n')
			output = output .. ('        links = "'..rooms[id].links..'",\n')
			output = output .. ('        exits = {\n')

			-- 把出口排序一下, 这样新旧文件对比就不会出那么多的不同
			local keys = {}
			for k, _ in pairs(rooms[id].exits) do
				table.insert(keys, k)
			end
			table.sort(keys)
			for _, k in ipairs(keys) do
				--print(k, map[k])
			    output = output .. ('            ["'..k..'"] = '.. get_mapping_id(rooms[id].exits[k]) ..',\n') 			
			end	
			-- for k,v in pairs(rooms[id].exits) do	
			--     output = output .. ('            ["'..k..'"] = '..v..',\n') 			
			-- end
			output = output .. ('        },\n')

			if rooms[id].objs then 
					
				local keys = {}
				for k, _ in pairs(rooms[id].objs) do
					table.insert(keys, k)
				end

				if #keys > 0 then
					output = output .. ('        objs = {\n')
					table.sort(keys)
					for _, k in ipairs(keys) do
						output = output .. ('            ["'..k..'"] = "'.. rooms[id].objs[k] ..'",\n') 			
					end	
					output = output .. ('        },\n')			
				end
			end

			if (rooms[id].enter == "no") then rooms[id].cost = 12345 end;	-- 去掉enter这个属性, 都用cost代替. cost > 10000表示不可进入. 12345是原来有enter的标记
			
			if rooms[id].cost ~= 0 then
				-- cost 不为零, 才保存
				output = output .. ('        cost = '..rooms[id].cost..',\n')
			end

			if rooms[id].weight then 

				local keys = {}
				for k, _ in pairs(rooms[id].weight) do
					table.insert(keys, k)
				end

				if #keys > 0 then 
					table.sort(keys, function(a, b)
						return (''..a) < (''..b) 
					end)
					output = output .. ('        weight = {\n')
					for _, k in ipairs(keys) do
						local v = rooms[id].weight[k]
						if v ~= 0 then
							if type(k)=='number' then				
								output = output .. ('            ['..get_mapping_id(k)..'] = '..v..',\n') 
							end
						end				
					end	
					output = output .. ('        },\n')
				end
			end

			if rooms[id].outdoor == 1 then 
				output = output .. ('        outdoor = ' .. rooms[id].outdoor .. ',\n')			
			end

			if rooms[id].walk_name then 
				output = output .. ('        walk_name = "'..rooms[id].walk_name..'",\n')			
			end

			if rooms[id].note then 
				output = output .. ('        note = "'..rooms[id].note..'",\n')			
			end

			if rooms[id].multi_desc then 

				output = output .. ('        multi_desc = {\n')			
				table.sort(rooms[id].multi_desc, function(a, b)
					return (''..a) < (''..b) 
				end)
				for _, k in ipairs(rooms[id].multi_desc) do
					output = output .. ('            "' .. k .. '",\n')			
				end
				output = output .. ('        },\n')			
			end

			-- if rooms[id].uniname  then
			-- 	output = output .. ('        uniname = ' .. rooms[id].uniname .. ',\n')			
			-- end

			output = output .. ("    },\n")
			
			table.insert(out, output)

		end
	end
	table.insert(out, "}\n")
	azmud.writefile(fname, table.concat(out))
	print("$HIC$写入 " .. fname .. " 成功!!!$NOR$")
	collectgarbage("collect")
end


add_alias('sr',function(p)
    --create_rooms(p[1])
    save_rooms(p[1])
end)


function get_mapping_id(id)
	id = tonumber(id)
	return id_map[id] or id
end

-- 把房间id重新排序
add_alias("rs", function(p)
	-- 房间id重新排序. 
	local area_table = {}
	local area_list = {}	-- 地区名排序
	local count = 0

	id_map = {}

	for id = 1, 100000 do 
		if rooms[id] then 
			local area = rooms[id].area
			if area_table[area] then
				area_table[area] = area_table[area] + 1
				id_map[id] = area_table[area] 
			else
				area_table[area] = 0
				id_map[id] = area_table[area] 
				if area ~= "none" then
					table.insert(area_list, area)
				end
			end
			count = count + 1
		end
	end
	table.insert(area_list, "none")

	local new_id = 1000
	local gap = 10

	for i, area in ipairs(area_list) do
		-- 	printf("%3d %s 共 %3d 个房间", i, gbk_format("%10s", area), area_table[area])
		-- 计算每个区开始的id
		local n = area_table[area]
		area_table[area] = math.ceil(new_id / gap) * gap + 10	-- 至少保留10个空位
		new_id = area_table[area] + n

		--printf("区域 %s 开始房间id: %6d, 共%d个房间", gbk_format("%10s", area), area_table[area], n)

	end

	for id = 1, 100000 do 
		if rooms[id] then 
			-- 根据地区, 获取新的房间号, 然后保存到对应表中
			local area = rooms[id].area
			new_id = area_table[area]
			id_map[id] = new_id
			area_table[area] = area_table[area] + 1
		end
	end

	-- 这里, 有walk节点的, 排到100开始

	new_id = 100
	for id = 1, 100000 do 
		if rooms[id] then 
			local hit = false
			for path, _ in pairs(rooms[id].exits) do
				if string.find(path, "cross_walk") then
					-- 这是一个walk节点
					hit = true
				end
			end
			if hit then 
				id_map[id] = new_id
				new_id = new_id + 1
			end
		end
	end

	local map_count = 0
	for id, new_id in pairs(id_map) do
		if (new_id < 1000) then 
			--printf("房间 %6d %s %s 重新映射到 %6d", id, rooms[id].name, rooms[id].area, new_id)
		end
		map_count = map_count + 1
	end

	-- 这里, 主要就是生成了重新映射表, 在rooms数据存盘时, 根据映射表, 写入
	-- 这里, sr后, 要reload一下, 再次sr保存, 就是重新排序后的房间数据了
	printf("总共 %d 个房间, 已经重新排序 %d 个房间. 用sr命令保存", count, map_count)

end)

add_alias("map_area", function(p)
	-- 统计各个区域的房间数量
	local area_table = {}
	for id = 1, 100000 do 
		if rooms[id] then 
			local area = rooms[id].area
			if area_table[area] then
				area_table[area] = area_table[area] + 1
			else
				area_table[area] = 1
			end
		end
	end

	local area_list = {}
	for area, count in pairs(area_table) do
		table.insert(area_list, { area = area, count = count })
	end

	table.sort(area_list, function(a, b)
		return a.count > b.count
	end)

	for _, item in ipairs(area_list) do
		printf("区域 %s 共 %d 个房间", gbk_format("%10s", item.area), item.count)
	end

end)