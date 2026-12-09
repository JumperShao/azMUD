function address_filter(info)
	info = string.gsub(info, '杭洲', '杭州')  -- 有时会输入错误
	info = string.gsub(info, '峨眉', '峨嵋')  -- 有时会输入错误

	info = string.gsub(info, '往生堂 ', '杀手帮 ')  

	if (string.find(info, "衢州 衢江码头")) then info = "衢州 码头" end
	if (string.find(info, "衢州 余五婆")) then info = "衢州 民居" end

	if (string.find(info, "绍兴府 打铁.*")) then info = "绍兴府 铁匠铺" end


	--无量山◇◇琅嬛福地   琅缳福地
	--if (string.find(info, "无量山 琅.*福地")) then info = "无量山 琅缳福地" end

	if (string.find(info, "扬州 .*宠物.*")) then info = "扬州 扬州宠物店" end
	--if (string.find(info, "洛阳 .*宠物.*")) then info = "洛阳 洛阳宠物店" end
	if (string.find(info, "万兽山庄 .*宠物.*")) then info = "万兽山庄 兽笼前" end

	if (string.find(info, "成都 .*宠物.*竞技")) then info = "成都 宠物竞技场" end	
	if (string.find(info, "成都 .*宠物.*店")) then info = "成都 成都宠物店" end	
	
	if (string.find(info, "建康府南城 .*宠物.*")) then info = "建康府南城 南城宠物店" end

	if (string.find(info, "临安府 韩蕲王府大门")) then info = "临安府 韩王府大门" end
	if (string.find(info, "临安府 韩世忠府邸大门")) then info = "临安府 韩王府大门" end
	if (string.find(info, "临安府 韩世忠府邸门口")) then info = "临安府 韩王府大门" end
	if (string.find(info, "临安府 韩世忠府大门")) then info = "临安府 韩王府大门" end

	if (string.find(info, "临安府 宠物商铺")) then info = "临安府 临安府宠物店" end
	if (string.find(info, "临安府 宠物.*店")) then info = "临安府 临安府宠物店" end
	if (string.find(info, "北京 .*宠物.*")) then info = "北京 北京宠物店" end
	if (string.find(info, "扬州 扬州宠物店")) then info = "扬州 宠物店" end
	--if (string.find(info, "长安 .*宠物")) then info = "长安 长安宠物店" end

	if (string.find(info, "洛阳 .*药店.*")) then info = "洛阳 同仁堂" end

	if (string.find(info, "临安府 青楼")) then info = "临安府 怡红馆" end
	if (string.find(info, "苏州 青楼")) then info = "苏州 天人馆" end
	if (string.find(info, "徐州 青楼")) then info = "徐州 如意坊" end
	if (string.find(info, "河北 青楼")) then info = "河北 雨荷堂" end
	if (string.find(info, "扬州 青楼")) then info = "扬州 丽春院" end
	if (string.find(info, "成都 青楼")) then info = "成都 芳华斋" end
	if (string.find(info, "潮州 青楼")) then info = "潮州 翠红阁" end
	if (string.find(info, "广州府 青楼")) then info = "广州府 尘莺阁" end
	if (string.find(info, "建康府南城 青楼")) then info = "建康府南城 绛云楼" end
	
	if (string.find(info, "扬州 大榕树")) then info = "扬州 中央广场" end
	if (string.find(info, "扬州 衙门里面")) then info = "扬州 内宅" end
	if (string.find(info, "扬州 钱庄的对门")) then info = "扬州 客店" end
	if (string.find(info, "扬州 铁匠铺")) then info = "扬州 打铁铺" end
	if (string.find(info, "扬州 醉仙楼的第三层")) then info = "扬州 喜福堂" end
	if (string.find(info, "扬州 醉仙楼西头")) then info = "扬州 北大街" end
	if (string.find(info, "扬州 衣铺")) then info = "扬州 衣服铺" end
	if (string.find(info, "扬州 平一指坐堂处")) then info = "扬州 药铺" end
	if (string.find(info, "扬州 武庙对门的酒楼")) then info = "扬州 醉仙楼" end
	if (string.find(info, "扬州 西巷")) then info = "扬州 大武城巷口" end

	if (string.find(info, "洛阳 金刀府大门")) then info = "洛阳 王家大门" end

	if (string.find(info, "洛阳 王金刀家府门")) then info = "洛阳 王家大门" end
	if (string.find(info, "洛阳 万安塔任务进口")) then info = "洛阳 万安塔" end
	if (string.find(info, "洛阳 洛阳城中心")) then info = "洛阳 洛阳中心广场" end	
	if (string.find(info, "王元霸府邸门口")) then info = "洛阳 王家大门" end
	if (string.find(info, "金刀王府大门")) then info = "洛阳 王家大门" end
	if (string.find(info, "洛阳 萧峰")) then info = "洛阳 望星楼二层" end
	if (string.find(info, "爬塔任务")) then info = "洛阳 万安塔" end
	if (string.find(info, "洛阳.*赌")) then info = "洛阳 长乐坊" end
	if (string.find(info, "鹤笔翁守卫之处")) then info = "洛阳 万安塔" end
	if (string.find(info, "洛阳 .*宠物商.*")) then info = "洛阳 洛阳宠物店" end
	if (string.find(info, "洛阳 .*宠物竞技.*")) then info = "洛阳 宠物竞技场" end
	if (string.find(info, "洛阳 壶记茶楼对门")) then info = "洛阳 同仁堂" end

	if (string.find(info, "扬州 .*洪七公")) then info = "扬州 林间小屋" end

	if (string.find(info, "武庙对门的食肆")) then info = "扬州 醉仙楼" end
	if (string.find(info, "峨嵋后山 掌门所在")) then info = "峨嵋后山 静修庵" end
	if (string.find(info, "峨嵋后山 灭绝师太")) then info = "峨嵋后山 静修庵" end
	if (string.find(info, "峨嵋后山.*精修")) then info = "峨嵋后山 静修庵" end

	if (string.find(info, "潮州 邢捕头常在的地方")) then info = "潮州 中央广场" end

	if (string.find(info, "华山派 岳掌门的书房")) then info = "华山派 书房" end

	if (string.find(info, "成都 总督驻地")) then info = "成都 四川总督府" end
	if (string.find(info, "成都 余玠驻地")) then info = "成都 四川总督府" end
	if (string.find(info, "成都 总督行辕")) then info = "成都 四川总督府" end
	if (string.find(info, "成都 余玠行辕")) then info = "成都 四川总督府" end
	if (string.find(info, "成都 宠物商铺")) then info = "成都 成都宠物店" end
	if (string.find(info, "成都 涪城")) then info = "成都 绵州" end
	if (string.find(info, "成都 绵阳")) then info = "成都 绵州" end

	if (string.find(info, "泰安 中心")) then info = "泰安 钟鼓楼" end

	if (string.find(info, "武当山 张三丰")) then info = "武当山 小屋" end
	if (string.find(info, "武当山 邋遢真人")) then info = "武当山 小屋" end
	if (string.find(info, "武当山 .*三清")) then info = "武当山 三清殿" end

	if (string.find(info, "绍兴府 游龙帮")) then info = "绍兴府 游龙帮" end
	if (string.find(info, "绍兴府 双龙洞内")) then info = "绍兴府 洞内" end
	if (string.find(info, "绍兴府 .*火腿")) then info = "绍兴府 火腿店" end
	if (string.find(info, "绍兴府 府衙大堂")) then info = "绍兴府 大堂" end
	if (string.find(info, "绍兴府 府衙$")) then info = "绍兴府 大堂" end

	if (string.find(info, "上饶 .*墓")) then info = "上饶 阎立本墓" end

	if (string.find(info, "上饶 广场")) then info = "上饶 中央广场" end
	if (string.find(info, "上饶 城中心")) then info = "上饶 中央广场" end
	if (string.find(info, "上饶 中心")) then info = "上饶 中央广场" end
	if (string.find(info, "上饶 酒铺")) then info = "上饶 酒馆" end
	if (string.find(info, "上饶 镖局")) then info = "上饶 龙虎镖局" end
	if (string.find(info, "上饶 县衙$")) then info = "上饶 大堂" end
	if (string.find(info, "上饶 县衙大堂")) then info = "上饶 大堂" end

	if (string.find(info, "衢州 大米")) then info = "衢州 米铺" end
	if (string.find(info, "衢州 小酒铺")) then info = "衢州 酒铺" end
	if (string.find(info, "衢州 府衙大堂")) then info = "衢州 大堂" end
	if (string.find(info, "衢州 府衙正厅")) then info = "衢州 大堂" end
	if (string.find(info, "衢州 北门$")) then info = "衢州 永清门" end

	if (string.find(info, "潮州 .*邢捕头")) then info = "潮州 中央广场" end

	if (string.find(info, "张家口 云泉")) then info = "张家口 云泉寺" end
	if (string.find(info, "张家口 酒馆")) then info = "张家口 酒家" end

	if (string.find(info, "青城山 丈人观")) then info = "青城山 建福宫" end
	if (string.find(info, "青城山 会庆建福宫")) then info = "青城山 建福宫" end

	if (string.find(info, "伏牛山 兴风禅寺")) then info = "伏牛山 兴风寺" end
	if (string.find(info, "伏牛山 伏牛派大厅")) then info = "伏牛山 大厅" end
	if (string.find(info, "伏牛山 伏牛派大门")) then info = "伏牛山 大门" end

	if (string.find(info, "庐陵 官府所在")) then info = "庐陵 大厅" end
	if (string.find(info, "渝州 官府所在")) then info = "渝州 正厅" end
	if (string.find(info, "汉口镇 官府所在")) then info = "汉口镇 县衙" end
	if (string.find(info, "荆州 官府所在")) then info = "荆州 正厅" end
	if (string.find(info, "濠州府 官府所在")) then info = "濠州府 总督府" end
	if (string.find(info, "镇江 官府所在")) then info = "镇江 府衙" end
	if (string.find(info, "建康府南城 官府所在")) then info = "建康府南城 建康府" end
	if (string.find(info, "衡州 官府所在")) then info = "衡州 府衙" end
	if (string.find(info, "绍兴府 官府所在")) then info = "绍兴府 绍兴府衙" end
	if (string.find(info, "岳阳 官府所在")) then info = "岳阳 岳阳府衙" end
	if (string.find(info, "广州府 官府所在")) then info = "广州府 广州州治衙门" end
	if (string.find(info, "商州 官府所在")) then info = "商州 大堂" end
	if (string.find(info, "苏州 官府所在")) then info = "苏州 苏州府衙" end

	if (string.find(info, "临安府 府级官员办公处")) then info = "临安府 临安府大堂" end
	
	if (string.find(info, "华山派 .*岳不群")) then info = "华山派 书房" end

	if (string.find(info, "伏牛山 伏牛派正厅")) then info = "伏牛山 大厅" end

	-- 这里, 再用room_alias_table, 进行别名转换
	if room_alias_list[info] then
		info = room_alias_list[info]
	end

	return info;
end
