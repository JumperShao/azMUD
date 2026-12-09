local pkuxkx_area_str_huguang = "江夏 富池口 武当派 武当山 襄阳 汉口镇 荆州 岳阳 桃源 江州 长沙府 南昌 袁州 衡山 衡州 龙虎山 广州府 梅岭古道 庐陵 佛山镇"
local pkuxkx_area_str_jiangnan = "舟山岛 建康府诸军统制府 西湖 归云庄 姑苏慕容 岳王墓 杭州提督府 建康府南城 建康府北城 镇江 无锡 义兴县 铜官山 苏州 湖州 嘉兴 临安府 绍兴府 衢州 上饶" 
local pkuxkx_area_str_zhemin = "桃花岛 明州 台州 处州府 雁荡山 龙泉镇 温州府 建宁府 闽中 泉州 潮州"

local pkuxkx_area_str_xinan = "广元 梧州 潞城 剑门关 大轮寺 逻娑城 青城山 成都 峨嵋山 峨嵋派 泸州 大树堡 玉龙雪山 渝州 点苍山 大理城 平西王府 昆明 无量山"

local pkuxkx_area_str_zhongyuan = "开封 济南 庐州 大别山 登州 威海卫 麒麟村 洛阳 郑州 泰山 青州 中原 泰安 曲阜 徐州 绝情谷 濠州府 丐帮 扬州 少林寺 信阳 杀手帮"
local pkuxkx_area_str_guanlong = "灵州 兰州 回族小镇 古墓 全真教 秦州 长安 华山派 汉中"

local pkuxkx_area_str_xiyu = "白驼山 明教 凉州城 万兽山庄 湟中 塔尔寺 星宿海 敦煌 灵鹫宫 西域 凌霄城"

local pkuxkx_area_str_huabei = "汝阳王府 万安寺 蒙古 关外 张家口 紫禁城 康亲王府 天坛 大同 恒山 北京 代州 黑木崖 晋阳 河北 神龙岛 铜雀台"

function area2region(area)
    if string.find(pkuxkx_area_str_huguang, area) then 
        return "湖广"
    elseif string.find(pkuxkx_area_str_jiangnan, area) then
        return "江南"
    elseif string.find(pkuxkx_area_str_zhemin, area) then
        return "浙闽"
    elseif string.find(pkuxkx_area_str_xinan, area) then
        return "西南"
    elseif string.find(pkuxkx_area_str_zhongyuan, area) then
        return "中原"
    elseif string.find(pkuxkx_area_str_guanlong, area) then
        return "关陇"
    elseif string.find(pkuxkx_area_str_xiyu, area) then
        return "西域"
    elseif string.find(pkuxkx_area_str_huabei, area) then
        return "华北"
    else
        return "江南"
    end
end

function area2job(area)
    if string.find(pkuxkx_area_str_huguang, area) then 
        return "江南"
    elseif string.find(pkuxkx_area_str_jiangnan, area) then
        return "江南"
    elseif string.find(pkuxkx_area_str_zhemin, area) then
        return "江南"
    elseif string.find(pkuxkx_area_str_xinan, area) then
        return "西南"
    elseif string.find(pkuxkx_area_str_zhongyuan, area) then
        return "中原"
    elseif string.find(pkuxkx_area_str_guanlong, area) then
        return "中原"
    elseif string.find(pkuxkx_area_str_xiyu, area) then
        return "中原"
    elseif string.find(pkuxkx_area_str_huabei, area) then
        return "华北"
    else
        return "江南"
    end
end
