-- 房间信息抓取, 处理.  jumper, 2024.11.14

-- 房间名称信息抓取, 是房间信息处理的开始触发入口.
--鼓楼 -  ★


local function curRoomClear()
    curRoom = {}  -- 当前房间信息
    curRoom.id = 0
    curRoom.name = ""
    curRoom.minimap = ""
    curRoom.minimap_raw = ""
    curRoom.desc = ""
    curRoom.exit = ""
    curRoom.exitBitmap = 0
    curRoom.markdown = ""
    curRoom.objs = {}               -- key是name, 值是id
    curRoom.outdoor = 0
    curRoom.syq_mark = ""           -- 抓到的宋远桥任务标志
    curRoom.obj_detail = {}         -- key是id, 值是title, nick, name
end

curRoomClear();
curRoom.move_flag = 0           --

local room_info_catch = ""
local room_desc_catch_done = 0
local room_minimap_catch = ""
local room_minimap_catch_raw = ""
local room_exits_catch_done = 0
local room_exits_multi = ""
local room_4space_buffer = ""       -- 记录下所有4空格开始的内容, 用于后续处理. 目前用来处理Brief 3时候的item信息.

local room_ga_flag = 0

lastRoom = {id = 0, name = ""}


local function trim_fixed10(s)
    -- 按 "<CR>" 分割
    local parts = {}
    for part in (s .. "<CR>"):gmatch("(.-)<CR>") do
        table.insert(parts, part)
    end

    -- 去掉每行里最前面出现的 10 个空格，不要求一定在字符串开头
    for i, line in ipairs(parts) do
        line = line:gsub(string.rep(" ", 10), "", 1)
        parts[i] = line
    end

    -- -- 补足至少 5 行
    -- while #parts < 5 do
    --     table.insert(parts, "")
    -- end

    -- 拼回去
    return table.concat(parts, "<CR>")
end

--  d[-_-]b ③ 
-- 2025.09.28, 部分房间, 房间名后面2个空格...
add_trigger("room_name_catch", "^(\\S*)  ?- ($|/|杀戮场|\\[| ★| ☆| d\\[\\-_\\-\\]b)", function(param)

    --通过look方向触发的, 不处理.     
    if (string.match(user_last_cmd, "^l +[^ ]+")) or (string.match(user_last_cmd, "^look +[^ ]+")) then
        local lookitem = string.match(user_last_cmd, "%s(.+)")
        if is_fangxiang(lookitem) then 
            -- 这里是通过look方向触发的
            return
        end
    end

    room_info_catch = ""        --捕获信息清空
    room_desc_catch_done = 0
    room_exits_catch_done = 0
    room_4space_buffer = ""

    room_ga_flag = 1

    --Printf(">>>RoomName: %s", param[1])
    curRoomClear();

    -- 这里倒抓若干行, 去取minimap, 基础思想, mini-map每行开始都有10个以上的空格. 不符合这个, 就不是minimap. 
    room_minimap_catch = ""
    room_minimap_catch_raw = ""

    for i=2,10 do
        if (string.find(line[i], "^          ")) then
            -- 这里, 是小地图的内容, 直接抓取.
            room_minimap_catch = string.format("%s%s", trim(line[i]), room_minimap_catch)
            room_minimap_catch_raw = string.format("%s<CR>%s", rawline[i], room_minimap_catch_raw)
            --Printf(">>>Minimap: %s", room_minimap_catch)
        else
            --Printf(">>> clear minimap  (%s) <<<", room_minimap_catch)
            -- 这里, 不是小地图的内容, 停止.
            break;
        end
    end

    curRoom.minimap = room_minimap_catch
    curRoom.minimap_raw = trim_fixed10(room_minimap_catch_raw)
    curRoom.name = param[1]
    curRoom.markdown = string.match(line[1], "d%[%-_%-%]b (...)") or ""

    -- 看看是什么模式.  包含[]的, 是area_detail模式.
    -- if (string.find(line[1], "%[")) then 
    --     curRoom.map_mode = 1
    -- else
    --     curRoom.map_mode = 0
    -- end

    -- --Printf(">>>mapMode: %d", curRoom.map_mode)

    -- -- 如果是唯一名称房间, 直接设置id
    local id = uniqueRoom[curRoom.name]
    if (id ~= nil) then 
        --Printf("   >>>room id: %d", id)
        curRoom.id = id
        -- 是否户外处理, 都收集好后, 就去掉
        if (string.find(line[1], " - %[......%]")) then 
            curRoom.outdoor = 1
        end
    end 

    -- 开抓!
    open_trigger("room_info_process")
end)

local function room_is_4space_begin(str)
    if string.match(str, "^    [^ ]+") then
        return true
    end
    return false;
end

local function name_id_ana(str, mode)

    local name, id 
    if mode == 0 then
        -- 标准模式
        name, id = string.match(str, "    (.*)%((.*)%)")
    else
        -- 西域模式
        name, id = string.match(str, "│(.*)%((.*)%)")
    end
    if (name ~= nil) then 
        -- -- 最后一个空格后面的内容取出来.
        -- name = string.match(name, ".*%s(.*)") or name
        -- -- 如果存在], 则取]后面的内容
        -- name = string.match(name, ".*%」(.*)") or name
        -- -- 这里没有处理 一队, 两个之类的情况
        -- curRoom.objs[name] = string.lower(id)
        -- --Printf("    >>>obj: %s(%s)", name, id)

        local title = ""
        local nick = ""
        local t1, t2
        -- 最后一个空格后面的内容取出来.
        t1, t2 = string.match(name, "(.*)%s(.*)")
        if t1 ~= nil then 
            title = t1
            name = t2
        end
       
        -- 如果存在], 则取]后面的内容
        t1, t2 = string.match(name, "%「(.*)%」(.*)")
        if t1 ~= nil then 
            nick = t1
            name = t2
        end

        id = string.lower(id)
        -- 这里没有处理 一队, 两个之类的情况
        curRoom.objs[name] = id
        --Printf("    >>>obj: T:%s N:%s %s(%s)", title, nick, name, id)

        curRoom.obj_detail[id] = {title = title, nick = nick, name = name}


    end 
end

local function set_ls_cur_room_info()
    local tbl = {}

    table.insert(tbl, "cur_room")
    table.insert(tbl, "")


    table.insert(tbl, "cur_room.id")
    table.insert(tbl, curRoom.id)

    table.insert(tbl, "cur_room.name")
    table.insert(tbl, curRoom.name)        

    table.insert(tbl, "cur_room.area")
    if (curRoom.id == 0) then 
        table.insert(tbl, "")
    else
        table.insert(tbl, rooms[curRoom.id].area)
    end

    table.insert(tbl, "cur_room.desc")
    table.insert(tbl, curRoom.desc)

    table.insert(tbl, "cur_room.exit")
    table.insert(tbl, curRoom.exit)

    table.insert(tbl, "cur_room.exit")
    table.insert(tbl, curRoom.exit)

    table.insert(tbl, "cur_room.minimap_raw")
    table.insert(tbl, curRoom.minimap_raw)

    table.insert(tbl, "cur_room.items")
    table.insert(tbl, "")

    local item_list = {}
    for name, id in pairs(curRoom.objs) do 
        table.insert(tbl, string.format("cur_room.items.%s", name))
        table.insert(tbl, id)
        table.insert(item_list, string.format("%s(%s)", name, id))
    end

    table.insert(tbl, "cur_room.item_list")
    local item_list_str = table.concat(item_list, "<cr>")   -- 这里, SetVar不能保存有回车的内容, 所以用<cr>分隔. 在ls里面替换
    if (item_list_str == "") then 
        item_list_str = "<无物品>"
    end
    table.insert(tbl, item_list_str)
    
    SetVar(unpack(tbl))		-- 一次发送.
end

local function set_room_outdoor(id)
    -- 收集的差不多了, 关闭掉了    
    -- if rooms[id] == nil then return end
    -- rooms[id].outdoor = 1
end

add_trigger("room_info_process", "^(.*)$", function(p)
    local catchStr = p[1]

    -- 可能影响的干扰信息
    if (string.find(catchStr, "GMCP")) then 

        if (string.find(catchStr, "GMCP.*dir")) then 
            --Printf(">>>> gmcp move flag set to 1! <<<")
            curRoom.move_flag = 1       -- 设置为移动过...
        end

        -- 这里, 如果是GMCP MOVE信息, 可以用来补充出口信息.
        if curRoom.exit ~= "" then return end -- 已经有出口信息, 不用重复计算了. 

        local dirs = {}
        local dir_block = string.match(catchStr, 'Move.*"dir"%s*:%s*%[(.-)%]')

        if dir_block then
            for d in string.gmatch(dir_block, '"(.-)"') do
                table.insert(dirs, d)   -- 已经没有双引号了
            end

            -- 按字符排序（字典序）
            table.sort(dirs)

            -- 用 ; 串起来
            curRoom.exit = table.concat(dirs, ";")
            --Printf(">>> GMCP set exit: %s", curRoom.exit)
        end

        return
    end

    if (catchStr == "") and (rawline[1] == "") then 
        -- 空行, 跳过
        return  
    end

    if room_desc_catch_done == 0 then 
        -- 这里, 要处理一下宋远桥任务的干扰信息  2026/02/02
        local rawStr = rawline[1]   -- 当前行的原始内容
        local patt2 ='%[4.;1m( *)%[2;37;0m'
        local patt = patt2 .. patt2 .. patt2 .. patt2 .. patt2
        local s, e, spc = string.find(rawStr, patt)
        if (s ~= nil) then 
            --Printf(">>>干扰信息, %d个空格", #spc)
            catchStr = catchStr:sub(#spc * 5 + 1)

            -- 这里, 顺便把宋远桥任务的标志也过滤出来
            local line2 = rawStr
            line2 = string.gsub(line2, '', '')
            
            --Print(line2)
            line2 = string.gsub(line2, '%[47;1m *%[2;37;0m', '0');
            line2 = string.gsub(line2, '%[4.;1m *%[2;37;0m', '1');
            line2 = trim(line2)
            line2 = string.sub(line2, 1, 5)
            curRoom.syq_mark = string.format("%s%s", curRoom.syq_mark, line2 )

        end
    end

    if (catchStr == "") then 
        -- 这里, 处理完干扰后, 是空行的话, 跳过
        return  
    end


    if (room_exits_multi ~= "") then
        -- 这里, 是多行出口后的跟着的内容, 合成一个完整行后, 交下面的常规代码处理
        catchStr = string.format("%s%s", room_exits_multi, catchStr)
        room_exits_multi = ""
        --Printf("Multi: %s", catchStr)
    end


    --Printf("<catch> <%s>", catchStr)
    if room_is_4space_begin(catchStr) then

        -- 是否户外处理, 都收集好后, 就去掉
        if string.match(catchStr, "^    「......」") then 
            curRoom.outdoor = 1
        end

        -- 这里, 默认所有房间都有出口信息. 碰到出口信息, desc就结束.
        -- 描述结束内容查找.
        if string.match(catchStr, "^    这里没有任何明显的")
        or string.match(catchStr, "^    这里明显的出口有")
        or string.match(catchStr, "^    这里明显的方向有")
        or string.match(catchStr, "^    这里唯一的出口有")
        or string.match(catchStr, "^    这里唯一的方向有")
        or string.match(catchStr, "^    浓雾中你")
        or string.match(catchStr, "^    「......」")
        or string.match(catchStr, "^    你可以看看")
        or string.match(catchStr, "^    一片浓雾中，什么也看不清") then
            --Printf(">>> Desc End !!!!! %s", catchStr)
            curRoom.desc = room_info_catch
            room_desc_catch_done = 1
            --room_exits_catch_done = 1
            if (curRoom.minimap ~= "") then 
                --Printf("<Room  Map: %s>", curRoom.minimap)
            end
            --Printf("<Room Desc: %s>", curRoom.desc)
        end

        -- 这里, 只有还没抓过, 才开始抓, 如果已经抓了, 又碰到4个空格开始的, 则不是需要的desc 
        if (room_info_catch == "") and (room_desc_catch_done == 0) then 
            room_info_catch = trim(catchStr)
            --Printf("<First catch> %s", room_info_catch)
        end

        -- -- 2026.3.29 更新后, 所有描述, 都4个空格开头了. 
        -- if (room_desc_catch_done == 0) then 
        --     -- 已经开始抓了, 再继续抓
        --     room_info_catch = string.format("%s%s", room_info_catch, trim(catchStr))
        --     --Printf("<Continue Catch> %s", room_info_catch)
        -- end
 
        --     浓雾中你依稀觉得似乎可以通往 north方向。

        -- 这里, 处理出口信息. 
        -- 这里(明显的|唯一的)(方向|出口|出路)(有|是)(.*)。
        local dir_str = ""
        local params = { Regex(catchStr, "这里(明显的|唯一的)(方向|出口|出路)(有|是)(.*)。") }
        if (params[5] ~= nil) then
            dir_str = params[5] 
        end
        -- 各种其他情况的处理
        if (dir_str == "")  then
            local params = { Regex(catchStr, "浓雾中你.*通往(.*)方向。") }
            if (params[2] ~= nil) then
                dir_str = params[2]
            end
        end

        if (dir_str == "")  then
            if (string.find(catchStr, "这里没有任何明显的")) then
                --Printf(">>> 没有出口! <<<")
                room_exits_catch_done = 1
            else 
                -- 这里, 需要增加一下出口信息被分成2行的情况...
                local params = { Regex(catchStr, "这里(明显的|唯一的)(方向|出口|出路)(有|是)") }
                if (params[1] ~= "0") then
                    -- 这里, 被分成2行了. 保存当前行内容, 设置标记.
                    --Printf("multi!!!!")
                    room_exits_multi = catchStr
                end
                
                params = { Regex(catchStr, "浓雾中你.*出口") }
                if (params[1] ~= "0") then
                    -- 这里, 被分成2行了. 保存当前行内容, 设置标记.
                    --Printf("multi!!!!")
                    room_exits_multi = catchStr
                end

            end
        end

        if (dir_str ~= "") then
            room_exits_catch_done = 1

            local exits = {}
            for k in string.gmatch(dir_str,'(%a+)') do
               table.insert(exits, k)
            end
            table.sort(exits)
            curRoom.exit = table.concat(exits,';')
            if string.sub(curRoom.exit, 1, 1) == ";" then
                curRoom.exit = string.sub(curRoom.exit, 2)
            end
            
            -- Printf("<Room Exit: %s>", curRoom.exit)
            -- Printf("<Room desc: %s>", curRoom.desc)
            -- Printf("<Room minimap: %s>", curRoom.minimap)

        end
        
        -- 各种房间内的object抓取,  这里object的定义是 XXXXX(<id>)这样的形式. 
        if (room_exits_catch_done == 1)  then 
            name_id_ana(catchStr, 0)
        end

        room_4space_buffer = string.format("%s\n%s", room_4space_buffer, catchStr)

    else
        --Printf("<Not 4 space!!!>")

        -- 如果已经抓过出口, 再碰到不是4个空格开头的文字, 就不是房间内物品了. 
        if (room_exits_catch_done == 1) then 
            close_trigger("room_info_process")
        end 

        -- 这里, 如果开头字符不是非空, 则不是有效的desc了. 
        if ((#catchStr == 0) or (string.sub(catchStr, 1, 1) == " ")) and (room_info_catch ~= "") then 
            room_desc_catch_done = 1
        end

        if (room_info_catch ~= "") and (room_desc_catch_done == 0) then 
            -- 已经开始抓了, 再继续抓
            room_info_catch = string.format("%s%s", room_info_catch, trim(catchStr))
            --Printf("<Continue Catch> %s", room_info_catch)
        end
    end

end)

close_trigger("room_info_process")

function lua_room_ga_process()
    if (room_ga_flag == 1) then 

        room_ga_flag = 0
        room_minimap_catch = ""
        room_minimap_catch_raw = ""

        close_trigger("room_info_process")

        if (curRoom.id == 0) then
            -- 这里, 看看是不是有足够数据去抓一下房间id... 这里, 只要有desc或者minimap, 就去抓
            if (curRoom.desc ~= "") or (curRoom.minimap ~= "") then
                curRoom.id = get_room_id(curRoom.name, curRoom.desc, curRoom.exit, curRoom.minimap)
            end
           
            -- 这里, 定位不了的话, 如果没有移动过, 房间名没变, 则认为还是原来位置...
            if (curRoom.id == 0) and (curRoom.move_flag == 0) and (curRoom.name == lastRoom.name) then 
                --Printf(">>>>> 未定位, 未移动, 设置为原来id: %d, %s", lastRoom.id, curRoom.name)
                curRoom.id = lastRoom.id
            end

        end

        if (curRoom.id ~= 0) then 
            curRoom.move_flag = 0
            lastRoom.name = curRoom.name
            lastRoom.id = curRoom.id
        end

        -- 这里, 处理一下brief 3的情况, 没有出口信息时候的item抓取, 通过缓存的内容过来处理
        if (room_exits_catch_done == 0) then 
            -- 把room_4space_buffer按回车拆分, 然后处理. 
            for line in string.gmatch(room_4space_buffer, "([^\n]+)") do
                name_id_ana(line, 0)
            end
        end


        if (curRoom.id ~= 0) and (curRoom.outdoor == 1) then 
            set_room_outdoor(id)
        end

        set_ls_cur_room_info()      -- 把房间信息设置到ls的变量里面去.
        
        -- 下面这个隐藏显示的内容, 可以作为各种机器的触发, 这个在房间信息抓完后显示, 可以提供对应的房间信息
        -- 同时, 也在lordstar端更新了cur_room这个变量供使用
        printf("<GA RoomInfo> name: %s, id: %d<hidden>", curRoom.name, curRoom.id)
        -- --这里, Debug用, 显示一下房间信息.
        -- printf(">>>Room.id: %d, Room.name: %s", curRoom.id, curRoom.name)
        -- printf(">>>  minimap: %s", curRoom.minimap)
        -- printf(">>>     desc: %s", curRoom.desc)
        -- printf(">>>    exist: %s", curRoom.exit)
        -- printf(">>>   object:")
        -- for name, id in pairs(curRoom.objs) do
        --     printf(">>>         %s(%s)", name, id)
        -- end
    end
end


-- GA挂接
azmud.on("onGA", function()
    lua_room_ga_process()
end)


-- 显示抓取的当前房间信息
add_alias("cr", function()
    printf("$HIG$当前房间信息$NOR$")
    if (curRoom.id == 0) then 
        printf("  %s", curRoom.name)
    else
        printf("  %s %s (%d) ", rooms[curRoom.id].area, curRoom.name, curRoom.id)
    end
    printf("  地图: %s", curRoom.minimap)
    printf("  描述: %s", curRoom.desc)
    printf("  出口: %s", curRoom.exit)
    printf("  物品:")
    for name, id in pairs(curRoom.objs) do 
        local title = curRoom.obj_detail[id].title
        local nick = curRoom.obj_detail[id].nick
        printf("        %s(%s)    %s %s", name, id, title, nick)
    end

    if curRoom.syq_mark ~= "" then 
        printf("  宋远桥mark: %s", curRoom.syq_mark)
    end

end)


function get_room_item()
	local str = ""
    for name, id in pairs(curRoom.objs) do 
        if valid_item_to_look(name, id) then 
		    str = str .. "|" .. id;
        end
    end
	return string.sub(str, 2) or "";

end



--[[
┌───南大街──────────────────────────────┐
│这里是乌垒城的南大街。街道宽阔，两侧是民居和一些小商铺。南面不远处就是南│
│门，时有从南道而来的商队经过。西面是一座佛寺，传来悠扬的诵经声。北面是中│
│心广场。                                                                │
│                                                                        │
│出口：南门(s) 、烽火台下(n) 、铁匠铺(e) 、胡人民居(se)、乌什吐尔寺(w)   │
└─────────────────────────[春风] [城内] ────┘
<GA> <s> 1, 15:09:53 

┌───~ 黄土路 ~────────────────────────────┐
│这是一段黄土路，两侧的景色几乎完全没有变化，除了天上盘旋的秃鹫之外，你几│
│乎看不到任何活物。                                                      │
│                                                                        │
│远方：n ～姑墨城 s～废弃河道                                            │
└────────────────────- 春雨 - [野外] [未定义]────┘

┌───酒肆───────────────────────────────┐
│这是一家胡人开的酒肆。店内摆着几张低矮的木桌，坐榻上铺着羊毛毡。墙上挂着│
│葡萄架，空气中弥漫着葡萄酒的香气。几个胡商正在此饮酒作乐，有的吹奏着羌笛│
│，有的击打着手鼓。店主是个络腮胡子的胡人，热情地招呼着客人。            │
│                                                                        │
│出口：东大街(n)                                                         │
│                                                                        │
│二位胡商(Hu shang)                                                      │
│酒肆主人(Jiulou zhuren)                                                 │
└────────────────────────[城内] [未定义] ────┘

┌───~ 废弃河道 ~───────────────────────────┐
│这是一段废弃河道，两侧的景色几乎完全没有变化，除了天上盘旋的秃鹫之外，你│
│几乎看不到任何活物。                                                    │
│                                                                        │
│远方：e ～丝绸之路 ne ～沙石路 w～黄土路                                │
│                                                                        │
│路牌(Lu pai)                                                            │
└────────────────────────- 春雨 - [野外] ────┘

┌───东门───────────────────────────────┐
│这里是乌垒州东门。城墙由黄土夯筑而成，历经风沙侵蚀，依然屹立不倒。城门洞│
│开，门楣上悬挂着" 乌垒" 二字的匾额，笔力苍劲。门外是一望无际的戈壁滩，驼│
│铃声时断时续。几名都护府的唐兵持矛守卫，盘查来往行人。西面是东大街，东面│
│可出城前往戈壁。                                                        │
│                                                                        │
│出口：驿站(s) 、戈壁滩(e) 、东大街(w)                                   │
│                                                                        │
│二位都护府兵丁(Duhufu bing)                                             │
└─────────────────────────[春风] [城内] ────┘

]]
add_trigger("room_catch_xiyu.exit", "^│(出口|远方|道路)：(.*)│$", function(p)
    room_ga_flag = 1
    curRoomClear();

    open_trigger("room_catch_xiyu.end")
end)

add_trigger("room_catch_xiyu.end", "^└.*┘$", function(p)
    close_trigger("room_catch_xiyu.end")

    local finish = 0
    local phase = 1  -- 1:item, 2:exit, 3:desc, 4:name
    local index = 2
    -- 这里, 开始倒序处理,  在出口信息后面, 都是item数据. 
    while (finish == 0) and (index < 20) do 
        local info = line[index]

        -- 这个要在最前面处理... 防止出口数据混进来. 
        if (phase == 3) then 
            -- 这里, 是desc的内容, 过滤掉开头的│和结尾的│, 然后拼接起来.
            local str = string.match(info, "^│(.*)│$")
            str = trim(str)
            curRoom.desc = string.format("%s%s", str, curRoom.desc)
        end


        --Printf(">>> %s <<<", info)
        if  (string.find(info, "^│出口：")) or
            (string.find(info, "^│远方：")) or
            (string.find(info, "^│道路："))
        then 
            -- │出口：黄土路(e) 、土路(w)                                               │
            local str = string.match(info, "：(.*) *│$")

            local exits = {}
            local mini_table = {}

            if (string.find(str, " 、")) then 
                -- 方式一, 按" 、"分割, 取出出口信息
                str = string.gsub(str, " 、", "_")

                for s in string.gmatch(str, "([^_]+)") do
                    local name, dir = string.match(s, "(.*)%((.*)%)")
                    --Printf("   exit: %s, room: %s", dir, name)
                    table.insert(exits, get_long_fangxiang(dir))
                    table.insert(mini_table, string.format("(%s)%s", dir, name))           
                end
        
            elseif (string.find(str, "～")) then 
            -- 方式二, 按" ～"分割, 取出出口信息
                str = string.gsub(str, " ～", "_")
                str = string.gsub(str, "～", "_")

                for s in string.gmatch(str, "([^ ]+)") do
                    local dir, name = string.match(s, "(.*)_(.*)")
                    --Printf("   exit: %s, room: %s", dir, name)
                    table.insert(exits, get_long_fangxiang(dir))
                    table.insert(mini_table, string.format("(%s)%s", dir, name))           
                end
            else
                -- 方式三, 只有一个出口, 直接取出出口信息
                local name, dir = string.match(str, "(.*)%((.*)%)")
                --Printf("   exit: %s, room: %s", dir, name)
                table.insert(exits, get_long_fangxiang(dir))
                table.insert(mini_table, string.format("(%s)%s", dir, name))

            end

            table.sort(exits)
            table.sort(mini_table)
            curRoom.exit = table.concat(exits,';')
            curRoom.minimap = table.concat(mini_table, ";")

            phase = 3
        end

        if (string.find(info, "^┌─.*─┐")) then 
            finish = 1
            phase = 4
        end

        if (phase == 1) then 
            name_id_ana(info, 2)
        end


        if (phase == 4) then 
            local str = info;
            str = string.gsub(str, "┌", "")
            str = string.gsub(str, "┐", "")
            str = string.gsub(str, "~ ", "")
            str = string.gsub(str, " ~", "")
            str = string.gsub(str, "─", "")    
            str = string.gsub(str, "㊣", "")
            curRoom.name = trim(str)        
        end

        index = index + 1
    end

    --Printf(">>>> Room Catch End! %s index: %d <<<<", curRoom.name, index)

end)
close_trigger("room_catch_xiyu.end")