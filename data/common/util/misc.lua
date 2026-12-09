-- 裁剪前后空格
function trim(s)
    return s:match("^%s*(.-)%s*$")
end

function os_time()
    return os.clock() * 1000
end


function tbl_unique(tbl)
    local seen = {}
    local res = {}
	local mark = false -- 如果返回真, 就是有重复
    for _, v in ipairs(tbl) do
        if not seen[v] then
            seen[v] = true
            table.insert(res, v)
		else
			mark = true
        end
    end
    return res, mark
end

function merge_array(t1, t2)
    local res = {}
    for _, v in ipairs(t1) do
        table.insert(res, v)
    end
    for _, v in ipairs(t2) do
        table.insert(res, v)
    end
    return res
end

function str2hex(str)
    output = ""
    for i = 1, #str do
        local byte = string.byte(str, i)
        output = string.format("%s0x%02X ", output, byte)
    end
    return output
end

function tableToString(studentNum)
    local str =  "{ "
    str = str.."\n"
    for k, v in pairs(studentNum) do
       if type(v) ~= "table" then
           str = str.."[\""..k.."\"]"
           str = str.." = "
           str = str..v
           str = str.."," 
           str = str.."\n" 
       else 
           str = str.."[\""..k.."\"]"
           str = str.." = "
           str = str..tableToString(v)
           str = str.."," 
           str = str.."\n"
       end
    end
    str = string.sub(str, 1, -3)
    str = str.."\n"
    str = str .." }"
    return str
   -- print("tableToString===", str)
end


function trans(number) --转换中文数字为阿拉伯数字，非法输入默认0
	if type(number)=="number" then
		return number
	end
	if type(number)~="string" then
		return 0
	else
		local CH_NUM =
		{
			--["零"] = 0,
			["一"] = 1,
			["二"] = 2,
			["三"] = 3,
			["四"] = 4,
			["五"] = 5,
			["六"] = 6,
			["七"] = 7,
			["八"] = 8,
			["九"] = 9,
			["壹"] = 1,
			["贰"] = 2,
			["叁"] = 3,
			["肆"] = 4,
			["伍"] = 5,
			["陆"] = 6,
			["柒"] = 7,
			["捌"] = 8,
			["玖"] = 9,
		}
		local function Fun_CHNum(str)    --中文转数字
			if (#str) == 0 then
				return 0
			end
			result=0
			wan=1
			unit=1
			for i=utf8_len(str) -1 ,0,-1 do
				char=utf8_sub(str,i+1,i+1)
				--printf("char: %s", char)
				if ((char=="十") or (char=="拾"))  then
					unit=10*wan
					--printf("cp3, i=%d", i)
					if (i==0) then
						result=result+unit
						--printf("cp1")
					elseif CH_NUM[utf8_sub(str,i-1,i-1)]==nil then
						--result=result+unit
						--printf("cp2, result= %d", result)
					end
				elseif (char=="百") or (char=="佰") then
					unit=100*wan
				elseif (char=="千") or (char=="仟") then
					unit=1000*wan
				elseif (char=="万") then
					unit=10000*wan
					wan=10000
				else
					if CH_NUM[char]~=nil then
						result=result+CH_NUM[char]*unit
					end
				end
			end
			return result
		end
		local yi_before,yi_after = string.match(number,"(.*)亿(.*)")
		if yi_before then -- 有亿
			local r = Fun_CHNum(yi_before)*100000000+Fun_CHNum(yi_after)
			return r
		else
			return Fun_CHNum(number)
		end
	end
end


-- 界面显示用，将数值格式化为固定5字符宽度的字符串
-- 输入: 数值
-- 输出: 5字符宽度的字符串，格式如下：
-- 1-99999：右对齐5位数字，如" 1234"
-- 10万-100万：保留1位小数w，如"12.3w"
-- 100万-1000万：整数万+千位，如"123w4"
-- 1000万以上：整数万，如"1234w"

function fullstr5(n)
    n = tonumber(n) or 0
    if n < 0 then return "-" .. fullstr5(-n) end
    if n <= 99999 then
        return string.format("%5d", n)
    end
    
    local w = math.floor(n / 10000)
    if w < 10 then
        -- 1-10万，显示小数点
        return string.format("%3.1fw", n / 10000)
    elseif w < 100 then
        -- 10-100万，显示小数点
        return string.format("%4.1fw", n / 10000):sub(1, 5)
    elseif w < 1000 then
        -- 100-1000万，显示千位
        local k = math.floor((n % 10000) / 1000)
        return string.format("%dw%d", w, k)
    else
        -- 1000万以上
        return string.format("%dw", w):sub(1, 5)
    end
end

function val2str(arg) 
	local str = ''

	local val = tonumber(arg)
	if val ~= nil then 
		repeat 
			if (str ~= '') then str = ','.. str end
			local d = val % 1000;
			if (val >= 1000) then 
				str = string.format('%03d%s', d, str)
			else 
				str = string.format('%d%s', d, str)
			end
			val = val / 1000
		until (val < 1)
	end
	return str
end

function count2minsec(count)
    return string.format("%02d:%02d", count / 60, count % 60)
end

fullstr = fullstr_utf8

function sizestr2number(sizeStr)
    -- 获取数值部分和单位部分
    local value, unit = sizeStr:match("([%d%.]+)([KM]?)")
    -- 将数值部分转换为数字
    value = tonumber(value)

    -- 根据单位转换数值
    if unit == "K" then
        value = value * 1000
    elseif unit == "M" then
        value = value * 1000000
    end

    -- 返回整数部分
    return math.floor(value)
end

function random_item(list,sep)
	local t={}
	list = list or ""
	sep = sep or "|"
	if list == "" or not string.find(list,sep) then
		return list
	end
	
	for k,_ in string.gmatch(list..sep,'(.-)'..sep) do
		if k ~= "" then
			table.insert(t,k)
		end
	end
	
	local n = #t
	if n==0 then return list end
	local n = math.random(#t)
	local s	= t[n] or ""
	t = nil
	
	return s 

end


function clear_ansi(str)
    -- %c 代表控制字符 (Control characters)
    -- %[ 代表转义后的左中括号
    -- [^m]* 代表匹配所有不是 m 的字符
    -- m 代表匹配结束标志
    return string.gsub(str, "[\27\155][[(%d+;?)]*m", "")
end
