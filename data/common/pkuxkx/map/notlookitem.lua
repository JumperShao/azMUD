-- 判断一个物品是否需要look
local no_look_list = {}

function valid_item_to_look(name, id)

    if (not string.find(id, " ")) then return false end      -- id中没有空格

    -- 房间原生obj不看
    if curRoom.id ~= 0 and rooms[curRoom.id] and rooms[curRoom.id].objs then 
        for obj_name, obj_id in pairs(rooms[curRoom.id].objs) do
            if obj_id == id then return false end
            if obj_name == name then return false end
        end
    end

    -- -- 地区名, 房间名 + 百姓, 平民
    local title = curRoom.obj_detail[id].title
    if (title == string.format("%s百姓", curRoom.name)) then return false end
    if (title == string.format("%s平民", curRoom.name)) then return false end

    if (curRoom.id ~= 0) then 
        local str 
        str = string.format("%s百姓", rooms[curRoom.id].area)
        if (title == str) then return false end
        str = string.format("%s平民", rooms[curRoom.id].area)
        if (title == str) then return false end
    end

    -- 是不是no_look_list里面的, 大部分是花...
    if no_look_list[name] and (no_look_list[name] == id) then return false end

    -- 其他需要排除的...
    if (string.sub(id, -7) == ' shitai') then return false end -- 峨嵋师太

    -- 各种蛇
	if (string.find(name, '蛇$') and string.find(id, "she$")) then return false end
	if (string.find(name, '蛇$') and string.find(id, "snake$")) then return false end

	if string.find(name, '树$') then return false end
	if string.find(name, '大轮寺.*喇嘛') then return false end
	if string.find(name, '雪山新月刀') then return false end
	if string.find(name, '铅轮') then return false end
	if string.find(name, '玉峰针') then return false end
	if string.find(name, '金吾卫') then return false end
	if string.find(name, '珊瑚白菜') then return false end
	if string.find(name, '菠菜粉条') then return false end
	if string.find(name, '龙象法杵') then return false end
	if string.find(name, '斗篷') then return false end
	if string.find(name, '柏树') then return false end
	if string.find(name, '蛇胆') then return false end
	if string.find(name, '晾鱼架') then return false end
	if string.find(name, '武将') then return false end
	if string.find(name, '士兵') then return false end

	if string.find(name, '火铜') then return false end
	if string.find(name, '石炭') then return false end
	if string.find(name, '闪银') then return false end
	if string.find(name, '玄冰') then return false end
	if string.find(name, '陨铁') then return false end
	if string.find(name, '紫金') then return false end
	if string.find(name, '竹子') then return false end
	if string.find(name, '汉将军张飞碑') then return false end
	if string.find(name, '达扎路恭纪功碑') then return false end
	if string.find(name, '碑碣') then return false end
	if string.find(name, '杂物') then return false end
	if string.find(name, '武将') then return false end
	if string.find(name, '香炉') then return false end
	if string.find(name, '红玫瑰') then return false end

    return true

end

local function no_look_id_read()

    -- local filename = "no_look_id.txt"

    -- local fp = io.open(filename)			
    -- if fp == nil then 
    --     printf("[lua] 无法打开 %s, 请修改lua中的文件位置.", filename)
    --     return
    -- end
    -- fp:close()

    -- local count = 0

    -- for line in io.lines(filename) do 
    --     --printf("[file] %s", line)
    --     if (string.find(line, '.*:.*')) then
    --         local name, idStr
    --         _, _, name, idStr = string.find(line, '(.*):(.*)')
    --         no_look_list[name] = idStr
    --         count = count + 1
    --     end
    -- end
    --printf("[lua] 花朵数据加载完毕, 共加载%d个记录.", count)

end

no_look_id_read()