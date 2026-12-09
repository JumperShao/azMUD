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

