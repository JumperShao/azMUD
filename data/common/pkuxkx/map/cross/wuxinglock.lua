wxlock_candidates = {}
wxlock_next_guess = {}

-- 反馈：·★·
add_alias("cross_wxlock", function(p)

    local out_dir = p[1]

    add_trigger("cross.wxlock.finish", "你拨动五行机关，石门缓缓向内移开，露出通往秘宫的通道。", function(p)
        print(string.format("🎉 成功通关！\n"))
        del_trigger("cross.wxlock")
        wxlock_candidates = {}
        exe(out_dir)
    end)

    add_trigger("cross.wxlock.feedback", "反馈：(.*)", function(p)

        local function number_str_to_element(number_str)
            local next_guest_str = number_str
            next_guest_str = string.gsub(next_guest_str, "1", "金")
            next_guest_str = string.gsub(next_guest_str, "2", "木")
            next_guest_str = string.gsub(next_guest_str, "3", "水")
            next_guest_str = string.gsub(next_guest_str, "4", "火")
            next_guest_str = string.gsub(next_guest_str, "5", "土")
            return next_guest_str
        end

        -- 根据【真实答案】和【猜测组合】，生成反馈字符串 (例如 "010")
        local function get_feedback(secret, guess)
            local fb = {}
            for i = 1, 3 do
                if guess[i] == secret[i] then
                    fb[i] = "1"
                else
                    fb[i] = "0"
                end
            end
            return table.concat(fb)
        end

        -- ==========================================
        -- 3. 核心策略：筛选剩余的可能性
        -- ==========================================
        -- 检查某一个备选答案是否符合当前猜测和反馈。如果不符合，说明它不可能是谜底。
        local function is_possible(candidate, guess, feedback)
            return get_feedback(candidate, guess) == feedback
        end

        -- 根据上一次的猜测和反馈，过滤掉不可能的答案
        local function filter_wxlock_candidates(wxlock_candidates, guess, feedback)
            local remaining = {}
            for _, candidate in ipairs(wxlock_candidates) do
                if is_possible(candidate, guess, feedback) then
                    table.insert(remaining, candidate)
                end
            end
            return remaining
        end

        local feedback_raw = p[1]

        feedback = string.gsub(feedback_raw, "· ", "0") -- 内容被修改过了，反馈里可能是 "· " 而不是 "·"
        feedback = string.gsub(feedback, "·", "0")
        feedback = string.gsub(feedback, "★", "1")

        printf("收到反馈: %s %s", feedback_raw, feedback)

        -- 2. 检查是否通关
        if feedback == "111" then
            print(string.format("🎉 成功通关！\n"))
            del_trigger("cross.wxlock")
            exe(out_dir)
        end

        -- 3. 排除不可能的答案，缩小包围圈
        wxlock_candidates = filter_wxlock_candidates(wxlock_candidates, wxlock_next_guess, feedback)
        print(string.format("   [系统提示] 剩余可能答案还有 %d 个", #wxlock_candidates))
        
        -- 4. 策略：从剩下的可能答案中，直接挑第一个作为下一次的猜测
        --（因为规则会精确反馈位置，直接从可能池里盲选就足以在6次内收敛）
        wxlock_next_guess = wxlock_candidates[1]
        next_guest_str = table.concat(wxlock_next_guess)

        exe(number_str_to_element(next_guest_str))

    end)

    -- 生成所有组合
    wxlock_candidates = {}
    for i = 1, 5 do
        for j = 1, 5 do
            for k = 1, 5 do
                table.insert(wxlock_candidates, {i, j, k})
            end
        end
    end
    -- 固定的第一步盲猜：1 2 3 （能最大化分散数字，获取最多信息）
    wxlock_next_guess = {1, 2, 3}

    exe(string.format("unlock %s;金木水", out_dir))

end)