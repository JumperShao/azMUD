-- 2024/04/23 通过走路建立地图
--[[
    room_catch  开始捕获房间, 走动就好
    room_catch_off 停止.
]]

local roomStartID = 0;
local roomArea = "none"
local roomLast = 0;
local roomMove = 0;

local roomAlwaysCreate = 0;  -- 1: 碰到同样的房间名, 总是建立新的房间

function lua_set_roomlink(from,to,dir) --设置房间链接
    if from and to and rooms and rooms[from] and rooms[to] then
        rooms[from].exits[dir] = to -- 添加新的路径
        printf(">>> link: %s(%d) >>> %s >>> %s(%d)", gbk_format("%10s", rooms[from].name), from, dir, gbk_format("%10s", rooms[to].name), to)
    end
end

function roomid_inc(inval)
    local outval = inval + 1
    local r = outval % 10;
    if r > 7 then
        outval = outval + 10 - r;
    end
    return outval
end


add_trigger('room_catch','<GA RoomInfo>.*id: (.*)<',function()		
    
    local lua_last_move_dir = ""

    if (user_last_cmd == "l") or (user_last_cmd == "look") then 
        roomLast = 0        -- 更新当前房间或者建立当前房间
    elseif (is_fangxiang(user_last_cmd) == true) then 
        lua_last_move_dir = get_short_fangxiang(user_last_cmd)
        Print("  >>> 上一步方向: ".. lua_last_move_dir)
    
    else
        -- 不是走路命令, 直接返回
        return
    
    end

    local same = 1;
    local n,gps_table = get_room_id(curRoom.name,curRoom.desc,curRoom.exit,curRoom.minimap) -- 获得gps房间号


    if n == 0 then
        same = 0;
        -- print('$RED$位置确认失败')
        -- print(color.CYN..'  name = $YEL$"'..curRoom.name..'"')
        -- print(color.CYN..'  desc = $YEL$"'..curRoom.desc..'"')
        -- print(color.CYN..'  exits = $YEL$"'..curRoom.exit..'"')
        -- print(color.CYN..'  nearby = $YEL$"'..curRoom.minimap..'"')
        -- print('$RED$位于:'..color.HIW..table.concat(gps_table,'|'))		
    else
        -- print('$HIG$位置确认成功')
        if curRoom.name == rooms[n].name then
            print('$HIG$  name = $CYN$"'..curRoom.name..'"' .. '  area = ' .. rooms[n].area)--..'$HIG$ ok')
        else
            print('$HIG$  name = $CYN$"'..curRoom.name..'"')
            print('$RED$  nameDB $YEL$"'..rooms[n].name..'"')--..'$HIG$ ok')				
            same = 2
        end
        if (room_location_checkdesc(curRoom.desc, n)) then
        --if curRoom.desc == rooms[n].desc then
           print('$HIG$  desc = $CYN$"'..curRoom.desc..'"')--..'$HIG$ ok')
        else
           print('$HIG$  desc = $CYN$"'..curRoom.desc..'"')
           print('$RED$  descDB $YEL$"'..rooms[n].desc..'"')
           same = 3        
        end
        if curRoom.exit == rooms[n].links then
           print('$HIG$  exits = $CYN$"'..curRoom.exit..'"')--..'$HIG$ ok')
        else
           print('$HIG$  exits = $CYN$"'..curRoom.exit..'"')
           print('$RED$  --exitsDB $YEL$"'..rooms[n].links..'"')
           same = 4
        end
        
        if curRoom.minimap == rooms[n].relation then
           print('$HIG$  nearby = $CYN$"'..curRoom.minimap..'"')--..'$HIG$ ok')
        else
           print('$HIG$  nearby = $CYN$"'..curRoom.minimap..'"')
           print('$RED$  --nearbyDB $YEL$"'..rooms[n].relation..'"')
           same = 5
        end



        -- if (same == 1) and ((rooms[n].name == '城墙脚下') or (rooms[n].name == '山间小路') or (rooms[n].name == '青石官道')) and (rooms[n].area ~= roomArea) then
        --     same = 6
        -- end

        -- if (rooms[n].name == '城墙脚下') then
        --     same = 6
        -- end


    end

    if ((same ~= 1) or (roomAlwaysCreate == 1)) then 
        printf("$HIR$   >>> 此房间不存在一样的 " .. same .. " <<<$NOR$")
        rooms[roomStartID] = {}
        rooms[roomStartID].id = roomStartID
        rooms[roomStartID].name = curRoom.name
        rooms[roomStartID].desc = curRoom.desc
        rooms[roomStartID].area = roomArea
        rooms[roomStartID].links = curRoom.exit
        rooms[roomStartID].relation = curRoom.minimap

        rooms[roomStartID].cost = 0
        rooms[roomStartID].weight = {}
        rooms[roomStartID].exits = {}
        rooms[roomStartID].objs = {}


        -- 把这个房间也放到room_name_maping中, 让后续的房间定位能访问这个新加的房间. 

        room_name_maping[curRoom.name] = room_name_maping[curRoom.name] or {}
        table.insert(room_name_maping[curRoom.name], roomStartID)

        -- 这里, 也设定当前房间id
        curRoom.id = roomStartID
        

        if (curRoom.outdoor == 1) then
            rooms[roomStartID].outdoor = 1
            printf("   >>> 此房间为户外房间 <<<$NOR$")
        end
        
        -- 设定2个房间的联通
        if (roomLast ~= 0) then
            lua_set_roomlink(roomLast, roomStartID, lua_last_move_dir)
            lua_set_roomlink(roomStartID, roomLast, get_fan_fangxiang(lua_last_move_dir))
        end
        
        printf("$HIR$>>> id: %d name: %s <<<$NOR$", rooms[roomStartID].id, rooms[roomStartID].name)
        
        roomLast = roomStartID
        roomStartID = roomid_inc(roomStartID)
    else
        printf("$HIG$   >>> 此房间ID: %d, Last: %d <<<$NOR$", n, roomLast)
        -- 也更新一下房间信息, 用来刷新错误问题
        rooms[n].desc = curRoom.desc
        rooms[n].relation = curRoom.minimap

        if (roomLast ~= 0) then
            lua_set_roomlink(roomLast, n, lua_last_move_dir)
            lua_set_roomlink(n, roomLast, get_fan_fangxiang(lua_last_move_dir))
        end
        roomLast = n;
    end

end)

close_trigger("room_catch")

add_alias('room_catch',function(p)
  
    if (p[1] == '') then
        -- 这里找最大的房间号的区域名称.
        local areaMax = 0;
        for id, room in pairs(rooms) do
            if ((id > areaMax) and (areaMax ~= room.area)) then 
                roomArea = room.area;
                areaMax = id;
                --printf("new max, id:%d, area: %s", id, roomArea)
            end
        end    
    else
        roomArea = p[1]
    end

    local count = 0;
    local maxID = 0;
    local newArea = 1;
    for id, room in pairs(rooms) do
        if (roomArea == room.area) then
            newArea = 0;
        end
        if (id > maxID) then 
            maxID = id;
        end;
        count = count + 1
    end

    if (newArea ==  1) then 
        --roomStartID = math.floor(maxID / 1000 + 1) * 1000
        roomStartID = roomid_inc(maxID)      -- 直接加, 不空id
    else
        roomStartID = roomid_inc(maxID)
    end

    uniqueRoom = {} -- 关闭掉单一房间定位.

    printf("总共 %d 个房间, 最大ID: %d, 起始ID: %d, 区域: %s", count, maxID, roomStartID, roomArea)  -- 6767个房间, 2023.7.13

    roomLast = 0;

    open_trigger("room_catch")

    exe("unset brief");
    Printf("   >>> 开启抓房间 <<<")    
    printf("总共 %d 个房间, 最大ID: %d, 起始ID: %d, 区域: %s, 起始房间: %d", count, maxID, roomStartID, roomArea, roomLast)  -- 6767个房间, 2023.7.13

end)

add_alias('room_catch_off',function()
  
    close_trigger("room_catch")
    --exe("unset map_detail;unset area_detail");
    map_unique_roomname_mark() -- 重建单一房间. 
    Printf("   >>> 关闭抓房间 <<<")

end)

add_alias('room_catch_id',function(p)
    local id = tonumber(p[1])
    roomStartID = id;
    printf("设置起始房间id为: %d", roomStartID) 
end)


add_alias('room_catch_last',function(p)
    local id = tonumber(p[1])
    roomLast = id;
    printf("设置roomLast为: %d", roomLast) 
end)

add_alias('room_catch_always',function(p)
    local id = tonumber(p[1])
    roomAlwaysCreate = id;
    printf("设置roomAlwaysCreate为: %d", roomAlwaysCreate) 
end)




add_alias('room_bws_clear',function(p)
    for id, room in pairs(rooms) do
        if room.area == "霸王山" then
            rooms[id] = nil
        end
    end
    printf("霸王山地图已清除. 如需保存到文件, 请使用 sr 命令.")
end)


add_alias('room_check_exits', function(p)
    for id, room in pairs(rooms) do
        --if (room.id >= 30000) then
        if (room.area == p[1]) or (p[1] == '') then
            local list = {}
            local str = room.links
            -- 使用 gmatch 函数遍历字符串中的每个子串
            for item in str:gmatch("[^;]+") do
                -- 将每个子串添加到列表中
                table.insert(list, item)
            end
            
            -- 打印列表
            for i, v in ipairs(list) do
                if (room.name == '云麓宫') or (room.name == '栖凤渡') or (room.name == '长沙府')  or  (room.id == 32023) or (room.id == 30096) or (room.id == 30114) then 

                else 
                    if (room.exits[get_short_fangxiang(v)] == nil) and (room.exits["go "..get_short_fangxiang(v)] == nil) and (room.exits["cross_repeat "..get_short_fangxiang(v)] == nil) then
                        printf(">> %d %s 没有定义出口 %s" , id, room.name, v)
                    end
                end
            end
        end
    end
    printf("done!")

end)


add_alias('room_area_clear',function(p)
    if (p[1] == '') then
        printf("请指定要清除的区域名称, 例如: room_area_clear 霸王山")
        return
    end
    for id, room in pairs(rooms) do
        if room.area == p[1] then
            rooms[id] = nil
        end
    end
    printf("%s地图已清除. 如需保存到文件, 请使用 sr 命令.", p[1])
end)
