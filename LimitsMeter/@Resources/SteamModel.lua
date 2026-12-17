local M = {}
local schedule = {60, 120, 300, 600}
local providers = {'codex', 'claude'}
local windows = {'weekly', 'short'}

function M.new()
    return {tier=1, quiet=0, providers={codex={low={}}, claude={low={}}}}
end

local function number(value)
    local n = tonumber(value)
    if n and n >= 0 and n <= 100 then return n end
end

function M.decode(output)
    local text = (output or ''):gsub('\r', '')
    if text:sub(1,3) ~= 'OK\n' then return nil, text:match('^ERROR\n([^\n]+)') end
    local result = {}
    for row in text:gmatch('[^\n]+') do
        local id,w,wr,s,sr,observed,state = row:match('^(%a+)\t([^\t]+)\t([^\t]+)\t([^\t]+)\t([^\t]+)\t([^\t]+)\t?(%a*)$')
        if (id == 'codex' or id == 'claude') and not result[id] then
            result[id] = {weekly=number(w), short=number(s), weeklyReset=tonumber(wr), shortReset=tonumber(sr), observed=tonumber(observed), state=state}
        end
    end
    if not result.codex or not result.claude then return nil end
    return result
end

-- The services report the same reset a little differently each time; a real one moves by hours.
local jitter = 600

local function changedWindow(before, after, key, now)
    local one, two = before[key..'Reset'], after[key..'Reset']
    if one and two and two > one+jitter then return true end
    if one and (after.observed or now) >= one then return true end
    return before[key] and after[key] and after[key] > before[key]
end

function M.accept(model, results, now)
    local alerts, activity = {}, false
    for _,id in ipairs(providers) do
        local p, row = model.providers[id], results and results[id] or {}
        local before = p.previous
        if before and before.observed and row.observed and before.observed > row.observed then
            row = {} -- do not roll back to an older cached response
        end
        local elapsed = before and math.max(1, now - before.received) or 60
        if before and before.observed and row.observed and row.observed > before.observed then
            elapsed = row.observed - before.observed
        end
        local pace = {}
        p.refillFrom = nil
        p.row = row
        for _,window in ipairs(windows) do
            local value = row[window]
            if value then
                if before and before[window] then
                    local reset = changedWindow(before,row,window,now)
                    if not reset then
                        local delta = math.max(0, before[window]-value)
                        if delta > 0 then activity = true end
                        pace[window] = delta*60/elapsed
                    elseif window == 'short' and value > before.short then p.refillFrom = before.short end
                end
                if value <= 10 and (not p.low[window] or (p.lowReset and p.lowReset[window] and row[window..'Reset'] and row[window..'Reset'] > p.lowReset[window]+jitter)) then
                    alerts[#alerts+1] = {id=id, window=window, value=value}
                end
                p.low[window] = value <= 10
                p.lowReset = p.lowReset or {}
                p.lowReset[window] = row[window..'Reset'] or p.lowReset[window]
            end
        end
        row.received = now
        p.previous = row
        p.blocked = row.weekly == 0
        p.target = not p.blocked and (pace.short or pace.weekly or 0)*20 or 0
    end
    if activity then model.quiet,model.tier = 0,1
    else
        model.quiet = model.quiet + 1
        if model.quiet >= 2 then model.quiet,model.tier = 0,math.min(#schedule, model.tier+1) end
    end
    return schedule[model.tier], alerts
end

function M.volume(weekly,short,ratio)
    if weekly == nil then return nil end
    if weekly == 0 then return 0 end
    if short == nil then return nil end
    return math.max(0,weekly-short*ratio)
end

-- Card coordinates. The cylinder axis passes through the wheel centre (wheelY).
M.wheelX, M.wheelY, M.frameSeconds = 245, 128, .033
M.crank, M.conrod, M.pistonRod = 12, 55, 38

function M.visibleRpm(target)
    -- At 30 fps even the fastest visible turn moves by less than 20 degrees per frame.
    return math.min(100, target*.42)
end

function M.linkage(angle)
    local pinX, pinY = M.wheelX+M.crank*math.cos(angle), M.wheelY+M.crank*math.sin(angle)
    local slide = pinX-math.sqrt(M.conrod^2-(pinY-M.wheelY)^2)
    return pinX,pinY,slide,slide-M.pistonRod
end

return M
