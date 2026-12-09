
--~~~~~~~~~~~~~~~~--
--  常用函数
--~~~~~~~~~~~~~~~~--

add_alias('cross_drink',function() --在迷宫中 沙漠 喝水
	check_busy(function()
		add_trigger('cross.dashamo.drink_oneShot', "系统回馈：R:Dashamo Drink", function()
			keepwalk()
		end)	

		walk_wait(0.1,function()
			exe('do 6 drink;response R:Dashamo Drink')
		end)			
	end)		
end)


--************--
--  中原地区
--************--
--~~~~~~~~~~~~~~~~--
--  徐州 水月庵
--~~~~~~~~~~~~~~~~--
--    <27>[2;37;0m↖  ↗
--    <27>[2;37;0m↘  <27>[1;33m↙<27>[2;37;0m

add_alias('cross_che_xuzhou_in',function()
	local xuzhou_dir
	add_trigger('cross.xuzhou.1','(↖|↗|↘|↙)',function(p)
		if string.find(rawline[1],'33m↖') then
			xuzhou_dir = 'nw'
		elseif string.find(rawline[1],'33m↗') then
			xuzhou_dir = 'ne'
		elseif string.find(rawline[1],'33m↘') then
			xuzhou_dir = 'se'
		elseif string.find(rawline[1],'33m↙') then
			xuzhou_dir = 'sw'
		end
	end)
	--你眼看就到了岸边，奋力一跃，就踏上了实地。
	--你小心翼翼地在木桩上往前移动。
	--你踩上了一只完全腐烂的木桩子，不小心从上面翻了下去，狼狈地游回了岸边。


	add_trigger('cross.xuzhou.2','系统回馈：R:xzmz look',function()
		local roomname = curRoom.name or ''
		if string.find(roomname,'木桩上') then
			local maze_xuzhou_dir = xuzhou_dir or 'sw'
			exe('step '..maze_xuzhou_dir)
			exe('cross_che_xuzhou_in')
		elseif string.find(roomname,'骆马湖') then
			del_trigger('cross.xuzhou')
			keepwalk()
		else
			del_trigger('cross.xuzhou')
			exe('gps')
		end
	
	end)
	xuzhou_dir = 'sw'
	walk_wait(0.2,function()
		exe('look;response R:xzmz look')
	end)
end)

	
add_alias('cross_che_xuzhou_out',function()
	local xuzhou_dir

	add_trigger('cross.xuzhou.1','(↖|↗|↘|↙)',function(p)
		if string.find(rawline[1],'33m↖') then
			xuzhou_dir = 'nw'
		elseif string.find(rawline[1],'33m↗') then
			xuzhou_dir = 'ne'
		elseif string.find(rawline[1],'33m↘') then
			xuzhou_dir = 'se'
		elseif string.find(rawline[1],'33m↙') then
			xuzhou_dir = 'sw'
		end
	end)
	--你眼看就到了岸边，奋力一跃，就踏上了实地。
	--你小心翼翼地在木桩上往前移动。
	--你踩上了一只完全腐烂的木桩子，不小心从上面翻了下去，狼狈地游回了岸边。


	add_trigger('cross.xuzhou.2','系统回馈：R:xzmz look',function()
		local roomname = curRoom.name or ''
		if string.find(roomname,'木桩上') then
			local maze_xuzhou_dir = xuzhou_dir or 'sw'
			exe('step '..maze_xuzhou_dir)
			exe('cross_che_xuzhou_out')
		elseif string.find(roomname,'骆马湖') then
			del_trigger('cross.xuzhou')
			keepwalk()
		else
			del_trigger('cross.xuzhou')
			exe('gps')
			end		
	end)
	xuzhou_dir = 'sw'
	walk_wait(0.2,function()
		exe('look;response R:xzmz look')
	end)
end)

--~
--~~~~~~~~~~~~~~~~--
--  扬州
--~~~~~~~~~~~~~~~~--

add_alias('cross_leaveid',function()
	local id = player_id or var.char_id or var.id or "player_id"
	if id ~= '' then
		add_trigger('cross.leave_fuben_oneShot','^[> ]*你退出了.*。',function()
			check_busy(function()
				walk_after_reloction()
			end)
		end)
		exe('leave '..id)
	end
end)


--~~~~~~~~~~~~~~~~--
--  襄阳
--~~~~~~~~~~~~~~~~--
function leave_shanzhai(where, action) -- 黑风山寨迷宫
	local shanzai_color = "无"

    add_trigger("cross.xy_hsz.1", "系统回馈：R:maze xiangyang (.*)",function(p)
		if curRoom.name == "山路" then
--                  print("shanzhai 2")
			walk_wait(0.3,function()
				exe("halt;ed;eu")
				exe("response R:maze xiangyang "..p[1])
			end)
		elseif curRoom.name=="黑松寨山门" then
--                  print("shanzhai 3")
			if p[1] == "大门" then
				action()
			else
				walk_wait(0.3,function()
					exe("halt;wd;eu")
					exe("response R:maze xiangyang "..p[1])
				end)
			end
		elseif curRoom.name=="乱葬岗" then
--                  print("shanzhai 4")
			if p[1] == shanzai_color then 
				del_trigger("cross.xy_hsz")
				action()	
			else
				walk_wait(0.3,function()
					exe("halt;wd;wd;ed;eu")
					exe("response R:maze xiangyang "..p[1])
				end)
			end
		else
			del_trigger("cross.xy_hsz")
			walk_after_reloction()
		end
    end)
	
    add_trigger("cross.xy_hsz.2","^[> ]*乱葬岗 -",function(p)
        local ansi = rawline[1] or ""

        if string.find(ansi,"1;36m乱葬岗") then --青色
            shanzai_color = "青色"
        elseif string.find(ansi,"1;35m乱葬岗") then --青色
            shanzai_color = "红色"
        end
    end)	

	if where then
		exe("halt;eu")
		exe("response R:maze xiangyang " .. where)
	end
end

add_alias("cross_shanzhai_hong",function()
	leave_shanzhai("红色",keepwalk)
end)
add_alias("cross_shanzhai_qing",function()
    leave_shanzhai("青色",keepwalk)
end)
add_alias("cross_shanzhai_damen",function()
    leave_shanzhai("大门",keepwalk)
end)

--~~~~~~~~~~~~~~~~--
--  绝情谷
--~~~~~~~~~~~~~~~~--

add_alias("cross_querypath", function()
	add_trigger("cross.jqg_maze.1","^[> ]*(石壁上竟是你之前刻上的路线：|你之前刻上的路线是：)",function(p) --长开触发
		local markstr = p[-1]
		add_trigger("cross.jqg_maze.2","^[> ]*(前|后|左|右)",function(p)
			del_trigger("cross.jqg_maze")
		
			local t = {}
			for k in string.gmatch(p[-1],"(%S+) ") do
				if k == "前" then
					table.insert(t,"move qian")
				elseif k == "后" then
					table.insert(t,"move hou")
				elseif k == "左" then
					table.insert(t,"move zuo")
				elseif k == "右" then
					table.insert(t,"move you")
				end
			end

			if string.find(markstr, "石壁上竟是") then	
				var.jqg_path_in = table.concat(t,";")
				--Printf(">>> jqg path in: %s", var.jqg_path_in)
			else
				var.jqg_path_out = table.concat(t,";")		
				--Printf(">>> jqg path out: %s", var.jqg_path_out)
			end

		end)
	end)
	exe("querypath;keepwalk")
end)

add_alias("cross_jqg_in",function() --进绝情谷
	if var.jqg_path_in == nil or var.jqg_path_in == "" then --没有记录path的话
		leave_jqg() -- 自己走迷宫
	else
		add_trigger("cross.jqg.move","^[> ]*你终于走出了这段黑暗的山洞。",function(p)
			del_trigger("cross.jqg.move")
			
		end)
		add_trigger("cross.jqg.in", "系统回馈：R:jueqinggu in", function(p)
			del_trigger("cross.jqg")
			del_timer('input')
			var.wrong_way = 0
			keepwalk()
	
		end)
		walk_wait(0.1, function()
			exe(var.jqg_path_in..';response R:jueqinggu in')
		end)
	end
end)

add_alias("cross_jqg_out",function() --进绝情谷
	if var.jqg_path_out == nil or var.jqg_path_out == "" then --没有记录path的话
		leave_jqg() -- 自己走迷宫
	else
		add_trigger("cross.jqg.move","^[> ]*你终于走出了这段黑暗的山洞。",function(p)
			del_trigger("cross.jqg.move")
		end)
		add_trigger("cross.jqg.out", "系统回馈：R:jueqinggu out", function(p)
			del_trigger("cross.jqg")
			keepwalk()		
		end)
		walk_wait(0.1, function()
			exe(var.jqg_path_out..';response R:jueqinggu out')
		end)
	end
end)


function leave_jqg()
	
	add_trigger("cross.leave_jqg.1","系统回馈：R:lua Jueqinggu Leave",function(p)

		local check_line = ""
		for k,v in ipairs(line) do
			if string.find(v,"你仔细记下了山洞中的第") then --新人？
					
				leave_jqg_new()
				return
			elseif string.find(v,"你一时不查，一头撞在了石壁上，立刻把你撞了个七荤八素。") then

				leave_jqg_new()
				return
			elseif string.find(v,"黑灯瞎火的，你也不敢走得太快，上次头上撞的瘀青还没有消下去。") then
				leave_jqg_new()
				return
			elseif string.find(v,"你莫名其妙退回了原地。") then
				return
				
			elseif string.find(v,"你向.*方.*离") then
				
				check_line = v
				break
			elseif string.find(v,"你终于走出了这段黑暗的山洞。") then
				return
		
			end
		end
		if string.find(check_line,"你向.*方.*离") then
		
			var.jqg_fangxiang = var.jqg_fangxiang or ""
			
			local fx = string.match(check_line,"你向(.*)方迅速离去。")
			if fx=="左" then
			var.jqg_fangxiang = var.jqg_fangxiang..";move zuo"
			elseif fx=="右" then
			var.jqg_fangxiang = var.jqg_fangxiang..";move you"
			elseif fx=="前" then
			var.jqg_fangxiang = var.jqg_fangxiang..";move qian"
			elseif fx=="后" then
			var.jqg_fangxiang = var.jqg_fangxiang..";move hou"
			end	

			var.jqg_fangxiang=string.match(var.jqg_fangxiang,"^;(.+)") or var.jqg_fangxiang

			local fx_next = var.jqg_fx or "move zuo"
	
			if var.jqg_fx == "move zuo" then
				fx_next = "move you"
			elseif var.jqg_fx == "move you" then
				fx_next = "move qian"
			elseif var.jqg_fx == "move qian" then
				fx_next = "move hou"
			elseif var.jqg_fx == "move hou" then
				fx_next = "move zuo"
			end
			var.jqg_fx = fx_next
					
			exe(fx_next)
			--..";pro 你正在【穿越绝情谷】")
			exe("response R:lua Jueqinggu Leave")

		end
			
	end)

	add_trigger("cross.leave_jqg.2","^[> ]*你莫名其妙退回了原地。",function(p)
			var.jqg_fangxiang = var.jqg_fangxiang or ""
			var.jqg_fx = var.jqg_fx or "move zuo"
			local fx_next 
			
			if var.jqg_fx == "move zuo" then
				fx_next = "move you"
			elseif var.jqg_fx == "move you" then
				fx_next = "move qian"
			elseif var.jqg_fx == "move qian" then
				fx_next = "move hou"
			elseif var.jqg_fx == "move hou" then
				fx_next = "move zuo"
			end
			
			var.jqg_fx = fx_next
			fx_next = var.jqg_fangxiang ..";".. fx_next
			--..";pro 你正在【穿越绝情谷】"
			fx_next = fx_next .. ";response R:lua Jueqinggu Leave"
			fx_next = string.match(fx_next,"^;(.+)") or fx_next
			walk_wait(0.1,function()
				exe(fx_next)
			end)

	end)
	add_trigger("cross.leave_jqg.3","^[> ]*你终于走出了这段黑暗的山洞。",function(p)
		del_trigger("cross.leave_jqg")
		del_timer("timer")
		
		local check_line = ""
		for k,v in ipairs(line) do
			if string.find(v,"你向(.*)方迅速离去。") then				
				check_line = v
				break
			end
		end
		local fx = string.match(check_line,"你向(.*)方迅速离去。") or ""
			var.jqg_fangxiang = var.jqg_fangxiang or ""
			if fx=="左" then
			var.jqg_fangxiang = var.jqg_fangxiang..";move zuo"
			elseif fx=="右" then
			var.jqg_fangxiang = var.jqg_fangxiang..";move you"
			elseif fx=="前" then
			var.jqg_fangxiang = var.jqg_fangxiang..";move qian"
			elseif fx=="后" then
			var.jqg_fangxiang = var.jqg_fangxiang..";move hou"
			end
	--		print(fx)
			print(var.jqg_fangxiang)
		local t={}
		
		for k in string.gmatch(var.jqg_fangxiang..";","(.+);") do
			table.insert(t,1,k)
		end
		local a=table.concat(t,";")
			
		keepwalk()
	
	end)
	
	var.jqg_fangxiang = ""
	exe("move zuo")
	--";pro 你正在【穿越绝情谷】")
	exe("response R:lua Jueqinggu Leave")

end

function leave_jqg_new()
	--Print("jqg new")
	set_timer("timer",2,function()
			var.jqg_fx = var.jqg_fx or "move zuo"
			local fx_next =""
			if var.jqg_fx == "move zuo" then
				fx_next = "move you"
			elseif var.jqg_fx == "move you" then
				fx_next = "move qian"
			elseif var.jqg_fx == "move qian" then
				fx_next = "move hou"
			elseif var.jqg_fx == "move hou" then
				fx_next = "move zuo"
			end
			var.jqg_fx=fx_next	
			exe(fx_next)
	end)
end

--~~~~~~~~~~~~~~~~--
--  武当山
--~~~~~~~~~~~~~~~~--

add_alias("crosswd",function(params)--武当后山

	add_trigger("cross.wd_in", "系统回馈：R:cross wdb in", function(params)
		curRoom.name = curRoom.name or ""
		curRoom.exit = curRoom.exit or ""
		if curRoom.name == "密林" and have_fangxiang(curRoom.exit,"southdown") then
			del_trigger("cross.wd_in")
			keepwalk()
		elseif  string.find("|密林|灌木丛|倒下的巨树|山涧|林间空地|","|"..curRoom.name.."|") then
			local roomexit = string.gsub(";"..curRoom.exit..";",";northup;",";")
			roomexit = string.gsub(";"..roomexit..";",";southdown;",";")
			roomexit = string.match(roomexit,"^;(.*)") or roomexit
			roomexit = string.match(roomexit,"(.*);$") or roomexit
			local dir = random_item(roomexit,";") -- function.lua
			exe("look")
			dir = get_short_fangxiang(dir)
			exe(dir)
			exe("response R:cross wdb in")
		else
			walk_after_reloction()
		end
	end)
	
	exe("response R:cross wdb in")
end)

add_alias("crosswdb",function(params)--离开武当
	
	add_trigger("cross.wdb_out", "系统回馈：R:cross wdb out", function(params)
		curRoom.name = curRoom.name or ""
		curRoom.exit = curRoom.exit or ""
		if curRoom.name == "密林" and have_fangxiang(curRoom.exit,"northup") then
			del_trigger("cross.wdb_out")
			keepwalk()
		elseif  string.find("|密林|灌木丛|倒下的巨树|山涧|林间空地|","|"..curRoom.name.."|") then
			local roomexit = string.gsub(";"..curRoom.exit..";",";northup;",";")
			roomexit = string.gsub(";"..roomexit..";",";southdown;",";")
			roomexit = string.match(roomexit,"^;(.*)") or roomexit
			roomexit = string.match(roomexit,"(.*);$") or roomexit
			local dir = random_item(roomexit,";") -- function.lua
			exe("look")
			dir = get_short_fangxiang(dir)
			exe(dir)
			exe("response R:cross wdb out")		
		else
			walk_after_reloction()
		end
	end)
	exe("response R:cross wdb out")		
end)


add_alias("cross_climb",function() --后山爬山
	add_trigger("cross.wd_climb.1","^[> ]*(你抬头仰望，突然发现峰顶就在眼前|你爬的精疲力竭，忽然发现已经到|你低头一看，离地面只有丈余高，你转身一跳，稳稳的落在地上。|你终于爬到崖洞中)",function()
		del_trigger('cross.wd_climb.1')
		exe("response R:Climb")
	end)
	add_trigger('cross.wd_climb.2', '系统回馈：R:Climb', function()
		del_trigger('cross.wd_climb')
		keepwalk()
	end)
	exe("climb")
end)
--~~~~~~~~~~~~~~~~--
--  小山村
--~~~~~~~~~~~~~~~~--
--华山角落问punk
add_alias("cross_xc_enter_hole",function()

	local xiaocun_enter_hole_fail = nil

	--你没事那麽爱钻洞啊?!
	add_trigger('cross.xiaocun.1', "系统回馈：R:Xiaocun", function()
		if xiaocun_enter_hole_fail then -- 失败
--			    print('失败')
			walk_wait(2,function()
				exe('sw;se;se;s;s;w;nw;ask punk about 王小二')
				walk_wait(2,function()
					exe('se;e;n;n;nw;nw;ne;look hole')
				end)
			end)
		else
--			    print('成功')
			del_trigger('cross.xiaocun')
			keepwalk()
		end
	end)
	add_trigger('cross.xiaocun.2',"^[> ]*你没事那麽爱钻洞啊",function()
		xiaocun_enter_hole_fail = true
	end)
	add_trigger('cross.xiaocun.3',"^[> ]*看来这个大洞被人凿开不久，洞那边好象有个小棚子。",function()
		xiaocun_enter_hole_fail = nil
		exe('enter hole;response R:Xiaocun')		
	end)
	
	exe('enter hole;response R:Xiaocun')
end)
--~~~~~~~~~~~~~~~~--
--  少林寺
--~~~~~~~~~~~~~~~~--
add_alias('cross_che_slsjy',function() --拿娃娃进监狱晕倒
	exe('get kuilei wawa from gongde xiang')
end)

add_alias('cross_sl_wxd_out',function() --无形洞出来
        
	add_trigger("cross.shaolin_wuxingdong_1", "系统回馈：R:Shaolin Wuxingdong", function()
		del_trigger("cross.shaolin_wuxingdong_1")
		if curRoom.name and curRoom.name == '暗道' then
			keepwalk()				
		else
			local r = math.random(10)
			if r>2 then
				exe('e;s;n;w;n;e;s;gps')
			else
				local r=math.random(10)
				if r==1 then
					exe("e;e;e;gps")
				elseif r==2 then
					exe("s;s;s;gps")
				elseif r==3 then
					exe("w;w;w;gps")
				else
					exe("n;n;n;gps")
				end
			end
		end
		
	end)
		
	walk_wait(1, function()
		local wuxingdong_path = 'n;e;s;n;w'
		exe(wuxingdong_path)
		exe("response R:Shaolin Wuxingdong")
	end)
end)


--~~~~~~~~~~~~~~~~--
--  大轮寺
--~~~~~~~~~~~~~~~~--
add_alias("crossdls",function()

	add_trigger("cross.dls.1","^[> ]*.*白了你一眼道：“门已经开着你还敲？”",function()
		del_trigger("cross.dls")
		del_timer("input")
		exe("nu;cross_busy")
	end)
	add_trigger("cross.dls.2","^[> ]*你突然发现原来门是开着的，直接进去就行了。",function()
		del_trigger("cross.dls")
		del_timer("input")
		exe("nu;cross_busy")
	end)
	exe("knock gate")
	set_timer("input",1.5,function()
		exe("knock gate")
	end)	

end)


--~~~~~~~~~~~~~~~~--
--  归云庄
--~~~~~~~~~~~~~~~~--

add_alias("cross_gyz_hy_in",function()
	add_trigger("cross.gyz_hy.1","^[> ]*铜哨并不是一件武器！",function()
		del_trigger("cross.gyz_hy")
		walk_wait(0.2,function()
			walk.route = 'crush a xiang;blow pipe;'..walk.route
			keepwalk()
		end)
	end)
	add_trigger("cross.gyz_hy.2","^[> ]*你想增强什么武器？",function()
		del_trigger("cross.gyz_hy.2")
		
		exe('tell pipe pipe')
		walk_wait(1,function()
			exe("enhance pipe")
		end)
	end)
	add_trigger("cross.gyz_hy.3","^[> ]*没有这个人",function()
		-- 改版过了, 如果没人, 而且吹过哨子了, 直接走.
		del_trigger("cross.gyz_hy")
		walk.route = 'e;'.. walk.route
		keepwalk()	
	end)
		--没有这个人....。
	--> 手印回答你：额，身上没有了，这次帮不上你了。

	exe("enhance pipe")
end)

--~~~~~~~~~~~~~~~~--
--  姑苏慕容
--~~~~~~~~~~~~~~~~--
function murong_row_boot(row, action)
	add_trigger("cross.murong_row.1_oneShot","^[> ]*不知过了多久，船终于靠岸了，你累得满头大汗。",function()
		if type(action)=="function" then
			action()
		else
			keepwalk()
		end
	end)
	
	-- if row == "row qinyun" or row == "row qinyun" then
	-- 	exe("enter boat")
	-- end

	exe(row)
end

add_alias('cross_che_row',function(p)
    local to = p[-1]
     murong_row_boot("row "..to)
end)


function murong_boat(where)
	
	if curRoom.name ~= "码头" and where and where == "mantuo" then
		walk_after_reloction()
	elseif curRoom.name ~= "湖边" and where and where == "szmr" then
		walk_after_reloction()
	elseif curRoom.name ~= "码头" and where and where == "mrsz" then
		walk_after_reloction()
	else
		add_trigger("cross.mr_boat.1","^[> ]*你跃上小舟，船就划了起来。",function()
			del_timer("timer")
		end)
		add_trigger("cross.mr_boat.2","^[> ]*(绿衣少女将小船系在树枝之上，你跨上岸去。|小舟终于划到近岸，你从船上走了出来。|你熟门熟路地找到一条小舟，解开绳子，划了起来。)",function()
			del_trigger("cross.mr_boat")
			keepwalk()
		end)
		
		set_timer("timer",2,function()
			if curRoom.name and curRoom.name == '湖边' then
				exe('ask girl about 拜庄')
			end
			exe("enter boat")
		end)
		if curRoom.name and curRoom.name == '湖边' then
			exe('ask girl about 拜庄')
		end
		exe("enter boat")
	end			
	
end

add_alias("cross_che_szmr",function() -- sz mr 苏州-慕容
	murong_boat('szmr')
end)

add_alias("cross_che_mrsz",function() -- mr sz 慕容-苏州
	murong_boat('mrsz')
end)

add_alias("cross_che_mtmr",function() -- mt mr 曼陀-慕容
	murong_boat("mantuo")
end)

add_alias("cross_che_mr_jumper",function() -- mr sz 慕容-苏州,  jumper, 重写
	add_trigger("cross.mrsz_oneShot","^[> ]*(小舟终于划到近岸，你从船上走了出来。|你熟门熟路地找到一条小舟，解开绳子，划了起来。)",function()
		keepwalk()
	end)
	exe("enter boat")
end)


--~~~~~~~~~~~~~~~~--
--  西湖
--~~~~~~~~~~~~~~~~--
--西湖红花会 桃花岛 通用
add_alias("cross_che_boat",function()
	add_trigger("cross.maze_enter_boat.1","^[> ]*(你朝船夫挥了挥手便跨上岸去。|你沿着踏板走了上去。|小舟终于划到近岸，你从船上走了出来。|不一会儿就到了神龙岛，你纵身跃上码头。|不一会儿就到了天津塘沽口，你走上码头。|你从小船上跳了下来)",function()
		var["idle"] = 0
		var.migong = 0
		del_trigger("cross.maze_enter_boat.1")
		check_busy(keepwalk)
	end)
	var.migong = 1
	exe("enter boat")
end)

--~~~~~~~~~~~~~~~~--
--  西湖梅庄
--~~~~~~~~~~~~~~~~--
add_alias("cross_che_mz_in",function() -- 进去
    var.self_meizhuang_sibao = 0
	add_trigger('cross.sibao.1', '系统回馈：R:sibao check', function()
		var.migong = 0
		del_trigger('cross.sibao.1')
		if item and item['guangling san'] and item['ouxue pu'] and item['shuaiyi tie'] and item['xishan tu'] then
			var.self_meizhuang_sibao = 1
			walk_wait(0.2,function()
				exe('knock gate 4;knock gate 2;knock gate 5;knock gate 3;keepwalk')   				
			end)			
		else
			maze_sibao_service() -- 四宝送书服务
		end
	end)
	exe('i *;response R:sibao check')
end)


add_alias("cross_che_mz_out",function() --梅庄出来 本来就是一个open gate s，我改成难走的,小心身上别自己带四宝!!!
	if var.self_meizhuang_sibao and var.self_meizhuang_sibao == 1 then --目前i2 身上有四宝
		exe('go_save_sibao')
	elseif var.self_meizhuang_sibao_getout and var.self_meizhuang_sibao_getout == 1 then --自己曾经取出四宝
		var.self_meizhuang_sibao_getout = nil
		exe('go_save_sibao')
	else
		--exe("give guangling san to sibao")
		check_busy(function()
			exe("open gate;s")
			keepwalk()
		end)
	end
end)


function maze_sibao_service() -- 四宝送书服务

	exe('go_getout_sibao') --回去拿四宝	
	
end


-- 临安府 江南钱庄 到 孤山梅庄: n;sw;w;nw;w;w;w; sw;sw;s;se;sw;
--                      回来: ne;ne;ne;ne;n;e; e;e;se;e;ne;s;

add_alias('go_getout_sibao',function()-- 去临安府拿四宝
	after_getout_sibao = function() 
	   after_getout_sibao = nil
	   	walk_wait(0.5,function()
			exe('n;sw;w;nw;w;w;w')
			walk_wait(0.5,function()
				exe('sw;sw;s;se;sw;cross_che_mz_in') -- migong = 0 搞到cross_che_mz_in里面
			end)
		end)
	end
	
	walk_wait(0.5,function()
        exe('ne;ne;ne;ne;n;e')
		walk_wait(0.5,function()
		    local id = var.id or var.char_id or ''
		    exe('e;e;se;e;ne;s;cross_getsibao')
        end)				
	end)


end)


-- 临安府 江南钱庄 到 孤山梅庄: n;sw;w;nw;w;w;w; sw;sw;s;se;sw;
--                      回来: ne;ne;ne;ne;n;e;e;e; se;e;ne;s;
                     
add_alias('go_save_sibao',function()-- 去临安府存四宝
	after_save_sibao = function() 
	   after_save_sibao = nil
	   add_trigger('cross.save_sibao_1', '系统回馈：R:save sibao', function() --存四宝的触发
	       del_trigger('cross.save_sibao_1')
		   if curRoom.name and curRoom.name == '孤山梅庄' then
		      exe('look;keepwalk')
		   else
		      exe('gps')
		   end
	   end)
	   walk_wait(0.5,function()
	        exe('n;sw;w;nw')
		    walk_wait(0.5,function()
		        exe('w;w;w;sw;sw;s;se;sw;response R:save sibao') -- migong = 0 搞到cross_che_mz_in里面
		    end)
	   end)
	end
	
	walk_wait(0.5,function()
        exe('open gate;s;ne;ne;ne;ne;n;e;e;e')
		walk_wait(0.5,function()
		    local id = var.id or var.char_id or ''
		    exe('se;e;ne;s;cross_savesibao')
        end)				
	end)


end)


-- │1             │《广陵散》                                                  │
add_alias('cross_getsibao',function()
    print('cross_getsibao')

	local chuwugui = {}

	add_trigger('cross.sibao.1.1','^[> ]*(\\d+)\\s+\\《(广陵散|率意帖|呕血谱|溪山行旅图)\\》',function(p)
	    local n = p[1]
		      n = tonumber(n)
		local book = trim(p[2])
		chuwugui[n] = book
	end)
	add_trigger('cross.sibao.1.2','^[> ]*│(\\d+)\\s+\\│《(广陵散|率意帖|呕血谱|溪山行旅图)\\》',function(p)
	    local n = p[1]
		      n = tonumber(n)
		local book = trim(p[2])
		chuwugui[n] = book
	end)
    add_trigger('cross.sibao.2', '系统回馈：R:sibao find', function()
	    del_trigger('cross.sibao.1')
	    del_trigger('cross.sibao.2')
		
		local sibao,got = {},{}
        for i=100,-1,-1 do
		    if chuwugui[i] then
			    local book = chuwugui[i]
			    if not got[book] then
			       got[book] = true
				   table.insert(sibao,'take '..i)  -- 按理不会超过100本书，倒着拿，拿过广陵散就不拿了，有时候可能存了几本
			    end
			end
		end
		--print(#sibao,table.concat(sibao,'|'))
		if #sibao<4 then
		    after_getout_sibao = nil
			printf("$HIR$四宝数量不足，无法继续，已拿到的四宝：%s$NOR$",table.concat(sibao,';'))
		else
		    local get_sibao = table.concat(sibao,';')
			walk_wait(0.5,function()
				
				add_trigger('cross.sibao.3','^[> ]*你从柜子里取出了《广陵散》。',function()
					var.self_meizhuang_sibao_getout = 1
				end)
				add_trigger('cross.sibao.4', '系统回馈：R:sibao take', function()
					del_trigger('cross.sibao')
					if type(after_getout_sibao) == 'function' then
						after_getout_sibao() --定义一个拿四宝的函数
					else
						keepwalk()
					end
				end)
				
				exe(get_sibao..';response R:sibao take')
				
			end)
		end
	end)
	
	
	walk_wait(0.5,function()
	    exe('store guangling san;store ouxue pu;store shuaiyi tie;store xishan tu')
        exe('find;response R:sibao find')
	end)
end)

add_alias('cross_savesibao',function()
    walk_wait(1,function()
	   exe('store guangling san;store ouxue pu;store shuaiyi tie;store xishan tu')
	    if type(after_save_sibao) == 'function' then
			after_save_sibao() --定义一个存四宝的函数
		else
			keepwalk()
		end
	end)
end)


--~~~~~~~~~~~~~~~~--
--  泉州
--~~~~~~~~~~~~~~~~--

add_alias("cross_clamber_up",function() --泉州南少林 爬墙 up
	add_trigger('cross.maze_clamber_up','[> ]*你终于爬上了.*的顶端。',function()
	    del_timer('timer')
		del_trigger('cross.maze_clamber_up')
		keepwalk()
	end)
	exe('clamber up')
	set_timer('timer',1,function() 
		exe('clamber up')
	end)
end)

--~~~~~~~~~~~~~~~~--
--  壮族
--~~~~~~~~~~~~~~~~--

add_alias("cross_zz_in",function(p) --南昌进入壮族老林

	add_trigger("cross.zhuangzu_1","^[> ]*在你\\S+之际，终于找到了出路\\(out\\)。",function()
		del_trigger("cross.zhuangzu_1")
		del_timer("timer")
		exe('go out')
		keepwalk()
	end)
	walk_wait(1.1,function()
		exe('go enter')
		set_timer("timer",1,function()
			local cmd = "n;nd;nu"
			exe(cmd)
		end)
	end)			

end)

add_alias("cross_zz_out",function(p) --壮族老林 离开 南昌

	add_trigger("cross.zhuangzu_1","^[> ]*在你\\S+之际，终于找到了出路\\(out\\)。",function()
		del_trigger("cross.zhuangzu_1")
		del_timer("timer")
		exe('go out')
		keepwalk()
	end)

	walk_wait(1.1,function()	
		exe('go enter')
		set_timer("timer", 1, function()
			local cmd = "w;wu;wd"
			exe(cmd)
		end)
	end)			
	
end)


--~~~~~~~~~~~~~~~~--
--  峨嵋
--~~~~~~~~~~~~~~~~--
add_alias("cross_em_fht",function() --峨眉凤凰台in
	add_trigger("cross.maze_emei_fenghuangtai_1","^[> ]*白猿想让你推（tui）这块石头。",function()
		del_trigger("cross.maze_emei_fenghuangtai_1")
		check_busy(function()
			exe('tui stone')
			keepwalk()
		end)
	end)
	exe("give 1 banana to baiyuan")
end)


--~~~~~~~~~~~~~~~~--
--  苗疆
--~~~~~~~~~~~~~~~~--

add_alias("cross_che_miaojiang",function(p)
	local info, cmd = p[-1], ""

	add_trigger("cross.miaojiang_1","^[> ]*在你筋疲力竭之际，终于找到了出路\\(out\\)。",function()
		del_trigger("cross.miaojiang_1")
		del_timer("timer")
		exe('go out')
		exe("keepwalk")
	end)


	if info ~= "" and info ~= nil then
		if info == "kmin" then				--从昆明进出
			exe('zhai grass')
			cmd = "e;eu;ed"
		elseif info == "kmout" then
			cmd = "w;wd;wu"
		elseif info == "ncin" then			--从南昌进出
			exe('zhai grass')
			cmd = "s;sd;su"
		elseif info == "ncout" then
			cmd = "n;nd;nu"
		end

		walk_wait(3,function()		
			exe('eat xiao cao;go enter')
			set_timer("timer", 3 ,function()
				exe(cmd)
			end)
		end)			
	end
	
end)


--~~~~~~~~~~~~~--
-- 黑苗寨      --
--~~~~~~~~~~~~~--
add_alias("cross_climb_up",function(p) --向上爬
	add_trigger("cross.heimiaozhai_climb_oneShot",'^[> ]*(你爬到了树顶。|你爬到了大树下。|你爬到了树干上。)',function()
		keepwalk()
	end)

	exe('climb up')
end)

add_alias("cross_climb_down",function(p) --向下爬
	add_trigger("cross.heimiaozhai_climb_oneShot",'^[> ]*(你爬到了树顶。|你爬到了大树下。|你爬到了树干上。)',function()
		keepwalk()
	end)

	exe('climb down')
end)

--~~~~~~~~~~~~~~~~--
--  五毒教
--~~~~~~~~~~~~~~~~--
--cross_che_wdj_in   --见mazerandom
--cross_che_wdj_out  --见mazerandom
--cross_che_wdj_cuo_shitou
add_alias("cross_che_wdj_cuo_shitou",function(p) -- 五毒教 cuo 石头 需要有发光的石头
	add_trigger('cross.wudujiao_cuo.1','^[> ]*你拿出一块搓板,琢磨着把谁按上去搓个痛快...',function()
		walk_wait(1,function()
		    exe('out;n;e;get shitou;halt;w;s;look 山壁;enter 山壁')
			exe('cuo')
		end)
	end)
	add_trigger('cross.wudujiao_cuo.2','[> ]*你搓了搓发光的石头，发光的石头发出了一些淡淡的光亮。',function()
		del_trigger('cross.wudujiao_cuo')
		exe('s;keepwalk')
	end)
	exe('cuo')
end)

--~~~~~~~~~~~~~~~~--
--  无量山
--~~~~~~~~~~~~~~~~--

add_alias("cross_che_wl",function()
	add_trigger("cross.wuliang.1","古松粗大的枝干登时断折",function()
		del_trigger("cross.wuliang")
		walk_wait(1, keepwalk)
	end)

	exe("climb yafeng")	
end)

add_alias("cross_che_wlb",function() --无量山出来--这里检查了一下dodge

	add_trigger("cross.wuliang_oneShot","^[> ]*你终于一步步的终于挨到了桥头",function()
		keepwalk()
	end)
	exe("guo qiao")	

end)


--~~~~~~~~~~~~~~~~--
--  黑木崖
--~~~~~~~~~~~~~~~~--
add_alias("cross_che_ry",function()  --黑木崖zhulou	
	add_trigger("cross.riyue.1","^[> ]*你定了定神，走了出来。",function()
		del_trigger("cross.riyue")
		keepwalk()
	end)
	add_trigger("cross.riyue.2","^[> ]*你身上背的东西太多，竹篓负担不下。",function()
		exe("drop silver;enter zhu lou")
	end)
	add_trigger("cross.riyue.3","^[> ]*竹篓里已经有人了.*不下你。",function()
		walk_wait(5, function()
			exe("enter zhu lou")
		end)
	end)
	exe("enter zhu lou")
end)


--~~~~~~~~~~~~~~~~--
--  关外
--~~~~~~~~~~~~~~~~--
--市集不买 进去 再买
add_alias("cross_gw_wear_piqiu",function(p) --穿皮裘
	add_trigger('cross.gw_piqiu.1','^[> ]*皮裘并不是一件武器！',function()
		del_trigger('cross.gw_piqiu')
		walk_wait(0.3,function()
			exe('wear pi qiu;n')
			keepwalk()
		end)
	end)
	add_trigger('cross.gw_piqiu.2','^[> ]*你想增强什么武器？',function()
		del_trigger('cross.gw_piqiu')
		walk_wait(0.3,function()
			exe('sw;w;w;buy pi qiu')
			walk_wait(2,function()
				exe('e;e;ne;cross_gw_wear_piqiu')
			end)
		end)			
	end)
	add_trigger('cross.gw_piqiu.3','^[> ]*穷光蛋，一边呆着去！',function()
		del_trigger('cross.gw_piqiu')
		gps()			
	end)
	exe('enhance pi qiu')
end)

add_alias("crossgw_to_gw",function()
	add_trigger("cross.guanwai_river.1","^[> ]*松花江化冻了",function()
		del_trigger("cross.guanwai_river")
		exe("cross_river")
	end)
	add_trigger("cross.guanwai_river.2","^[> ]*你见江面结冻，便壮起胆子踩冰而过。",function()
		del_trigger("cross.guanwai_river")
		exe('e')
		keepwalk()		
	end)
	exe("e")
end)

add_alias("crossgw_from_gw",function()
	add_trigger("cross.guanwai_river.1","^[> ]*松花江化冻了",function()
			del_trigger("cross.guanwai_river")
			exe("cross_river")
	end)
	add_trigger("cross.guanwai_river.2","^[> ]*你见江面结冻，便壮起胆子踩冰而过。",function()
		del_trigger("cross.guanwai_river")

		exe('w')
		keepwalk()		
	end)
	exe("w")
end)

--~~~~~~~~~~~~~~~~--
--  蒙古
--~~~~~~~~~~~~~~~~--
--中部 大帐 南北回来 路径不对
add_alias('cross_mg_north_back',function()
	add_trigger('cross.mg_back.1', "^[> ]*系统回馈：R:lua Menggu Back$", function()
		del_trigger('cross.mg_back.1')
		local count = fangxiang_to_count('north;northeast;south;southeast')
		local linkscount = fangxiang_to_count(curRoom.exit) or 0
		
		if count == linkscount then
			exe("look;response R:lua Menggu Move Back")
			--keepwalk()
		else
			exe("sw;response R:lua Menggu Move Back")
		end
	end)
	add_trigger('cross.mg_back.2', "^[> ]*系统回馈：R:lua Menggu Move Back$", function()
		del_trigger('cross.mg_back')
		keepwalk()
	end)
	exe("n;response R:lua Menggu Back")
end)

add_alias('cross_mg_south_back',function()
	add_trigger('cross.mg_back.1', "^[> ]*系统回馈：R:lua Menggu Back$", function()
		del_trigger('cross.mg_back.1')
		
		local count = fangxiang_to_count('north;northeast;south;southeast')
		local linkscount = fangxiang_to_count(curRoom.exit) or 0
		
		if count == linkscount then
			exe("look;response R:lua Menggu Move Back")
		else
			exe("nw;response R:lua Menggu Move Back")
		end
	end)
	add_trigger('cross.mg_back.2', "^[> ]*系统回馈：R:lua Menggu Move Back$", function()
		del_trigger('cross.mg_back')
		keepwalk()
	end)
	exe("n;response R:lua Menggu Back")
end)


--~~~~~~~~~~~~~~~~--
--  神龙岛
--~~~~~~~~~~~~~~~~--
add_alias("cross_che_sld_boat",function()
	add_trigger("cross.maze_enter_boat.1","^[> ]*(你朝船夫挥了挥手便跨上岸去。|你沿着踏板走了上去。|小舟终于划到近岸，你从船上走了出来。|不一会儿就到了神龙岛，你纵身跃上码头。|不一会儿就到了天津塘沽口，你走上码头。|你从小船上跳了下来)",function()
		del_trigger("cross.maze_enter_boat.1")
		keepwalk()
	end)
	exe("enter boat")
end)


-- 一盏很普通的照明灯，看起来似乎没有什么特别。
add_alias("cross_sld_light",function() --look light

	add_trigger("cross.sld_light.1", "系统回馈：R:Shenlong light", function()
		exe("look light")
	end)

	add_trigger("cross.sld_light.2","^[> ]*你握住照明灯用力一按，只听到墙壁发出沉重的声音，墙上开了一个小门。", function()
		del_trigger("cross.sld_light")
		exe("n;keepwalk")
	end)

	add_trigger("cross.sld_light.3","^[> ]*你仔细看了一下照明灯，发现手握的地方非常光滑。",function()
		exe("push light;response R:Shenlong light")
	end)

	add_trigger("cross.sld_light.4","^[> ]*一盏很普通的照明灯，看起来似乎没有什么特别。",function()
		walk_wait(1, function()
			exe("look light")
		end)
	end)

	exe("push light;response R:Shenlong light")
		
end)

add_alias("cross_sld_zl",function(p) --sld 竹林

	add_trigger("cross.maze_sld.1", "系统回馈：R:Shenlong Zhulin", function()
		if curRoom.exit and have_fangxiang(curRoom.exit,"westup") then
			del_trigger("cross.maze_sld.1")
			exe("wu;keepwalk")
		else
			if curRoom.name and curRoom.name == "竹林" then
				walk_wait(0.5,function()
					exe("w;look") -- 如果设置brief了, 就没有出口信息了. 
					exe("response R:Shenlong Zhulin")
				end)
			else
				del_trigger("cross.maze_sld")
				exe("gps")
			end
		end
	end)

	exe("w;look") 
	exe("response R:Shenlong Zhulin")
	
end)

add_alias("cross_sld_climb_down",function()
	add_trigger("cross.sld_climb","^[> ]*你从.*面爬了.*，衣服都烂了，看起来十分狼狈。",function()
		del_trigger('cross.sld_climb')
		keepwalk()
	end)
	exe("climb down")	
end)

add_alias("cross_sld_climb_up",function()
	add_trigger("cross.sld_climb","^[> ]*你从.*面爬了.*，衣服都烂了，看起来十分狼狈。",function()
		del_trigger('cross.sld_climb')
		keepwalk()
	end)
	exe("climb up")	
end)


add_alias("cross_sld_sl",function(p) --sld 树林
	
	add_trigger("cross.maze_sld.1", "系统回馈：R:Shenlong Shulin",function()
		if curRoom.name and curRoom.name == "海滩" then
			del_trigger("cross.maze_sld.1")
			keepwalk()
		elseif  curRoom.name and curRoom.name == "树林" then
			local r = math.random(5)
			if r == 1 then
				exe("n")
			elseif r == 2 then
				exe("s")
			elseif r == 3 then
				exe("e")
			else
				exe("w")
			end
			exe("response R:Shenlong Shulin")
		else
			del_trigger("cross.maze_sld.1")
			exe("gps")
		end
	end)
	exe("w")
	exe("response R:Shenlong Shulin")
	
end)


--神龙岛over


-- Jumper 添加.

add_alias("cross_yuzhou_dukou", function()
	add_trigger("cross.yuzhou_dukou.wait","^[> ]*渡船缓缓靠岸，船上的船工摆出跳板，方便客人上下船。",function() 
		del_trigger("cross.yuzhou_dukou.wait")
		print("[lua]渝州渡口, 上船")
		exe("halt;enter")
		exe("guojiang_process")
		-- walk_wait(1, function()
		-- 	exe("bow;say 十年修得同船渡...;hehehe")
		-- end)
	end)

	add_trigger("cross.yuzhou_dukou.pass","^[> ]*船工放下跳板，招呼大家下船了。",function() 
		del_trigger("cross.yuzhou_dukou")
		print("[lua]渝州渡口, 下船")
		exe("halt;out")
		exe("keepwalk")
	end)
	--这里明显的方向有 enter 
	add_trigger("cross.yuzhou_dukou.look","这里明显的方向有.*enter",function() 
		del_trigger("cross.yuzhou_dukou.look")
		exe("halt;enter")
		exe("guojiang_process")
	end)

	printf("[lua] 渝州渡口处理, 过渡口, 先look一下.")
	exe("look")
end)


add_alias("cross_dcs_sm", function(p)
	local act = p[1]
	local dir = p[2]

	add_trigger("cross.dsc_sm_pass","^[> ]*(包铁大门被打开了|包铁大门被人打开了。|这里包铁大门已经打开了，你还敲什么啊？|这里包铁大门已经打开了，你还想怎样？)",function() 
		del_trigger("cross.dsc_sm_pass")
		print("[lua]点苍山山门, 进入")
		exe(string.format("halt;%s", dir))
		exe("keepwalk")
	end)
	printf("[lua] 点苍山山门, 先%s一下.", act)
	exe(act)

end)


add_alias("cross_thd_tlout", function()
	var.cross_thd_tlout_found = 0;

	local dirlist = {}
	dirlist[1] = 'north'
	dirlist[2] = 'south'
	dirlist[3] = 'east'
	dirlist[4] = 'west'
	add_trigger("cross.thd_tlout.move", "^[> ]*(桃林 - |什么？)", function(p)
		--printf("trigger: %s", p[1])
		if (p[1] == '什么？') then 
			-- 这里, 可能直接走出来了. 
			del_trigger("cross.thd_tlout")
			printf("--- 直接走出来了 ---")
			exe("keepwalk")
		else 
			walk_wait(0.2, function()
				local rnd = math.random(1, 4)
				local dir = dirlist[rnd];					
				exe(dir);
			end)
		end
	end)

	add_trigger("cross.thd_tlout.found", "^[> ]*你累的精疲力尽但始终无法走出这片桃林，(.*)面看起来好像是回去的路。", function(p)
		
		del_trigger("cross.thd_tlout")
		printf("found!")

		-- 系统回馈：cross_thdtlout = east
		add_trigger("cross.thd_tlout.look", "系统回馈：cross_thdtlout = (.*)", function(p)
			if (var.cross_thd_tlout_found == 1) then 
				del_trigger("cross.thd_tlout")
				printf("--- 找到出路 %s ---", p[1])
				walk_wait(1, function()
					exe(p[1])
					exe("keepwalk")					
				end)
				return;
			end 

			-- 这里, 看完了, 还没有的话, 就等2秒再看一下. 
			if (p[1] == 'north') then
				walk_wait(2, function()
					exe("look east;response cross_thdtlout east")
					exe("look west;response cross_thdtlout west")
					exe("look south;response cross_thdtlout south")
					exe("look north;response cross_thdtlout north")
				end)
			end
		end)

		--这是桃花岛的桃林，四周都是桃花，似乎是一个桃花阵。
		add_trigger("cross.thd_tlout.out", "这是桃花岛的桃林，四周都是桃花，似乎是一个桃花阵。", function()
			var.cross_thd_tlout_found = 1;			
		end)



		local dirs = {
			['东'] = 'e',
			['南'] = 's',
			['西'] = 'w',
			['北'] = 'n',
		}
		 
		local dir = dirs[p[1]]
		-- 先走到那个方向, 然后四个方向看一下.
		exe(dir)
		exe("look east;response cross_thdtlout east")
		exe("look west;response cross_thdtlout west")
		exe("look south;response cross_thdtlout south")
		exe("look north;response cross_thdtlout north")

	end)

	exe("unset brief;east")
end)


--cross_dls_tk
add_alias("cross_dls_tk", function()

--番僧把麻绳理顺，将藤筐扶稳后边道：好啦，上去吧。	
--番僧点了点头道：正好，筐正要放下去，你快进去吧。
--番僧点了点头说道：现在正在载人，你等下一拨吧。
	add_trigger("cross.dlstk_ask.enter", "(番僧把麻绳理顺，将藤筐扶稳后边道：好啦，上去吧。|番僧点了点头道：正好，筐正要放下去，你快进去吧。)", function()
		del_trigger("cross.dlstk_ask")
		exe("enter")
		exe("keepwalk")
	end)

	add_trigger("cross.dlstk_ask.wait", "番僧点了点头说道：现在正在载人，你等下一拨吧。", function()
		walk_wait(1, function()
			exe("zhaohu lama");
		end)
	end)

	exe("zhaohu lama");

end)


add_alias("cross_travel", function(p)
	add_trigger("cross.travel","^[> ]*车(声|身)一晃，应该已经到了目的地。",function() 
		del_trigger("cross.travel")
		print("[lua] $HIG$travel 到了...$NOR$")
		exe("keepwalk")
	end)
	printf("[lua] $HIG$travel to %s.$NOR$", p[1])
	exe(string.format("travel %s", p[1]))
end)



--- 提督府花园
local chy_danger_flag = 0
local chy_exit_flag = 0
local chy_list  = {"east", "north", "west", "south"}

local function cross_huayuan_look()
	chy_danger_flag = 0;
	chy_exit_flag = 0;
	chy_list = {"south", "north", "west", "east"}

	exe("look east;res R:chy east")
	exe("look south;res R:chy south")
	exe("look west;res R:chy west")
	exe("look north;res R:chy north")

end

add_alias("cross_huayuan", function(p)
	local chy_exit_dir = "";

	add_trigger("cross.tdf_hy.fail", "^[> ]*你心里一凉，默默念叨：完了，完了。。。", function()
		del_trigger("cross.tdf_hy")

		-- 几个清兵冲上来把你一顿胖揍：看你还敢进来不！
		check_busy(function()
			gps()
		end)

	end)

	add_trigger("cross.tdf_hy.exit_check", "比别的地方都茂盛。", function()
		chy_exit_flag = 1;
	end)
	add_trigger("cross.tdf_hy.danger_check", "得很危险的气息", function()
		chy_danger_flag = 1;
	end)
	add_trigger("cross.tdf_hy.res_check", "^[> ]*系统回馈：R:chy (.*)", function(p)
		if (chy_exit_flag == 1) then 
			printf(">>> 发现出口: %s", p[1])
			chy_exit_dir = p[1];
			chy_exit_flag = 2;
		elseif (chy_danger_flag == 1) then
			printf(">>> 发现危险区域: %s", p[1])

			local index_to_remove
			for i, v in ipairs(chy_list) do
				if v == p[1] then
					index_to_remove = i
					break
				end
			end

			if index_to_remove then
				table.remove(chy_list, index_to_remove)
				--printf("成功删除项目: %s", p[1])
			end
			chy_danger_flag = 0;		
		end

		if (p[1] == "north") then
			if (chy_exit_flag >= 1) then 
				del_trigger("cross.tdf_hy")
				check_busy(function()
					exe(string.format("go %s", chy_exit_dir))
					check_busy(function()
						exe("bo huacong")
						check_busy(function()
							exe("enter")
							check_busy(function()
								exe("keepwalk")
								return;
							end)
						end)
					end)
				end)
			else
				-- 这里, 随机选一个走. 
				--local random_index = math.random(1, #chy_list)
				local random_index = 1		-- 没出口就走第一个, 优先south
				local random_element = chy_list[random_index]
				printf("$HIY$>>> 准备走 %s 方向 <<<$NOR$", random_element)
				walk_wait(2, function()
					check_busy(function()
						exe(string.format("go %s", random_element));
						walk_wait(1, function()
							cross_huayuan_look();							
						end)
					end)
				end)
			end
		end
	end)

	SetVar("brief.count", 0, "brief.value", 0)
	exe("unset brief") -- 2024.12.16 更新后, 不设置look不到方向信息.
	cross_huayuan_look();

end)

add_alias("cross_luoyang_climb_tree", function()

	add_trigger("cross.luoyang_climb_tree", "^[> ]*大树上", function()
		del_trigger("cross.luoyang_climb_tree")
		exe("keepwalk")
	end)

	exe("climb tree");

end)

add_alias("cross_luoyang_climb_shucha", function()

	add_trigger("cross.luoyang_climb_shucha", "^[> ]*树杈上", function()
		del_trigger("cross.luoyang_climb_shucha")
		walk_wait(0.5, function()
			exe("keepwalk")
		end)
	end)

	exe("climb shucha");

end)

add_alias("cross_luoyang_climb_down", function()

	add_trigger("cross.luoyang_climb_down", "^[> ]*大树上 -", function()
		del_trigger("cross.luoyang_climb_down")
		walk_wait(0.5, function()
			exe("keepwalk")
		end)
	end)

	exe("climb down");

end)

add_alias("cross_luoyang_jump_down", function()

	add_trigger("cross.luoyang_jump_down", "^[> ]*小院", function()
		del_trigger("cross.luoyang_jump_down")
		walk_wait(0.5, function()
			exe("keepwalk")
		end)
	end)

	exe("jump down");

end)
	

--你趟水往横现河走了过去。

add_alias("cross_qinzhou_tang", function()

	add_trigger("cross.qinzhou_tang", "你趟水往.*走了过去。", function()
		del_trigger("cross.qinzhou_tang")
		exe("keepwalk")
	end)

	exe("tang");

end)


--~~~~~~~~~~~~~~~~--
--  凌霄城
--~~~~~~~~~~~~~~~~--
add_alias("cross_lxc_yell",function()
	add_trigger("cross.lxc.2","^[> ]*(吊桥已经放下来|只听得轧轧声响，吊桥缓缓放下)",function()
		del_trigger("cross.lxc.2")
		exe("n")
		keepwalk()
	end)
	--exe("tell zzxc in;tell @damixs in;yell bridge")		
	exe("yell bridge")		
end)

--出凌霄城城门
-- 六名雪山弟子一齐转动机关，吊桥便又升了起来。
-- 桥头 - 


add_alias("cross_lxc_gate", function()

	add_trigger("cross.lxc_gate.finish.normal", "^[> ]*桥头 - ", function()
		del_trigger("cross.lxc_gate")
		exe("cross_delay 1")
	end)

	-- ┌───桥头───────────────────────────────┐
	add_trigger("cross.lxc_gate.finish.xiyu", "^[> ]*┌.*桥头.*┐", function()
		del_trigger("cross.lxc_gate")
		exe("cross_delay 1")
	end)


	add_trigger("cross.lxc_gate.err1", "^[> ]*六名雪山弟子一齐转动机关，吊桥便又升了起来。", function()
		printf(">>> 吊桥正好被升起了, 再降一次吊桥 ... <<<")
		walk_wait(0.2, function()
			exe("jiang bridge;s");
		end)
	end)
	exe("jiang bridge;s");
end)

-- 大轮寺山门 - 
-- 这个方向没有出路。
add_alias("cross_pull_gate_sd", function()
	add_trigger("cross.pull_gate_sd.finish", "大轮寺山门 - ", function()
		del_trigger("cross.pull_gate_sd")
		exe("cross_delay 1")
	end)

	add_trigger("cross.pull_gate_sd.err1", "^[> ]*这个方向没有出路。", function()
		printf(">>> 没出去, 再来一次 ... <<<")
		walk_wait(0.2, function()
			exe("pull gate;sd;look");
		end)
	end)
	printf(">>> cross_pull_gate_sd <<<")
	exe("pull gate;sd;");
end)

add_alias("cross_open_door_out", function()
	printf(">>> cross_open_door_out <<<")
	exe("open door;out;keepwalk");
end)

add_alias("cross_xinyang_damen", function()	
	local idlist = {}
	local cmd
	add_trigger("cross.xinyang_damen.npcid", "^[> ]*府衙守卫 \\S+\\((.*)\\)", function(p)
		--printf(">>>id: %s", string.lower(p[1]))
		table.insert(idlist, string.lower(p[1]))
	end)

	add_trigger("cross.xinyang_damen.look_done", "^[> ]*系统回馈：R:xydm look", function(p)
		exe("put coin in bao;wd")
		for _, id in ipairs(idlist) do
			Run("get 1 coin from bao")
			cmd = string.format("throw coin at %s~@eastup", id)
			Run(cmd)
		end
		del_trigger("cross.xinyang_damen")
		exe("eu;get coin;get coin from bao;north;keepwalk")
	end)
	exe("look;response R:xydm look")
end)


add_alias("cross_xydt", function()

	add_trigger("cross.xydt.enter.ok", "^[> ]*你径直往大厅走去。", function()
		del_trigger("cross.xydt")
		exe("keepwalk")
	end)

	add_trigger("cross.xydt.enter.fail", "^[> ]*什么？", function()
		del_trigger("cross.xydt.enter")
		-- 赵小三在你的耳边悄声说道：我就告诉你吧，到门前，轻扣二下(kou 2)，再重拍九下(pai 9)，自然会有人给你开门。
		-- 你说话太快，对方听不懂，慢点说吧。
		-- 门里闪出一个身影，迅速把你拉了进去。
		-- 你在门上轻叩了一下，里面毫无反应。
		-- 赵小三说道：「我不是告诉过你了嘛？」   --这种情况, 随便去敲一下, 再来问
		add_trigger("cross.xydt.get", "^[> ]*赵小三在你的耳边悄声说道：我就告诉你吧，到门前，.*\\((.*)\\)，再.*\\((.*)\\)，自然会有人给你开门。", function(p)
			exe(string.format("w;%s;%s", p[1], p[2]))
		end)

		add_trigger("cross.xydt.delay", "^[> ]*你说话太快，对方听不懂，慢点说吧。", function()
			walk_wait(1, function()
				exe("ask zhao xiaosan about 拜访赵家")
			end)	
		end)

		add_trigger("cross.xydt.told", "^[> ]*赵小三说道：「我不是告诉过你了嘛？」", function()
			walk_wait(1, function()
				exe("w;kou 2;pai 9")
			end)	
		end)

		add_trigger("cross.xydt.done", "^[> ]*门里闪出一个身影，迅速把你拉了进去。", function()
			del_trigger("cross.xydt")

			exe("keepwalk")
		end)

		add_trigger("cross.xydt.wrong", "^[> ]*(你在门上轻叩了一下，里面毫无反应。|可是里面毫无反应。|你在门上重拍了一下，里面毫无反应。)", function()
			close_trigger("cross.xydt.wrong")
			walk_wait(1, function()
				open_trigger("cross.xydt.wrong")
				exe("e;ask zhao xiaosan about 拜访赵家")
			end)	
		end)


		exe("e;ask zhao xiaosan about 拜访赵家")
	end)

	exe("enter")

end)

-- 梅岭古道那里, 因为有busy, 单独加一个处理.
add_alias('cross_mlgd_repeat',function(p) 
    local dir = p[-1] or ''
    if dir == '' then
	    gps()
	else
		local repeat_dir = dir
		local repeat_flag = false

		add_trigger("cross.repeat.1","^[> ]*(.*)",function(p)
		
		    local repeat_msg = { -- 重复的描述
			"山道往上愈发难行，你不得不缓下脚步。", -- 梅岭古道
			"你的动作还没有完成，不能移动。",
		    --"",	
		    }
			local info = p[1]
			for _,v in pairs(repeat_msg) do
			    if string.find(info,'^'..v) then
			--	print('repeat true')
				    repeat_flag = true
					break
				end
			end
		end)
		
		add_trigger("cross.repeat.2", "系统回馈：R:mlgd repeat", function(p)
			if repeat_flag == false then
				del_trigger("cross.repeat")
				exe("after_crush")
			else
				walk_wait(1, function()
					repeat_flag = false
					exe(dir)
					exe("response R:mlgd repeat")
				end)
			end
		end)

		dir = string.gsub(repeat_dir,'|',';')
        exe(dir)
        exe("response R:mlgd repeat")

	end
end)


local lua_cross_npc_move = ""
local lua_cross_npc_space = ""
local lua_cross_npc_id = ""
local lua_cross_npc_space_rev = ""
local lua_cross_npc_need_clear = 0

add_alias("cross_npc", function(p)
    local cross_npc_need_clear = 0;
    if (p[1] == "") or (p[2] == "") or (p[3] == "") then
        printf("需要参数")
        return;
    end

	lua_cross_npc_need_clear = 0

    lua_cross_npc_move = p[1]
    lua_cross_npc_space = p[2]
    lua_cross_npc_id = p[3]
	p[4] = p[4] or ""
    if (p[4] ~= "") then
        lua_cross_npc_id = string.format("%s %s", p[3], p[4])
    end
    lua_cross_npc_space_rev = get_fan_fangxiang(lua_cross_npc_space)

    --printf("[lua_cross_npc] 目标方向:%s, 迂回方向: %s,%s, 目标ID:%s", lua_cross_npc_move, lua_cross_npc_space, lua_cross_npc_space_rev, lua_cross_npc_id)
    
    local cross_msg_list = { -- 挡路的描述
        "^[> ]*亲兵拦住了你的去路，大声喝到：敢闯吕大人的家，你不想活了？",
        "^[> ]*侍卫伸手拦住你朗声说道：里面没什么好看的，马上离开这里....！",
        "^[> ]*衙役喝道：「威……武……」",
        "^[> ]*衙役挡住了你的去路。",
        "^[> ]*崔员外挡住了你的去路。",
        "^[> ]*官兵挡住了你的去路。",
        "^[> ]*黑甲军士挡住了你的去路。",
        "^[> ]*亲兵拦住了你的去路，大声喝到：敢闯吕大人的家，你不想活了？",
        "^[> ]*士卒挡住了你的去路。",
        "^.*侍卫伸手把你给拦住了：“想混吃混喝不成？...”",
        "^[> ]*守门将领挡住了你的去路。",
        "^[> ]*王兴隆挡住了你的去路。",
        "^[> ]*将军府守卫挡住了你的去路。",
        "^[> ]*府衙亲兵挡住了你的去路。",
        "^[> ]*昆.格桑挡住了你的去路。",
        "^[> ]*噶伦.甘旦白居挡住了你的去路。",
        "^[> ]*多吉扎西挡住了你的去路。",
		"^[> ]*庄丁挡住了你：喂，你总该意思意思吧？",
		"^[> ]*..衙役喝道：「威……武……」",
		"^[> ]*甲士挡住了你的去路。",
		"^[> ]*宫城守卫拦住了你的去路：行宫重地，不得擅入！",
		"^[> ]*家丁挡住了你的去路。",
		"^[> ]*宫卫挡住了你的去路。",
    }

    for i, patt in pairs(cross_msg_list) do
        --printf("%d: %s", i, patt)
        add_trigger(string.format("cross.pass_npc.msg_list_%d", i), patt, function(p)
			local msg = line[1]
			printf(">>> 有人挡路!!! <<<")
            lua_cross_npc_need_clear = 1
			
			-- 这里, 增加一下塔尔寺2个NPC拦路的处理.
			if string.find(msg, "昆.格桑") then 
				lua_cross_npc_id = "kun gesang"
			end
			--噶伦.甘旦白居(Gelun gandanbaiju)
			if string.find(msg, "噶伦.甘旦白居") then 
				lua_cross_npc_id = "gelun gandanbaiju"
			end

		end)
    end

    add_trigger("cross.pass_npc.check", "系统回馈：R:cross_npc", function(p)
        if (lua_cross_npc_need_clear == 1)  then
            lua_cross_npc_need_clear = 0;
            walk_wait(0.1, function()
                exe(lua_cross_npc_space);
                local cmd = string.format("get 1 coin from bao;throw coin at %s~@%s", lua_cross_npc_id, lua_cross_npc_space_rev)
                Run(cmd)
                exe(lua_cross_npc_space_rev)
                exe("get coin")
                exe(lua_cross_npc_move)
                exe("response R:cross_npc")
            end)
        else
            del_trigger("cross.pass_npc")
            exe("get coin from bao")
            exe("keepwalk")
        end
    end);

    exe("put coin in bao;get 1 coin from bao")
    exe(lua_cross_npc_move)
    exe("response R:cross_npc")

end)


add_alias("cross_wl_mhz", function()
	local out_mark = 0
	add_trigger("cross.wl_mhz.continue", "系统回馈：R:cross_wl_mhz_check", function()
		--Printf(">>>>>>> mark = %d <<<<<<", out_mark)

		if out_mark == 1 then
			del_trigger("cross.wl_mhz")
			exe("keepwalk")
			--walk_after_reloction()
		elseif out_mark == 2 then
			walk_wait(1, function()
				exe("look;response R:cross_wl_mhz_check")		
			end)
		elseif out_mark == 3 then
			printf(">>> 眼瞎中, 等5秒再看 <<<")
			walk_wait(5, function()
				exe("look;response R:cross_wl_mhz_check")		
			end)
		else
			walk_wait(0.2, function()
				exe("e;response R:cross_wl_mhz_check")
			end)
		end
	end)
	add_trigger("cross.wl_mhz.out", "^[> ]*羊肠小路 -", function()
		--Printf(">>>>>>> 羊肠 hit! <<<<<<<<<")
		out_mark = 1;
	end)
	add_trigger("cross.wl_mhz.cimu", "你是一个瞎子，看不见东西。", function()
		out_mark = 3;
	end)

	add_trigger("cross.wl_mhz.wrong", "^[> ]*这个方向没有出路。", function()
		if out_mark == 0 then
			out_mark = 2;
		end
	end)

	exe("e;response R:cross_wl_mhz_check")
end)


add_alias("cross_mr_wfr", function()

	add_trigger("cross.mr_wfr.1", "白色者次之，那是李靖，红色者最娇艳而最小，那是红拂女。如果红花大过了紫花、白花，便属", function()
		walk_wait(1, function()
			exe("answer 风尘三侠")
		end)
	end)

	add_trigger("cross.mr_wfr.2", "开起来或迟或早，花朵又有大有小。它处处东施效颦，学那十八学士，却总是不像", function()
		walk_wait(1, function()
			exe("answer 落第秀才")
		end)
	end)

	add_trigger("cross.mr_wfr.3", "那是铁拐李和何仙姑，要是少了这两种颜色，虽然是八色异花，也不能算也不叫我说的这种，那叫做", function()
		walk_wait(1, function()
			exe("answer 八仙过海")
		end)
	end)

	add_trigger("cross.mr_wfr.4", "「大理有一种名种茶花，是天下的极品，一株上共开十八朵花，朵朵颜色不同，", function()
		walk_wait(1, function()
			exe("answer 十八学士")
		end)
	end)

	-- 王夫人说道：「既然你精通茶花一道，很合我的口味，就破例允许你进入
	add_trigger("cross.mr_wfr.finish", "「既然你精通茶花一道，很合我的口味，就破例允许你进入", function()
		del_trigger("cross.mr_wfr")
		walk_wait(1, function()
			exe("s;cross_busy")
		end)
	end)

	walk_wait(1, function()
		exe("ask wang furen about 茶花")
	end)
end)


add_alias("cross_pxwf_ms", function() 
	add_trigger("cross.pxwf_ms.1", "当铺老板", function()
		exe("buy im_460")
	end)

	add_trigger("cross.pxwf_ms.2", "^[> ]*你向当铺买下一张射月弓。", function()
		check_busy(function()
			exe("w;#16 n;unset brief")
		end)
	end)

	add_trigger("cross.pxwf_ms.3", "平西王 吴三桂\\(Wu sangui\\)", function()
		walk_wait(1, function()
			exe("ask wu sangui about 射月弓")
		end)
	end)

	add_trigger("cross.pxwf_ms.4", "吴三桂说道：「那是我最喜爱的一样事物，却在三年前丢了，估计是内奸所为", function()
		walk_wait(1, function()
			exe("give gong to wu sangui")
		end)
	end)

	add_trigger("cross.pxwf_ms.5", "你给吴三桂一张射月弓。", function()
		walk_wait(1, function()
			exe("push desk")
		end)
	end)

	add_trigger("cross.pxwf_ms.6", "你推开书桌，发现了一条秘道。", function()
		del_trigger("cross.pxwf_ms")
		exe("down;cross_busy")
	end)

	add_trigger("cross.pxwf_ms.7", "^[> ]*萍水逢\\(Ping shuifeng\\)", function()
		exe("ask ping shuifeng about 射月弓")
	end)

	add_trigger("cross.pxwf_ms.8", "^[> ]*萍水逢很嚣张地说道：「我还以为此事做的人不知鬼不觉，", function()
		exe("kill ping shuifeng")
	end)

	add_trigger("cross.pxwf_ms.9", "^[> ]*萍水逢死了。", function()
		exe("get sheyue gong from corpse")
	end)

	add_trigger("cross.pxwf_ms.10", "^[> ]*你从萍水逢的尸体身上搜出一张射月弓。", function()
		exe("w;w;e;n;n;n;n")
	end)

	--exe("set brief 3;#16 s;e")  -- 当铺没有射月弓了, 需要每次去找
	exe("s;s;s;e")
end)


add_alias("cross_gyz_mhz_in",function()
		add_trigger("cross.gyz_mhz.try","^[> ]*巨猿挡住了你的去路。",function()
			check_busy(function()
				exe("give 1 banana to ju yuan")	
			end)
		end)

		add_trigger("cross.gyz_mhz.finish","^[> ]*芦苇荡 - ",function()
			del_trigger("cross.gyz_mhz")
			del_trigger("cross.gyz_mhz")
			--exe("s")
			walk_wait(0.1, keepwalk)	-- 等一点时间
		end)

		add_trigger("cross.gyz_mhz.ask","^[> ]*巨猿一把抢过香蕉，连皮带肉吃进肚里。",function()
			check_busy(function()
				exe("south")	
			end)
		end)
		exe("south")
end)

-- 大轮寺藤筐出来
add_alias("cross_dls_tk_out", function()
	add_trigger("cross.dls_tk_out.place", "^[> ]*(湖边|绞盘) - ", function()
		del_trigger("cross.dls_tk_out")
		walk_wait(0.1, keepwalk)
	end)

	add_trigger("cross.dls_tk_out.down_oneShot", "^[> ]*藤筐离地面越来越近，终于腾的一声着了地", function()
		exe("out");
	end)

	exe("out");
end)

-- 凉州矮山, 进入万兽山庄路线, 推巨岩.
-- 山洞口 - 
-- push ju yan <07:00:23>
-- 你一咬牙双手推在巨岩上，全身发力，巨岩居然开始移动了。
-- l <07:00:24>
-- 矮山 - 
--     这里是一座光秃秃的矮山，除了石头还是石头，一座巨大的岩石当在一处山洞(dong)之前。
--     你可以看看(look):dong，<air>。
--     「隆冬」: 夜幕低垂，满天繁星。

--     这里明显的方向有 enter、northwest 和 south。

--     巨岩(Ju yan)
-- 巨岩被推在一旁，山洞的进口可以容一人侧身而过。

-- 巨岩挡在洞口，你进不去。

add_alias("cross_lz_juyan", function()
	add_trigger("cross.lz_juyan.done", "^[> ]*山洞口 - ", function()
		del_trigger("cross.lz_juyan")
		walk_wait(0.1, keepwalk)
	end)

	add_trigger("cross.lz_juyan.open", "^[> ]*巨岩被推在一旁，山洞的进口可以容一人侧身而过。", function()
		exe("enter");
	end)

	add_trigger("cross.lz_juyan.block", "^[> ]*巨岩挡在洞口，你进不去。", function()
		exe("push ju yan");
	end)

	exe("enter");
end)

add_alias("cross_gsmr_mt_xl", function()
	exe("w;n;w;s;s;e;e;w;keepwalk")
end)

add_alias("cross_gsmr_xl_mt", function()
	exe("e;s;n;w;n;n;e;s;e;keepwalk")
end)

-- 逻娑城 石轮殿 -> 密道
add_alias("cross_lscsld", function()
	local step1, step2 = GetVar("lsc.act1", "lsc.act2")
	
	add_trigger("cross.lscsld_turn_oneShot", "^[> ]*你将法轮向左转动了.*圈。", function()
		walk_wait(1, function()
			exe(string.format("turn %s", step2))
			walk_wait(1, keepwalk)
		end)
	end)
	exe(string.format("turn %s", step1))
end)

-- 扬州赏月台
add_alias("cross_yzsyt", function()
	add_trigger("cross.yzsyt.climb", "你像只小猴子一样在树上窜上窜下。", function()
		walk_wait(2, function()
			check_busy(function()				
				exe("yun recover;climb tree")
			end)
		end)
	end)

	add_trigger("cross.yzsyt.done", "你蹭的一声，从树上跳到了赏月台里。", function()
		del_trigger("cross.yzsyt")
		del_timer("walk_wait")
		exe("keepwalk")
	end)

	exe("climb tree")
end)