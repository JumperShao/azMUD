-- 这里,  更新地区描述
-- 系统回馈：R:walking finish
add_trigger("lua_desc_walk_finish", "系统回馈：R:walking finish", function(p)
	open_trigger("lua_desc_look_finish")
	exe("look;response lua_desc_look done")
end)
close_trigger("lua_desc_walk_finish")
--系统回馈：lua_desc_look = done


-- [lua] 走路出错, 目的:边靖楼二层, id:12556, 放弃继续走路
add_trigger("lua_desc_walk_err", "走路出错, 目的:(.*), id:(.*), 放弃继续走路", function(p)
	printf(">>> %s(%s)走不到, 放弃掉 <<<", p[1], p[2])
	exe("walk_set_go")
end)
close_trigger("lua_desc_walk_err")


add_trigger("lua_desc_look_finish", "系统回馈：lua_desc_look = done", function(p)

    -- lua_gtl_last_room 为当前room_ID
    local lua_gtl_last_room = curRoom.id
    -- 这里, 看看描述是不是一样
	printf(">>> lua_gtl_last_room: %d <<<", lua_gtl_last_room or 0)
	if (lua_gtl_last_room == 0) then 
		-- id为0, 不做处理...
	elseif (curRoom.desc ~= rooms[lua_gtl_last_room].desc) then
		-- 这里, 再看看是不是在multi_desc里面
		if rooms[lua_gtl_last_room].multi_desc then
			local diff = 1
			for _, v in pairs(rooms[lua_gtl_last_room].multi_desc) do
				if curRoom.desc == v then
					diff = 0;
				end
			end
			if diff == 1 then
				lua_desc_diff[lua_gtl_last_room] = curRoom.desc
				printf("$HIM$id: %d 都不同$NOR$", lua_gtl_last_room)
			end
		else
			lua_desc_diff[lua_gtl_last_room] = curRoom.desc
			printf("$HIM$id: %d 不同$NOR$", lua_gtl_last_room)
		end
	end
	open_trigger("lua_desc_walk_finish")
	exe("walk_set_go")
end)
close_trigger("lua_desc_look_finish")

--系统回馈：walk_set_go = done
add_trigger("lua_desc_done", "系统回馈：R:walking done", function(p)
	-- lua_gtl_last_room 为当前room_ID
	close_trigger("lua_desc_look_finish")
	close_trigger("lua_desc_walk_finish")
	close_trigger("lua_desc_walk_err")
	close_trigger("lua_desc_done")

	local count = 0
	local count2 = 0
	local count3 = 0
	for id, desc in pairs(lua_desc_diff) do
		printf("id: %d, name: %s", id, rooms[id].name)
		printf("  desc: %s", desc)
		printf("   old: %s", rooms[id].desc)
		if (desc == '') then 
			printf("  新的描述为空, 不更新")
			count2 = count2 + 1
		else 
			-- 这里, 多重描述, 更新. 
			if  ((rooms[id].area == "扬州") or (rooms[id].area == "濠州府")) or 
				((rooms[id].area == "成都") and (rooms[id].name == "金牛道")) or
				((rooms[id].area == "河北") and (rooms[id].name == "青石大道")) or
				((rooms[id].area == "河北") and (rooms[id].name == "青石官道")) or
				((rooms[id].area == "河北") and (rooms[id].name == "官道")) or
				((rooms[id].area == "张家口") and (rooms[id].name == "官道")) or
				((rooms[id].area == "无锡") and (rooms[id].name == "青石官道")) or
				((rooms[id].area == "庐州") and (rooms[id].name == "城墙")) or
				((rooms[id].area == "天台山") and (rooms[id].name == "山路")) or
				((rooms[id].area == "晋阳") and (rooms[id].name == "山路")) or
				((rooms[id].area == "晋阳") and (rooms[id].name == "山道")) or
				((rooms[id].area == "晋阳") and (rooms[id].name == "城墙")) or
				((rooms[id].area == "晋阳") and (rooms[id].name == "山间道")) or
				((rooms[id].area == "晋州") and (rooms[id].name == "山道")) or
				((rooms[id].area == "晋州") and (rooms[id].name == "城墙")) or
				((rooms[id].area == "晋州") and (rooms[id].name == "山间道")) or
				((rooms[id].area == "舟山岛") and (rooms[id].name == "沙滩")) or
				((rooms[id].area == "峨嵋山") and (rooms[id].name == "山路"))then
				if (rooms[id].multi_desc == nil) then
					rooms[id].multi_desc = {}
				end
				table.insert(rooms[id].multi_desc, desc)
				count3 = count3 + 1
			else
				rooms[id].desc = desc

			end
		end
		count = count + 1
	end

	printf("$GRN$$REV$$HIB$[lua] desc 执行完毕, 总共有 %d 个房间描述更新, 增加 %d 个多重描述, 有 %d 的房间描述没有抓到$NOR$", count, count3, count2)
end)
close_trigger("lua_desc_done")


lua_desc_diff = {}

add_alias("lua_desc", function(p)

	lua_desc_diff = {}

  	open_trigger("lua_desc_done")
	open_trigger("lua_desc_walk_finish")
	open_trigger("lua_desc_walk_err")


    retryCount = 3
    target_set(p[-1])
    exe("walk_set_go")

end)



lua_backup_walk_step = 6
lua_backup_walk_wait = 200
function lua_backup_walk_speed()
    -- 备份设置
    lua_backup_walk_step = walk.step_count 
    lua_backup_walk_wait = walk.step_wait
end

function lua_restore_walk_speed()
    -- 恢复设置
    walk.step_count = lua_backup_walk_step
    walk.step_wait = lua_backup_walk_wait
end



local lua_mini_diff = {}
local lua_exit_diff = {}
-- 这里,  更新minimap数据
add_trigger("lua_minimap_walk_finish", "系统回馈：R:walking finish", function(p)

    -- lua_gtl_last_room 为当前room_ID
    --printf("$HIM$[lua_minimap_step_finish] room id:%d, %d$NOR$", curRoom.id, lua_gtl_last_room)

	-- 这里, 看看描述是不是一样
	if (curRoom.minimap ~= rooms[curRoom.id].relation) then
		lua_mini_diff[curRoom.id] = curRoom.minimap
	end

    if (curRoom.exit ~= rooms[curRoom.id].links) then
		lua_exit_diff[curRoom.id] = curRoom.exit
	end

    wa(1.1, function()
        exe("walk_set_go")    
    end)
end)
close_trigger("lua_minimap_walk_finish")


-- 系统回馈：R:walking fail
add_trigger("lua_minimap_walk_fail", "系统回馈：R:walking fail", function(p)

    -- lua_gtl_last_room 为当前room_ID
    printf("$HIR$[lua_minimap_step_fail] room id:%d, %d$NOR$", curRoom.id or 0, lua_gtl_last_room or 0)

    wa(1.1, function()
        exe("walk_set_go")    
    end)
end)
close_trigger("lua_minimap_walk_fail")


--系统回馈：walk_set_go = done
add_trigger("lua_minimap_done", "系统回馈：R:walking done", function(p)
	-- lua_gtl_last_room 为当前room_ID
	close_trigger("lua_minimap_done")
	close_trigger("lua_minimap_walk_finish")
    close_trigger("lua_minimap_walk_fail")

    -- 恢复设置
    lua_restore_walk_speed()

    local count = 0;
    local count2 = 0;
	for id, mini in pairs(lua_mini_diff) do
		printf("id: %d, name: %s", id, rooms[id].name)
		printf("  desc: %s", mini)
		printf("   old: %s", rooms[id].relation)
		if (mini == '') then 
			printf("$HIR$  新的描述为空, 不更新$NOR$")
			count2 = count2 + 1
		else 
            rooms[id].relation = mini
		end
		count = count + 1
	end
	printf("$GRN$$REV$$HIB$[lua] minimap 执行完毕, 总共有 %d 个房间描述更新, 有 %d 的房间描述没有抓到$NOR$", count, count2)

    count = 0;
    count2 = 0;
	for id, exit in pairs(lua_exit_diff) do
		printf("id: %d, name: %s", id, rooms[id].name)
		printf("  exit: %s", exit)
		printf("   old: %s", rooms[id].links)
        rooms[id].links = exit

        count = count + 1
	end
	printf("$GRN$$REV$$HIB$[lua] minimap 执行完毕, 总共有 %d 个房间出口更新$NOR$", count)


end)
close_trigger("lua_minimap_done")

add_alias('lua_mini', function(p)
    -- 备份设置
    
    lua_backup_walk_speed()

    walk.step_count = 1
    walk.step_wait = 500

    lua_gtset_room_list = {}
    lua_gtset_room_list['start'] = 1
  
	lua_mini_diff = {}
    lua_exit_diff = {}


	open_trigger("lua_minimap_done")
	open_trigger("lua_minimap_walk_finish")
    open_trigger("lua_minimap_walk_fail")

    retryCount = 3
    target_set(p[-1])
    exe("walk_set_go")

end)
