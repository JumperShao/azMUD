-- GMCP处理, 把收到的Status信息保存下来, 也发到lordstar变量里面.

gmcp = gmcp or {}

gmcp.status = gmcp.status or {}

gmcp.status.combat_exp = gmcp.status.combat_exp or 0
gmcp.status.potential = gmcp.status.potential or 0

gmcp.status.qi = gmcp.status.qi or 0
gmcp.status.eff_qi = gmcp.status.qi or 1
gmcp.status.max_qi = gmcp.status.max_qi or 1

gmcp.status.neili = gmcp.status.neili or 0
gmcp.status.max_neili = gmcp.status.max_neili or 1

gmcp.status.jing = gmcp.status.jing or 0
gmcp.status.eff_jing = gmcp.status.eff_jing or 1
gmcp.status.max_jing = gmcp.status.max_jing or 1

gmcp.status.jingli = gmcp.status.jingli or 0
gmcp.status.max_jingli = gmcp.status.max_jingli or 1


GMCP_callback = {}	-- GMCP回调表

add_trigger("gmcp.status", "^[> ]*GMCP.Status (.*)", function(p)
	--Printf("[gmcp_status] %s", p[1])
	local sta = dkjson.decode(p[1])
	
	-- 如果包含name选项, 则是敌人数据, 调过.
	if (sta.name ~= nil) and (sta.name ~= player_name) and (sta.name ~= "护寺僧人") then 
		--Printf("------ debug ----- %s", sta.name or "nil")
		return 
	end;
	
	-- for key, value in pairs(sta) do
	-- 	Printf("%10s: %s", key, tostring(value))
	-- end

	gmcp.status.qi = gmcp.status.qi or 0
	gmcp.status.eff_qi = gmcp.status.eff_qi or 1
	gmcp.status.max_qi = gmcp.status.max_qi or 1

	gmcp.status.qi = gmcp.status.qi or 0
	gmcp.status.eff_qi = gmcp.status.eff_qi or 1
	gmcp.status.max_qi = gmcp.status.max_qi or 1
	gmcp.status.max_jing = gmcp.status.max_jing or 1
	gmcp.status.max_jingli = gmcp.status.max_jingli or 1
	gmcp.status.max_neili = gmcp.status.max_neili or 1

	if (gmcp.status.max_qi == 0) then gmcp.status.max_qi = 1 end	
	if (gmcp.status.max_neili == 0) then gmcp.status.max_neili = 1 end	
	if (gmcp.status.max_jingli == 0) then gmcp.status.max_jingli = 1 end	
	if (gmcp.status.max_jing == 0) then gmcp.status.max_jing = 1 end	


	local tbl = {}
	for id, v in pairs(sta) do
		--printf("%s: %s", id, tostring(v))
		gmcp.status[id] = v

		table.insert(tbl, string.format("gmcp.status.%s", id))
		table.insert(tbl, v)
		--exe(string.format("#var gmcp.status.%s %s;", id, v))
	end

	SetVar(unpack(tbl))		-- 一次发送.

	for id, func in pairs(GMCP_callback) do
		if type(func) == "function" then
			func()
		end
	end
	

end)

add_alias("gmcp_recall", function(p)

	if gmcp == nil then  gmcp = {} end
	if gmcp.status == nil then gmcp.status = {}  end


	gmcp.status.qi,
	gmcp.status.eff_qi,
	gmcp.status.max_qi,
	gmcp.status.neili,
	gmcp.status.max_neili,
	gmcp.status.jing,
	gmcp.status.eff_jing,
	gmcp.status.max_jing,
	gmcp.status.jingli,
	gmcp.status.max_jingli,
	gmcp.status.combat_exp,
	gmcp.status.potential,
	gmcp.status.food,
	gmcp.status.water = GetVar(
		"gmcp.status.qi",
		"gmcp.status.eff_qi",
		"gmcp.status.max_qi",
		"gmcp.status.neili",
		"gmcp.status.max_neili",
		"gmcp.status.jing",
		"gmcp.status.eff_jing",
		"gmcp.status.max_jing",
		"gmcp.status.jingli",
		"gmcp.status.max_jingli",
		"gmcp.status.combat_exp",
		"gmcp.status.potential",
		"gmcp.status.food",
		"gmcp.status.water"
	)

	gmcp.status.qi = tonumber(gmcp.status.qi)
	gmcp.status.eff_qi = tonumber(gmcp.status.eff_qi)
	gmcp.status.max_qi = tonumber(gmcp.status.max_qi)
	gmcp.status.neili = tonumber(gmcp.status.neili)
	gmcp.status.max_neili = tonumber(gmcp.status.max_neili)
	gmcp.status.jing = tonumber(gmcp.status.jing)
	gmcp.status.eff_jing = tonumber(gmcp.status.eff_jing)
	gmcp.status.max_jingli = tonumber(gmcp.status.max_jingli)
	gmcp.status.combat_exp = tonumber(gmcp.status.combat_exp)
	gmcp.status.potential = tonumber(gmcp.status.potential)
	gmcp.status.food = tonumber(gmcp.status.food)
	gmcp.status.water = tonumber(gmcp.status.water)


	gmcp.status.qi = gmcp.status.qi or 0
	gmcp.status.eff_qi = gmcp.status.eff_qi or 1
	gmcp.status.max_qi = gmcp.status.max_qi or 1
	gmcp.status.max_jing = gmcp.status.max_jing or 1
	gmcp.status.max_jingli = gmcp.status.max_jingli or 1
	gmcp.status.max_neili = gmcp.status.max_neili or 1

	if (gmcp.status.max_qi == 0) then gmcp.status.max_qi = 1 end	
	if (gmcp.status.max_neili == 0) then gmcp.status.max_neili = 1 end	
	if (gmcp.status.max_jingli == 0) then gmcp.status.max_jingli = 1 end	
	if (gmcp.status.max_jing == 0) then gmcp.status.max_jing = 1 end	

	if (gmcp.status.max_jing == 0) then 
		gmcp.status.max_jing = gmcp.status.max_jing + 1
	end
	if (gmcp.status.max_jingli == 0) then 
		gmcp.status.max_jingli = gmcp.status.max_jingli + 1
	end

	if (gmcp.status.max_qi == 0) then 
		gmcp.status.max_qi = gmcp.status.max_qi + 1
	end
	if (gmcp.status.max_neili == 0) then 
		gmcp.status.max_neili = gmcp.status.max_neili + 1
	end

	Printf("[lua] GMCP 数据读回.")

end)
