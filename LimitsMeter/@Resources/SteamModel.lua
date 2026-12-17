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

-- The services report whole percents, so two polls in a row are usually equal even during hard work.
-- The pace is therefore measured over the last 15 minutes.
local span, shortest, fresh = 900, 180, 180

local function measure(p, window, value, now, reset)
    p.samples = p.samples or {}
    local list = p.samples[window]
    if reset or not list then list = {}; p.samples[window] = list end
    list[#list+1] = {at=now, value=value}
    while #list > 2 and list[2].at <= now-span do table.remove(list,1) end
    return math.max(0, list[1].value-value)*60/math.max(shortest, now-list[1].at)
end

-- ages: seconds since each program last wrote to its session files, nil when unknown.
-- Returns true when some program has just started working.
function M.activity(model, ages, now)
    local started = false
    for _,id in ipairs(providers) do
        local p = model.providers[id]
        local working = ages[id] ~= nil and ages[id] <= fresh
        if working and not M.working(p,now) then started = true end
        p.activeUntil = working and now+fresh-ages[id] or nil
    end
    if started then model.quiet,model.tier = 0,1 end
    return started
end

function M.working(p, now)
    return p.activeUntil ~= nil and now <= p.activeUntil
end

-- Percent per minute, or nil when nothing is being spent now.
function M.pace(p, now)
    if p.blocked or not (M.working(p,now) or p.droppedAt and now-p.droppedAt <= fresh) then return nil end
    return p.pace or 0
end

function M.accept(model, results, now)
    local alerts, activity = {}, false
    for _,id in ipairs(providers) do
        local p, row = model.providers[id], results and results[id] or {}
        local before = p.previous
        if before and before.observed and row.observed and before.observed > row.observed then
            row = {} -- do not roll back to an older cached response
        end
        local pace = {}
        p.refillFrom = nil
        p.row = row
        for _,window in ipairs(windows) do
            local value = row[window]
            if value then
                local reset = before and before[window] and changedWindow(before,row,window,now)
                pace[window] = measure(p,window,value,now,reset)
                if before and before[window] then
                    if not reset then
                        if value < before[window] then activity = true; p.droppedAt = now end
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
        p.pace = pace.short or pace.weekly or 0
        if M.working(p,now) then activity = true end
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
M.wheelX, M.wheelY, M.frameSeconds = 245, 128, .05
M.crank, M.conrod, M.pistonRod = 12, 55, 38

-- Turning at all means "working now"; the speed shows the pace. An even use of the 5h quota (0.33% per minute)
-- is about 27 rpm. At 20 fps even the fastest turn moves by less than 20 degrees per frame, so the spokes
-- never seem to turn backwards.
function M.rpm(pace)
    if not pace then return 0 end
    return 12+53*(1-math.exp(-pace))
end

function M.linkage(angle)
    local pinX, pinY = M.wheelX+M.crank*math.cos(angle), M.wheelY+M.crank*math.sin(angle)
    local slide = pinX-math.sqrt(M.conrod^2-(pinY-M.wheelY)^2)
    return pinX,pinY,slide,slide-M.pistonRod
end

return M
