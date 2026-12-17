local M, A
local model, demoMode, paused, notifications, ratio
local nextPoll, started, busy, toastBusy, toastQueue, clock, phase, demoStep
local output, paints, cache, footer, updated
local ids = {'codex', 'claude'}
local nextLook, looking
local problems = {missing=' IS NOT INSTALLED', login=': SIGN IN (RIGHT CLICK)', old=': UPDATE THE CLI', error=': NO DATA'}
local captions = {codex='Codex', claude='Claude'}
local steps = {
    {{94,86},{55,12}}, {{92,82},{53,10}}, {{89,70},{52,8}},
    {{89,100},{52,100}}, {{20,70},{20,70}}, {{20,100},{20,100}},
    {{0,42},{0,42}}, {{100,100},{100,100}}
}
local function rgb(s) return (s:gsub(' ','')) end
local function clamp(n) return math.max(0,math.min(1,n)) end
local function palette(value, fallback)
    local r,g,b=rgb(value):match('^(%d+),(%d+),(%d+)$')
    local a={tonumber(r),tonumber(g),tonumber(b)}
    if not a[1] or a[1]>255 or a[2]>255 or a[3]>255 then a=fallback end
    return A.palette(a)
end
local function set(meter,key,value)
    local k=meter..':'..key
    if cache[k]~=value then
        cache[k]=value
        SKIN:Bang('!SetOption',meter,key,value)
        return true
    end
end
local function text(meter,value,tint)
    local a=set(meter,'Text',value)
    local b=tint and set(meter,'FontColor',tint)
    if a or b then SKIN:Bang('!UpdateMeter',meter) end
end
local function resetLabel(value,weekly,now)
    if not value then return '--' end
    if value<=now then return 'DUE' end
    if weekly then return os.date('%a %H:%M',value):upper() end
    local mins=math.ceil((value-now)/60)
    return string.format('%dh %02dm',math.floor(mins/60),mins%60)
end
local function percent(n)
    if not n then return '--' end
    return (string.format('%.1f',n):gsub('%.0$',''))..'%'
end

local function paceLabel(p, now)
    local pace=M.pace(p,now)
    if not pace then return '' end
    return (M.working(p,now) and 'WORKING  ' or '')..(pace>=.05 and string.format('-%.1f%% / MIN',pace) or '')
end

local function draw(id, now)
    local p, P=model.providers[id], paints[id]
    local row=p.row or {}
    p.row=row
    local name=captions[id]
    local v=row.short
    local f=p.fx and clamp((phase-p.fx.at)/1.65) or 1
    if f<1 and not paused then
        local k=clamp((f-.25)/.45); k=k*k*(3-2*k)
        v=p.fx.from+(row.short-p.fx.from)*k
    end
    if f>=1 or paused then p.fx=nil end
    if p.blocked then v=0 end
    local lowColor='255,111,113,255'
    if not p.drawn then A.static(name,P); p.drawn=true end
    A.frame(name,P,p,phase,v,M.volume(row.weekly,v,ratio),f,paused)
    text(name..'Weekly',percent(row.weekly),row.weekly and row.weekly<=10 and lowColor or '255,248,232')
    text(name..'Short',percent(row.short),p.blocked and '171,185,183' or row.short and row.short<=10 and lowColor or '255,248,232')
    text(name..'WeeklyReset',resetLabel(row.weeklyReset,true,now))
    text(name..'ShortReset',p.blocked and 'HOLD' or resetLabel(row.shortReset,false,now))
    local warning=problems[row.state] and name:upper()..problems[row.state] or p.blocked and 'WEEKLY LIMIT REACHED'
        or row.short and row.short<=10 and '5H QUOTA LOW' or row.weekly and row.weekly<=10 and 'WEEKLY QUOTA LOW'
    text(name..'Note',warning or paceLabel(p,now),warning and '255,140,130' or '205,196,172')
end

local function queueToasts(alerts)
    for _,a in ipairs(alerts) do
        local p=model.providers[a.id]
        p.flash=p.flash or {}; p.flash[a.window]=phase
        if notifications and not demoMode then
            toastQueue[#toastQueue+1]=a.id..':'..a.window..':'..string.format('%.6f',a.value)
        end
    end
end

local function accept(rows, now)
    local interval,alerts=M.accept(model,rows,now)
    for _,id in ipairs(ids) do
        local p=model.providers[id]
        if p.blocked or (not p.row.weekly and not p.row.short) then p.rpm=0 end
        p.fx=p.refillFrom and not p.blocked and {at=phase,from=p.refillFrom} or nil
    end
    queueToasts(alerts)
    nextPoll=math.max(now+1,started+interval)
end

function DemoNext()
    if not demoMode then return end
    demoStep=demoStep%#steps+1
    local step=steps[demoStep]
    clock=clock+60
    local w,s=clock-clock%604800+604800,clock-clock%18000+18000
    local rows={codex={weekly=step[1][1],short=step[1][2],weeklyReset=w,shortReset=s},claude={weekly=step[2][1],short=step[2][2],weeklyReset=w,shortReset=s}}
    started=clock
    accept(rows,clock)
end

function RefreshNow()
    if demoMode then DemoNext();return end
    if busy then return end
    busy,started=true,os.time()
    footer='Asking Codex and Claude...'
    SKIN:Bang('!CommandMeasure','SteamPoll','Run')
end

function PollFinished()
    if not busy then return end
    busy=false
    local now=os.time()
    local rows,err=M.decode(output:GetStringValue())
    accept(rows,now)
    updated=rows and os.date('%H:%M:%S',now) or nil
    footer=rows and '' or 'Poll failed - see Rainmeter log'
    if not rows then SKIN:Bang('!Log',err or 'Limits Meter: invalid or empty CLI output','Warning') end
end

-- Cheap look at the session files: starts polling every minute as soon as somebody works.
function ActivityFinished()
    looking=false
    local ages={}
    for id,age in (SKIN:GetMeasure('SteamActivity'):GetStringValue() or ''):gmatch('(%a+)\t(%d+)') do ages[id]=tonumber(age) end
    local now=os.time()
    if M.activity(model,ages,now) and not busy then nextPoll=math.min(nextPoll,math.max(now,started+60)) end
end

function ToastFinished()
    toastBusy=false
end

function TogglePause()
    paused=not paused
    SKIN:Bang('!WriteKeyValue','Variables','Motion',paused and '0' or '1',SKIN:GetVariable('@')..'SteamSettings.inc')
end

function Initialize()
    M=dofile(SKIN:GetVariable('@')..'SteamModel.lua')
    A=dofile(SKIN:GetVariable('@')..'SteamArt.lua').new(M,set)
    model=M.new()
    demoMode=SKIN:GetVariable('DataMode')~='Live'
    paused=SKIN:GetVariable('Motion')=='0'
    notifications=SKIN:GetVariable('Notifications')~='0'
    ratio=clamp(tonumber(SKIN:GetVariable('BoilerRatio')) or .20)
    output=SKIN:GetMeasure('SteamPoll')
    cache,paints,toastQueue={},{},{}
    phase,clock,demoStep,nextPoll,nextLook,looking,started=0,os.time()-60,0,0,0,false,0
    busy,toastBusy,footer=false,false,''
    for _,id in ipairs(ids) do
        local n=captions[id]
        paints[id]=palette(SKIN:GetVariable(n..'Color',''),id=='codex' and {69,188,175} or {215,135,99})
        local p=model.providers[id]
        p.angle,p.wave,p.steam=id=='codex' and 2.4 or .35,id=='codex' and 0 or 2,0
    end
    if demoMode then DemoNext() end
end

function Update()
    local now=os.time()
    local dt=M.frameSeconds
    phase=phase+dt
    if not demoMode and not busy and now>=nextPoll then RefreshNow() end
    if not demoMode and not looking and now>=nextLook then
        looking,nextLook=true,now+30
        SKIN:Bang('!CommandMeasure','SteamActivity','Run')
    end
    if not toastBusy and #toastQueue>0 then
        toastBusy=true
        SKIN:Bang('!SetVariable','SteamAlertBatch',table.concat(toastQueue,','))
        toastQueue={}
        SKIN:Bang('!CommandMeasure','SteamToast','Run')
    end
    for _,id in ipairs(ids) do
        local p=model.providers[id]
        local target=p.row and (p.row.weekly or p.row.short) and M.rpm(M.pace(p,demoMode and clock or now)) or 0
        p.rpm=(p.rpm or 0)+(target-(p.rpm or 0))*(1-math.exp(-5*dt))
        if math.abs(p.rpm-target)<.035 then p.rpm=target end
        if not paused then
            -- Showing a frame is the expensive part, so a machine at rest is perfectly still and costs nothing.
            if p.rpm>0 or p.fx then p.wave=p.wave+dt*(1.6+math.min(p.rpm,60)*.09) end
            p.angle=(p.angle+p.rpm*dt*math.pi/30)%(2*math.pi)
            p.steam=(p.steam+math.min(p.rpm,60)*dt/90)%1
        end
        draw(id,demoMode and clock or now)
    end
    local label=demoMode and ('DEMO  '..demoStep..'/'..#steps..'  /  click for next sample') or (footer~='' and footer or string.format('Updated %s  /  next in %ds',updated or '--',math.max(0,nextPoll-now)))
    text('SteamFooter',label..(paused and '  /  PAUSED' or ''))
    return 0
end
