-- 特殊路径 拦路人 迷宫
var = var or {}

crush_name = ""

add_alias("after_crush",function()
	keepwalk()
end)

add_alias("crush",function(params)
	
	local crush = params[-1] or ""
	local myexp = gmcp.status.combat_exp or 10000

	--printf(">>>> crush %s <<<<", crush)


	if crush == "busy" then					--走路有busy	-- crush busy
		walk_wait(1,function()
			check_busy(function()
				exe("after_crush")
			end)
		end)
	elseif string.find(crush,"setcost") then   -- crush wait wd 等待某个方向
		exe("after_crush")
	elseif string.find(crush,"wait") then   -- crush wait wd 等待某个方向
	
		local dir=string.match(crush,"^wait (%S+.*)$")
	
		if dir~="" then
		--	crush_wait(dir)
			exe('cross_repeat '..dir)
		end
		
		
	elseif string.find(crush,"try") then   -- crush try wd 尝试进入某个方向
		
		local dir=string.match(crush,"^try (%S+.*)$")
		if dir~="" then
		--	crush_try(dir)
				exe('cross_try '..dir)
		end
		
	elseif string.find(crush,"killall") then   -- crush killall wd 有多个id不确定的拦路npc
		local dir=string.match(crush,"^killall (%S+.*)$")
		if dir~="" then
			crush_killall(dir)
		end
	elseif string.find(crush,"delay") then   -- crush delay 等待某个时间 crush delay 1.5;
		local t=string.match(crush,"^delay (%S+)$")
		t=tonumber(t) or 1
		exe('cross_delay '..t)
	else
		if curRoom.objs~=nil and next(curRoom.objs)~=nil then
			local check_guard = ""
			for k,v in pairs(curRoom.objs) do
				if string.find(k,"绝情谷护法弟子") and curRoom.name=="后堂" then
					check_guard = v
					crush_name = string.match(k,"%s(%S+)$")
					break
				end
				if crush == "snake" and string.find(v," she$") and not string.find(k,"昏迷不醒") then
					check_guard = "snake" --检查有没有
					crush_name = string.match(k,".*位(%S+)$") or string.match(k,".*」(%S+)$") or string.match(k,".*只(%S+)$") or string.match(k,".*条(%S+)$") or string.match(k,"%s(%S+)$") or  k
					break
				
				end
				
				if crush == v and not string.find(k,"昏迷不醒") then
					check_guard = v --检查有没有
					crush_name = string.match(k,".*位(%S+)$") or string.match(k,".*」(%S+)$") or string.match(k,".*只(%S+)$") or string.match(k,".*条(%S+)$") or string.match(k,"%s(%S+)$") or  k
					break
				end
			end

			if check_guard ~= "" then --有拦路的
				open_trigger("guard_1")
				open_trigger("guard_2")
				open_trigger("guard_3")
				open_trigger("guard_4")

				local must_kill = "kill"
				
				print("  拦路人:"..crush_name.."-->"..check_guard)

				cursh_id = check_guard

				open_trigger("guard_2")
				open_trigger("guard_4")
				if must_kill == "kill" then -- 必须杀死
					exe("unset ForcedAct;yield no")
					set_timer("killall", 5, function()
						-- 这里, 不继续杀, 直接走...
						close_trigger("guard_1")
						close_trigger("guard_2")
						close_trigger("guard_3")
						close_trigger("guard_4")
						del_timer("killall")
						exe("after_crush")
					end)
					
					if not cursh_id or cursh_id =="" then cursh_id = "kissme" end
					exe("do 2 kill "..cursh_id)
				
				else -- 可以只打昏
					exe("unset ForcedAct;yield no")

					set_timer("killall", 5, function()
						-- 这里, 不继续杀, 直接走...
						close_trigger("guard_1")
						close_trigger("guard_2")
						close_trigger("guard_3")
						close_trigger("guard_4")
				
						del_timer("killall")
						exe("after_crush")
					end)
					

					if not cursh_id or cursh_id =="" then cursh_id = "kissme" end
					if cursh_id ~= "kissme" then
						exe("do 2 kill "..cursh_id)
					end
				end
			else	-- 没有拦路的	
				crush_id=""
				exe("after_crush")
			end
		else
			exe("after_crush")
		end
	end
end)

add_alias("crushx",function(p) --crushx 针对中文拦路
	local name = p[-1]
	name = trim(name)
--  print(name)
	local kill_ids = {}
	for k,v in pairs(curRoom.objs) do
--   print(k .. v..name)
		if string.find(k,name) and string.find(v,' ') then
	--  print('？？？')
			table.insert(kill_ids,'crush '..string.lower(v))
		end
	end
	
	if next(kill_ids) == nil then
		keepwalk()
	else
		walk.route = table.concat(kill_ids,';') .. ';' .. walk.route
		keepwalk()
	end
end)

add_trigger("guard_2","^[> ]*这里没有(.*)。",function (params) -- 晕了
	local npc_id = trim(params[1])
    --  if npc_id == cursh_id then
	if line[2] and line[3] and (string.find(line[2],"你要吐纳多少点精血？") or string.find(line[3],"你要吐纳多少点精血？")) then
		close_trigger("guard_1")
		close_trigger("guard_2")
		close_trigger("guard_3")
		close_trigger("guard_4")
		del_timer("killall")
		cursh_id=""
		check_busy(function()
			if cursh_id and cursh_id=="xiao zhao" then keepwalk() end
			exe("after_crush")
		end)
	end
   --  end
end)

add_trigger("guard_3","^[> ]*这里没有\\s{0,2}xiao zhao 。",function()
   keepwalk()
end)

add_trigger("guard_4","^[> ]*(.*)武功惊人，想惹他，可要承担后果",function()
     exe("kill "..cursh_id)
end)
close_trigger("guard_1")
close_trigger("guard_2")
close_trigger("guard_3")
close_trigger("guard_4")
--*******************--
-- 走路busy
--*******************--

function crush_wait(dir)

	local crush_wait_dir=dir
	local crush_wait=nil
	add_trigger("crush_wait_1","^[> ]*(\\S{4,8}几乎没有路了，你走不了那么快。|此去往东是荒郊野岭，盗贼猛兽出没之地|吊桥还没有升起来，你就这样走了|你还在.*跋涉，一时半会恐怕走不出|你小心翼翼往前挪动，遇到艰险难行处，只好放慢脚步。|青海湖畔美不胜收，你不由停下脚步，欣赏起了风景。|这个方向过不去。|你小心翼翼往前挪动，生怕一不在意就跌落山下。|山路崎岖，你不得不停下来歇歇脚。)",function(p)
			crush_wait=true
	end)
	--add_trigger("crush_wait_2","^[> ]*\\S{1,2}正在【尝试路径】",function(p)
	add_trigger("crush_wait_2", "系统回馈：R:crush wait",function(p)
		if var.do_stop==nil or var.do_stop==0 then
			if not crush_wait then
				del_trigger("crush_wait_1")
				del_trigger("crush_wait_2")
				exe("after_crush")
			else
				crush_wait(crush_wait_dir)
			end
		end
	end)
	check_busy(function()
		alarm("input",2,function()
			exe(crush_wait_dir..";response R:crush wait")
		end)
	end)

end

--*******************--
-- 拦路npc id不固定
--*******************--
function crush_killall(dir)
	crush_wait_dir = dir
	crush_killall = nil

	add_trigger("crush_killall_1","^[> ]*(\\S+)挡住了你的去路。",function(p)
		if #p[1] < 9 then
			var.crush_killall = true
			Run("look;killall;")
		end
	end)

	add_trigger("crush_killall_2", "系统回馈：R:crush killall", function(p)
		if var.do_stop == nil or var.do_stop == 0 then
			if not var.crush_killall then
				del_trigger("crush_killall_1")
				del_trigger("crush_killall_2")
				del_trigger("crush_killall_3")
				exe("after_crush")
			else
				crush_killall(crush_wait_dir)
			end
		end
	end)

	--莱登巡抚旗牌官 魏坚杰(Wei jianjie)
	add_trigger("crush_killall_3","^    (\\S+) \\S+\\((.*)\\)",function(p)
		if string.find(p[1],"登州衙役") or string.find(p[1],"莱登巡抚旗牌官") then
			Run("killall "..string.lower(p[2]))
			var.crush_killall = true
		end
	end)

	check_busy(function()
		set_timer("input",2,function()
			exe(crush_wait_dir..";response R:crush killall")
		end)
	end)

end

--*******************--
-- 进入可能进不去的房间
--*******************--
function crush_try(dir)
	local crush_wai_mod = ""
	local crush_wait_dir = dir
	local crush_wait = nil

	add_trigger("crush_wait_1","^[> ]*房间中已经有人在",function(p)
			crush_wait=true
			if var.path_rooms and var.path_rooms[2] then
				var.follow_room = var.path_rooms[1]
				table.remove(var.path_rooms,1)
				var.follow_room = var.path_rooms[1]
				table.remove(var.path_rooms,1)
			elseif var.path_rooms then
				var.follow_room = var.path_rooms[1]
				table.remove(var.path_rooms,1)
			end
	end)
--	add_trigger("crush_wait_2","^[> ]*\\S{1,2}正在【尝试进入有人房间】",function(p)
	add_trigger("crush_wait_2", "系统回馈：R:guard wait try", function(p)
		if crush_wai_mod == "客栈" or dir == "enter" then
			Run("crush wait "..dir)
			keepwalk()
		else
			del_trigger("crush_wait_1")
			del_trigger("crush_wait_2")				
			if not crush_wait then -- 正常进入小校场
				local reverse_dir = get_fan_fangxiang(dir) --进来的反方向
				exe(reverse_dir)
				keepwalk()
			else -- 进不去
				keepwalk()
			end
		end
	end)
	--荆州、汉口镇客栈老板随即变
	add_trigger("crush_wait_3","拦住了你.*你好像还没给钱。|看你没付钱就想进内间休息",function(p)
		local name = string.match(line[1],"^[> ]*(.*)拦住了你，搓了搓手") or string.match(line[1],"^[> ]*(.*)看你没付钱")
		name = Name.TrancelateName(name)
		crush_wai_mod = "客栈"
		exe("give 5 silver to "..name)
		del_trigger("crush_wait_3")
	end)

	add_trigger("crush_wait_4","^[> ]*住店是要给钱的。",function(p)
		crush_wai_mod = "客栈"
		for i = 1, 15 do
			if string.find(line[i],"客栈老板") then
				local name = string.lower(string.match(line[i],"%s+%S+%((.*)%)"))
				Print(name)
				exe("give 5 silver to "..name)
				del_trigger("crush_wait_3")
				break
			end
		end
	end)

	exe(crush_wait_dir..";response R:guard wait try")
end

function check_fight(action)

	timers["check_fight"] = action
	
	add_trigger("check_fight","^[> ]*(你要吐纳多少点精血？|中央广场，禁止刷屏！|这里人多眼杂，不宜有太多动作呀。|对不起，(.*)你只能老实呆着。)",function ()
		del_timer("check_fight")
		del_trigger("check_fight")
		
		if type(timers["check_fight"]) == "function" then
			local f = timers["check_fight"]
			timers["check_fight"] = nil
			f()
		end
	end)
	
	send("respirate zzz")
	
	set_timer("check_fight",1,function()
		send("respirate zzz")
	end)
end


function check_auto_kill(action, next_action)

	
	local myexp = gmcp.status.combat_exp or 20000000
	if myexp < 2000000 then -- 2m 一下不管叫杀npc，防止打不过
		action() -- action(next_action)
		return
	end

	local auto_kill_id, auto_kill_name

	local auto_kill_npc = {
		["xiao louluo"] = "小喽罗",
		["tufei tou"] = "土匪头",
		["xiao tufei"] = "小土匪",
		["crazy man"] = "疯子",
		["tufei"] = "土匪",
		["a shan"] = "阿善",
		["huli"] = "狐狸",
		["bear"] = "黑熊",
		["baozi"] = "豹子",
		["bee"] = "蜜蜂",
		["qin bing"] = "蒙古亲兵",
		["hei ying"] = "黑鹰",
		["mei chaofeng"] = "梅超风",
		["chen xuanfeng"] = "陈玄风",
		["wolf dog"] = "大狼狗",
		["chengding"] = "澄定",
		["du lang"] = "独狼",  
		["luan jun"] = "乱军",  
		["lu daozhi"] = "卢道之",  
		["ju mang"] = "",
	}

	auto_kill_id = nil;

	for k, v in pairs(curRoom.objs or {}) do
		if auto_kill_npc[v] then
		
			local k = string.match(k,".*队(%S+)$") or string.match(k,".*位(%S+)$") or string.match(k,".*」(%S+)$") or string.match(k,".*只(%S+)$") or string.match(k,".*条(%S+)$") or string.match(k,"%s(%S+)$") or  k
		
			if auto_kill_npc[v] == "" then
				auto_kill_id = v
				break
			elseif string.find("|"..auto_kill_npc[v].."|", "|"..k.."|") then
                auto_kill_id = v
                break
			end
			
		end
	end
	if auto_kill_id then
		clear_auto_kill(auto_kill_id,auto_kill_name,action,next_action)
	else
		action() -- action(next_action)
	end
end

function clear_auto_kill_old(id, name, action, next_action)

	if not id or id == "" then id = "kissme" end

	if string.find(id," she$") or id == "snake" or id == "ju mang" then
		id = "she"
	end
	
	var.crush_id = id

	add_trigger("clear_auto_kill","^[> ]*你想和谁亲热",function (p)
	
		if line[2] and line[3] and 
			(string.find(line[2],"你要吐纳多少点精血？") or string.find(line[3],"你要吐纳多少点精血？")
			or string.find(line[2],"这里禁止战斗。") or string.find(line[3],"这里禁止战斗。") 
			or string.find(line[2],"中央广场，禁止刷屏！") or string.find(line[3],"中央广场，禁止刷屏！")
			or string.find(line[2],"这里人多眼杂，不宜有太多动作呀。") or string.find(line[3],"这里人多眼杂，不宜有太多动作呀。")
			or string.find(line[2],"对不起，.*你只能老实呆着。") or string.find(line[3],"对不起，.*你只能老实呆着。")	
			) then
			del_trigger("clear_auto_kill")
			del_trigger("clear_auto_kill_2")
			del_timer("killall")

			action() -- action(next_action)

		end
	end)

	add_trigger("clear_auto_kill_2","^[> ]*只有夫妻间才能亲热",function (p)
		if line[2] and line[3] and (
			string.find(line[2],"你要吐纳多少点精血？") or string.find(line[3],"你要吐纳多少点精血？") 			
		) then
			del_trigger("clear_auto_kill")
			del_trigger("clear_auto_kill_2")
			del_timer("killall")

			action() -- action(next_action)

		elseif  line[2] and line[3] and 
			(string.find(line[2],"这里禁止战斗。") or string.find(line[3],"这里禁止战斗。") 
			or string.find(line[2],"中央广场，禁止刷屏！") or string.find(line[3],"中央广场，禁止刷屏！") 
			or string.find(line[2],"这里人多眼杂，不宜有太多动作呀。") or string.find(line[3],"这里人多眼杂，不宜有太多动作呀。") 
			or string.find(line[2],"对不起，.*你只能老实呆着。") or string.find(line[3],"对不起，.*你只能老实呆着。")				
			) then
		
			action() -- action(next_action)
		end
	end)
	
	if not var.crush_id or var.crush_id =="" then var.crush_id = "kissme" end
	
	printf("[lua] $HIR$clear_auto_kill! id:%s $NOR$", id)
	exe("yield no;unset ForcedAct")
	exe("killall "..var.crush_id)
	
	set_timer("killall", 5, function()
		if not var.crush_id or var.crush_id =="" then var.crush_id = "kissme" end
		if var.crush_id ~= "kissme" then
			local guardpfm = var.guardpfm or "pfm"
			if var.crush_id == "mei chaofeng" or var.crush_id == "chen xuanfeng" or var.crush_id == "jian zhanglao" then
				exe("tuna zzz;loving "..var.crush_id..";kill "..var.crush_id)
			else
				exe("tuna zzz;loving "..var.crush_id..";killall "..var.crush_id)
			end
		end
	end)
		
end

function clear_auto_kill(id, name, action, next_action)

	if not id or id == "" then id = "kissme" end

	if string.find(id," she$") or id == "snake" or id == "ju mang" then
		id = "she"
	end
	
	local clear_status = 0

	add_trigger("clear_auto_kill.t1","^[> ]*你要吐纳多少点精血？",function (p)
		clear_status = 1
		--action() -- action(next_action)
	end)

	add_trigger("clear_auto_kill.t2","^[> ]*战斗中吐纳，好象只有神仙才能做到。",function (p)
		clear_status = 2
		--action() -- action(next_action)
	end)

	add_trigger("clear_auto_kill.end","^[> ]*系统回馈：R:clear npc check",function (p)
		if clear_status == 2 then
			-- 等一秒后继续检查
			wa(1, function()
				exe("tuna zzz")
				exe("response R:clear npc check")
			end)
		else
			del_trigger("clear_auto_kill")
			action() -- action(next_action)
		end		

	end)
	
	-- 系统回馈：R:clear npc check
	-- 战斗中吐纳，好象只有神仙才能做到。
	-- 你要吐纳多少点精血？

	printf("[lua] $HIR$clear_auto_kill! id:%s $NOR$", id)
	exe("yield no;unset ForcedAct")
	exe("do 2 kill "..id)
	exe("tuna zzz;response R:clear npc check")
	
		
end


add_alias("crush_blocker", function(p)
	-- 清除拦路人, 根据拦路信息杀对应的NPC.
	local dir = p[1] or ""
	local npc_name = ""

	add_trigger("crush.blocker.move", "GMCP.Move.*true", function()
		-- 移动成功
		del_trigger("crush.blocker")
		keepwalk()
	end)

	add_trigger("crush.blocker.block", "^[> ]*(.*)挡住了你的去路。", function(p)
		-- 被拦住了
		npc_name = trim(p[1])
		local npc_id = curRoom.objs[npc_name] or ""

		if (npc_id == "") then
			printf("$HIR$>>> 无法识别的拦路人: %s, 干脆全杀! <<<$NOR$", npc_name)
			exe("killall")
			return
		end

		printf("$HIR$>>> 被拦住了，准备杀%s(%s) <<<$NOR$", npc_name, npc_id)
		exe("kill "..npc_id)

	end)

	add_trigger("crush.blocker.npc_die", "^[> ]*(.*)死了。", function(p)
		local dead_npc_name = trim(p[1])
		if dead_npc_name == npc_name then
			printf(">>> 拦路人%s已经死了，继续走 <<<", npc_name)
			check_busy(function()
				exe(dir)
			end)
		end
	end)

	exe(dir)


end)