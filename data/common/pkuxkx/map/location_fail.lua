gps_fail_times = gps_fail_times or 0
gps_last_move_dir = ""

--迷宫或者 很多重名房间 辅助定位，随机移动有时候太慢了
local maze_gps = {
	["黑沼"] =  function()
                    local r = math.random(6)
                    if r == 1 then
                        exe("e;n;w;s;s;w;gps_after_move")
                    elseif r == 2 then
                        exe("n;w;s;s;w;gps_after_move")
                    elseif r == 3 then
                        exe("w;s;s;w;gps_after_move")
                    elseif r == 4 then
                        exe("s;s;w;gps_after_move")
                    else
                        exe("s;w;gps_after_move")
                    end
                end,
	["竹林小路"] =	function()
					-- 武当山竹林小路
                    exe("e;w;n;s;gps_after_move")
                end,
	["云海"] =	function()
                    exe("w;s;gps_after_move")
                end,
	["小船"] =	function()
                    exe("jump bank;gps_after_move")
                end,
	["茶花林"] = function()
                    exe("s;n;w;n;n;e;s;e;gps_after_move")
                end,

	["迷魂阵你一旦走进了迷魂阵，"] = function()
		            exe("e;e;e;e;e;e;e;e;e;e;gps_after_move") -- 无量山
				end,

	["芦苇荡"] = function()
			-- 归云庄
				local r = math.random(20)
					if r==1 then
						exe("n;gps_after_move")
					elseif r==2 then
						exe("e;n;gps_after_move")
					elseif r==3 then
						exe("e;e;n;gps_after_move")
					elseif r==4 then
						exe("e;e;e;n;gps_after_move")
					elseif r==5 then
						exe("w;e;e;e;n;gps_after_move")
					elseif r==6 then
						exe("s;w;e;e;e;n;gps_after_move")
					elseif r==7 then
						exe("w;s;w;e;e;e;n;gps_after_move")
					elseif r==8 then
						exe("n;w;s;w;e;e;e;n;gps_after_move")
					elseif r==9 then
						exe("e;n;w;s;w;e;e;e;n;gps_after_move")
					elseif r==10 then
						exe("e;e;n;w;s;w;e;e;e;n;gps_after_move")
					else
						exe("e;n;w;s;w;e;e;e;n;gps_after_move")
					end							                    
                end,					
	["天地会暗道"] = function()
						exe("n;n;s;s;w;e;n;n;n;n;gps_after_move")
					end,
	["地下河"] = function()
						exe("s;s;s;gps_after_move")
					end,
					--地下河

--  这是归云庄 前的太湖边 上的树林子，里面看起来阴森森的，让人不禁心寒！
--  截取 name + desc的10个字吧
--  很多迷宫都叫树林...
	["树林这是归云庄前的太湖边"] = function()
						exe("n;n;n;n;n;gps_after_move")
					end,

	["小船这艘小船是庄内的交通"] = function()
						murong_row_boot("row qinyun",function() exe("gps_after_move") end)
					end,

	["竹林好一片郁郁葱葱的竹林"] = function()
						exe("w;w;w;w;e;e;e;ed;gps_after_move")						
					end,

	--一片茂密的竹林，一眼   , 西湖竹林
	["竹林一片茂密的竹林，一眼"] = function()
						exe("e;e;e;gps_after_move")						
					end,
	
	["树林到处开满了奇花异草，"] = function()
						local r = math.random(10)
						if r==1 then
							exe("n;w;w;w;w;w;gps_after_move")
						elseif r==2 then
							exe("s;w;w;w;w;w;gps_after_move")
						elseif r==3 then
							exe("e;w;w;w;w;w;gps_after_move")
						else
							exe("w;w;w;w;w;w;gps_after_move")
						end
					end,
	["大沙漠这是一片一望无际的大"] = function()
						if curRoom.desc and string.find(curRoom.desc,"看来要走出这块沙漠并非易事。") then
							check_busy(function()
								exe("drink;drink;drink;drink;w;gps_after_move") --白驼山
							end)
						else
							exe("e;e;e;e;s;s;s;s;e;e;e;e;gps_after_move") -- 明教
						end
					end,
	["休息室这是黑木崖总堂所设的"] = function()
						exe("open men;e;gps_after_move")
					end,
	["休息室"] = function()
						--exe("open men;n;e;gps_after_move")
						local r = math.random(10)
						if r==1 then
						    exe("open men;e;gps_after_move")
						elseif r==2 then
						    exe("open men;s;gps_after_move")
						elseif r==3 then
						    exe("open men;w;gps_after_move")
						else
						    exe("open men;n;gps_after_move")
						end
					end,
	["青竹林"] = function()
						exe("s;gps_after_move")
					end,
	["果林"] = function()
                        exe('do 4 south;gps_after_move')			
					end,
	["川西土路"] = function()
						local roomexit = curRoom.exit or ""
						if have_fangxiang(roomexit,"westup") then
							exe("wu;gps_after_move")
						else 
                        	exe('nw;gps_after_move')			
						end
					end,
					
	["松林走入松林，视线不如先"] = function() --凌霄松林
						printf("$HIR$>>> 凌霄松林, sd方向走 <<< $NOR$")
						walk_wait(0.5,function()
							exe("sd;sd;sd;gps_after_move")
						end)
					end,
	["小沙漠这里是一片不大的沙漠"] = function() --南疆沙漠
						exe("nw;sw;se;ne;drink;gps_after_move")
					end,

	["竹林这是一片密密的竹林。"] = function()
						local roomexit = curRoom.exit or ""
						if have_fangxiang(roomexit,"west") and have_fangxiang(roomexit,"northwest") then
						--1473 这个房间有个出口west 通向山野小径
							exe("w;gps_after_move")
						elseif have_fangxiang(roomexit,"northwest") and not have_fangxiang(roomexit,"west") then
							local r=math.random(2)
							if r==1 then
								exe("se;n;s;w;e;w;e;e;s;w;n;nw;n;gps_after_move")
							else
								exe("nw;n;gps_after_move")
							end
						else
							local r=math.random(4)
							if r==1 then
								exe("e;e;e;e;e;gps_after_move")
							elseif r==2 then
								exe("w;w;w;w;w;e;gps_after_move")
							elseif r==3 then
								exe("s;s;s;s;s;gps_after_move")
							else
								exe("n;n;n;n;n;gps_after_move")
							end

						end

					end,
	["五行洞"] = function()
	                local r = math.random(10)
					if r>2 then
					    exe('e;s;n;w;n;e;s;gps_after_move')
					else
						local r=math.random(10)
							if r==1 then
								exe("e;e;e;gps_after_move")
							elseif r==2 then
								exe("s;s;s;gps_after_move")
							elseif r==3 then
								exe("w;w;w;gps_after_move")
							else
								exe("n;n;n;gps_after_move")
							end
						end
					end,
	["马车"] = function()
						exe("xia;gps_after_move")
					end,
	["山路山路陡峭，林中郁郁葱"] = function()
							exe("su;su;su;su;s;gps_after_move")
					end,
	["蛇谷荒地"] = function()
					end,
	["练习室这是桃花岛的音乐练习"] = function()
							exe("n;w;n;e;n;w;gps_after_move")
					end,			
	["山洞中这里是一座不知名的山"] = function()
		leave_jqg()
	end,

	["桃林你仿佛走进了一个迷宫"] = function()
		add_trigger("cross.thd_tlout_oneShot", "系统回馈：R:walking check", function()
			after_gps();
		end)
		exe("cross_thd_tlout")
	end,


	["坟地"] = function()
		exe("#7 e;#7 s;se;gps_after_move")
	end,
	["木船一艘小木船，看起来弱"] = function()
		-- 神龙岛木船,  等下船就好.
		add_trigger("leave_sld_boat_oneShot", "你感觉过了好长时间，正在昏昏欲睡间，感觉船震了一下，原来是靠岸了。", function()
			printf("$HIR$>>>下了神龙岛木船<<<$NOR$")
			wa(1, function()
				gps()			
			end)
		end)
		printf("$HIR$>>>在神龙岛木船上, 等下船<<<$NOR$")
	end,
	["小木船一艘小木船，最少也能"] = function()
		-- 神龙岛木船,  等下船就好.
		-- 你沿着踏板走了上去。
		-- 船夫对你说道：“到了，上岸吧。”，随即把一块踏脚板搭上岸边。
		add_trigger("leave_thd_boat_oneShot", "船夫对你说道：“到了，上岸吧。”，随即把一块踏脚板搭上岸边。", function()
			printf("$HIR$>>>下了桃花岛木船<<<$NOR$")
			wa(1, function()
				gps()			
			end)
		end)
		printf("$HIR$>>>在桃花岛木船上, 等下船<<<$NOR$")
	end,

}

add_alias("gps_after_move",function(p)
	-- 重新定位重新走.
	-- 这里, 需要先做个触发, 再动作. 
	add_trigger("cross.gps_after_move_oneShot", "系统回馈：R:check_again", function()
		walk_after_reloction()
	end)
	exe("response R:check_again")
end)


-- 根据上一步的方向, 获取一个最优随机移动方向
function get_random_move(exits, last)
	exits = exits or curRoom.exit
	local dirs = {}
	local rev_dir = get_fan_fangxiang(last)
	local ret = ""

	for k in string.gmatch(exits..';','(.-);') do
		if (k ~= rev_dir ) then 
			table.insert(dirs,k)
		end
	end

	local n = #dirs

	if (n > 0) then
		ret = dirs[math.random(n)]
	else
		ret = rev_dir
	end 
	return ret
end


function gps_fail()

	printf("$BNK$$HIR$$REV$$HIW$[lua] !!! gps_fail !!!, room:<%s> $NOR$", curRoom.name)
	
	-- 韩世忠任务有点问题, 总进入后自动寻路, 发现是韩世忠副本, 就停下
	if (string.find(curRoom.name, "韩世忠任务副本")) then 
		printf("$HIM$ >>> 韩世忠副本, 不定位 <<< $NOR$")
		return;
	end

	-- 苗岭山林, 不定位. 
	if (string.find(curRoom.name, "苗岭山林")) then 
		printf("$HIM$ >>> 苗岭山林, 不定位 <<< $NOR$")
		return;
	end

	-- 苗岭山林, 不定位. 
	if (string.find(curRoom.name, "的屋顶")) then 
		exe("leap down;gps_after_move")
		return;
	end

	-- 西域, 单独处理
	if string.find(curRoom.desc, "两侧的景色几乎完全没有变化，除了天上盘旋的秃鹫之外，你几乎看不到任何活物") then 
		printf("$HIM$ >>> 西域, 随机走一个方向到能识别的房间 <<< $NOR$")
		xiyu_move()
		return;
	end


	if (curRoom.name == "马车") then 
		printf("$HIM$ >>> 马车, 不定位 <<< $NOR$")
		return;
	end

	-- 胡一刀任务, 不定位.
	if (curRoom.name == "林中小屋") then 
		printf("$HIM$ >>> 胡一刀副本林中小屋, 不定位 <<< $NOR$")
		return;
	end

	-- 黑木崖竹篓内, 不定位.
	if (curRoom.name == "竹篓内") then 
		printf("$HIM$ >>> 黑木崖竹篓内, 不定位 <<< $NOR$")
		return;
	end

	-- 白雕的后背 - 
	if (curRoom.name == "白雕的后背") then 
		printf("$HIM$ >>> 在飞行, 不定位 <<< $NOR$")
		return;
	end

	-- 太湖 - 
	if (curRoom.name == "太湖") then 
		printf("$HIM$ >>> 太湖, 不定位 <<< $NOR$")
		return;
	end

	if curRoom.name == "小舟" then
		exe("out")
	end	

	-- local desc = string.sub(curRoom.desc,1,20) --截取20个字
	-- 	  desc = var.roomname .. desc

    gps_fail_times = gps_fail_times + 1

    if gps_fail_times > 100 then
        printf("$BNK$$HIR$$REV$$HIW$[lua] !!! gps_fail_times > %d , 停止定位, 请检查地图或脚本!!!  当前房间:<%s> $NOR$", curRoom.name, gps_fail_times)
        return
    end

	local desc = utf8_sub(curRoom.desc ,1, 10) --截取10个汉字, 改utf8后, 要用utf8_sub来确保抓前10个汉字
	desc = curRoom.name .. desc

	if maze_gps[desc] then
		maze_gps[desc]()
	elseif maze_gps[curRoom.name] then
		maze_gps[curRoom.name]()
	elseif string.find(curRoom.desc, "这里是一处.*，人迹罕至，也不知道你怎么会来到这里的。") then 
		-- 迷宫里面.
		exe("cross_leave_maze")
		return
	else
		-- if string.find(curRoom.desc, "这里是一处.*，人迹罕至，也不知道你怎么会来到这里的。") then 
		-- 	if (gps_last_move_dir ~= "") then				
		-- 		local rev_dir = get_fan_fangxiang(gps_last_move_dir)
		-- 		printf("$HIR$>>> 随机移动进入迷宫, 走回上一步 %s 方向, 出口: %s  <<<$NOR$", rev_dir, curRoom.exit)		
		-- 		exe(rev_dir .. ";gps_after_move")
		-- 		return
		-- 	end
		-- end
		walk_wait(1, function()
			-- 自己重新写一个. 
			local n = get_random_move(curRoom.exit, gps_last_move_dir)
			printf("$HIR$>>> GPS 定位失败, 随机移动, 走 %s 方向, 上一步 %s, 出口: %s  <<<$NOR$", n, gps_last_move_dir, curRoom.exit)		

			gps_last_move_dir = n			
			exe(n .. ";gps_after_move")
		end)
		-- 这里, 进入随机移动模式,  为了确保抓到出口信息, 先look一下. 
		exe("look")
	end
end

function xiyu_move()
	local move_count = 0
	add_trigger("walk.xiyu_move.check", "<GA RoomInfo>.*id: (.*)<", function()
		if (move_count > 20) then
			del_trigger("walk.xiyu_move.check")
	        printf("$BNK$$HIR$$REV$$HIW$[lua] !!! 西域找路失败!请检查地图或脚本!!!$NOR$")
		elseif (curRoom.id == 0) then
			move_count = move_count + 1
			gps_last_move_dir = get_random_move(curRoom.exit, gps_last_move_dir)
			exe(gps_last_move_dir)
		else 
			del_trigger("walk.xiyu_move.check")
			exe("walk_set_go")		
		end
	end)

	gps_last_move_dir = get_random_move(curRoom.exit, gps_last_move_dir)
	exe(gps_last_move_dir)

end