require("pkuxkx.gmcp.gmcp_status") 
require("pkuxkx.map.map_main") 

-- 和PKUXKX相关的一些通用功能

function check_busy(action)
    add_trigger("check_busy.finish", "^[> ]*你不忙", function()
        del_trigger("check_busy")
        action()
    end)
    add_trigger("check_busy.wait", "^[> ]*你正忙", function()
        add_timer("check_busy", 1, function()
            exe("checkbusy")
        end )
    end)
    exe("checkbusy")
end

-- 一个通用wait
function wa(delay,action)
	add_timer('wait',delay,action)
end


----------------------------- 各种小工具 -----------------------------
add_alias('jpt',function(p)
    if (p[-1]==nil) then
        print('请输入参数字符串.')
        return
    end

    local i, strHZ1, code
--[[
    printf("字符串: %s , len: %d", p[-1], string.len(p[-1]))
    if (p[2] == nil) then    
        printf("p2 is nil")
    else
        printf("p2 is %s, len:%d", p[2], string.len(p[2]))
    end
]]

    local str = 'Byte:'
    local str2 =' Raw:'
    i = 1
    repeat
       local strHZ1 = string.sub(p[-1], i, i+3)
       local code = string.byte(strHZ1)
        -- 判断当前字符是几个字节（UTF-8 编码）
        if code >= 0xF0 then
            str = string.format("%s %02X%02X%02X%02X", str, string.byte(strHZ1), string.byte(string.sub(strHZ1, 2,2)), string.byte(string.sub(strHZ1, 3,3)), string.byte(string.sub(strHZ1, 4,4)))
            str2 = string.format("%s %s      ", str2, string.sub(strHZ1, 1, 4))
            i = i + 4
        elseif code >= 0xE0 then
            str = string.format("%s %02X%02X%02X", str, string.byte(strHZ1), string.byte(string.sub(strHZ1, 2,2)), string.byte(string.sub(strHZ1, 3,3)))
            str2 = string.format("%s %s    ", str2, string.sub(strHZ1, 1, 3))
            i = i + 3
        elseif code >= 0xC0 then
            str = string.format("%s %02X%02X", str, string.byte(strHZ1), string.byte(string.sub(strHZ1, 2,2)))
            str2 = string.format("%s %s  ", str2, string.sub(strHZ1, 1, 2))
            i = i + 2
        else
            str = string.format("%s %02X", str, string.byte(strHZ1))
            str2 = string.format("%s %s ", str2, string.sub(strHZ1,1,1))
            i = i + 1    
        end

    until i > string.len(p[-1])
    printf(str2)
    printf(str)
    printf("Total %d char, len: %d", i - 1, #p[-1])

    local byte_table = {}

    for i = 1, #p[-1] do
        byte_table[i] = string.byte(p[-1], i)
        --printf("ttt:%d, %d", i, string.byte(p[-1], i))
    end
    str = string.char(unpack(byte_table))
    printf("repack: %s", str)

end)

