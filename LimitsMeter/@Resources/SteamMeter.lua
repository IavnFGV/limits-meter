local M
local model, demoMode, paused, notifications, ratio
local nextPoll, started, busy, toastBusy, toastQueue, clock, phase, demoStep
local output, paints, cache, footer, updated
local ids = {'codex', 'claude'}
local captions = {codex='Codex', claude='Claude'}
local steps = {
    {{94,86},{55,12}}, {{92,82},{53,10}}, {{89,70},{52,8}},
    {{89,100},{52,100}}, {{20,70},{20,70}}, {{20,100},{20,100}},
    {{0,42},{0,42}}, {{100,100},{100,100}}
}
local function rgb(s) return (s:gsub(' ','')) end
local function color(r,g,b,a) return string.format('%d,%d,%d,%d', r,g,b,a or 255) end
local function clamp(n) return math.max(0,math.min(1,n)) end
local function mix(a,b,t)
    return color(math.floor(a[1]*(1-t)+b[1]*t+.5),math.floor(a[2]*(1-t)+b[2]*t+.5),math.floor(a[3]*(1-t)+b[3]*t+.5))
end
local function palette(value, fallback)
    local r,g,b=rgb(value):match('^(%d+),(%d+),(%d+)$')
    local a={tonumber(r),tonumber(g),tonumber(b)}
    if not a[1] or a[1]>255 or a[2]>255 or a[3]>255 then a=fallback end
    return {bg=mix(a,{6,19,26},.91), edge=mix(a,{34,51,58},.57), metal=mix(a,{132,149,145},.64), shell=mix(a,{38,50,58},.65), glass=mix(a,{7,25,31},.85), water=mix(a,{0,56,62},.34), foam=mix(a,{209,255,241},.3)}
end
local function set(meter,key,value)
    local k=meter..':'..key
    if cache[k]~=value then
        cache[k]=value
        SKIN:Bang('!SetOption',meter,key,value)
        return true
    end
end
local function rect(x,y,w,h,r,c) return string.format('Rectangle %.2f,%.2f,%.2f,%.2f,%.2f | Fill Color %s | StrokeWidth 0',x,y,w,h,r,c) end
local function ellipse(x,y,rx,ry,c) return string.format('Ellipse %.2f,%.2f,%.2f,%.2f | Fill Color %s | StrokeWidth 0',x,y,rx,ry,c) end
local function line(x,y,x2,y2,w,c)
    return string.format('Line %.2f,%.2f,%.2f,%.2f | StrokeWidth %.2f | Stroke Color %s | StrokeStartCap Round | StrokeEndCap Round',x,y,x2,y2,w,c)
end
local clear='0,0,0,0'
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

local function draw(id, now)
    local p, P=model.providers[id], paints[id]
    local row=p.row or {}
    local name=captions[id]
    local meter=name..'Art'
    local changed, index=false,0
    local function shape(s, fixed)
        index=index+1
        -- Move the machinery into the cropped card; the cloud and its pipe stay in the top row.
        if not fixed and not s:match('^Combine ') then s=s..' | Offset -70,14' end
        if set(meter,index==1 and 'Shape' or 'Shape'..index,s) then changed=true end
        return index==1 and 'Shape' or 'Shape'..index
    end
    local function option(key,value)
        if set(meter,key,value) then changed=true end
    end
    local function water(glass, left, top, width, height, value)
        local fraction=(value or 0)/100
        local fill=shape(string.format('Rectangle %.2f,%.2f,%.2f,%.2f | Fill %s | StrokeWidth 0',left,top+height*(1-fraction),width,math.max(.02,height*fraction),fraction>0 and 'LinearGradient WaterDepth' or 'Color '..clear))
        shape('Combine '..fill..' | Intersect '..shape(glass))
    end
    local v=row.short
    local f=p.fx and clamp((phase-p.fx.at)/1.65) or 1
    if f<1 and not paused then
        local k=clamp((f-.25)/.45); k=k*k*(3-2*k)
        v=p.fx.from+(row.short-p.fx.from)*k
    end
    if f>=1 or paused then p.fx=nil end
    if p.blocked then v=0 end
    local tank=M.volume(row.weekly,v,ratio)
    local lowColor='255,111,113,255'
    local function glow(which,x,y,rx,ry)
        local low=row[which] and row[which]<=10
        local elapsed=p.flash and p.flash[which] and phase-p.flash[which] or 2
        local strength=low and (23+37*math.max(0,1-elapsed/1.1)) or 0
        shape(ellipse(x,y,rx,ry,color(235,26,41,math.floor(strength))))
    end
    local function pipeClock(x,y,labelWidth,fixed)
        shape(ellipse(x,y,7,7,P.metal),fixed);shape(ellipse(x,y,5.7,5.7,P.glass),fixed)
        shape(line(x,y,x,y-3.5,1,'255,210,134'),fixed);shape(line(x,y,x+3,y+1.5,1,'255,210,134'),fixed)
        shape(rect(x+11,y-7,labelWidth,14,4,P.edge),fixed);shape(rect(x+12,y-6,labelWidth-2,12,3,P.glass),fixed)
    end
    shape(rect(1,1,288,186,10,P.edge),true); shape(rect(2,2,286,184,9,P.bg),true)
    shape(line(78,154,350,154,.6,color(138,162,165,36)))
    shape(ellipse(136,153,51,7,color(0,0,0,35)));shape(ellipse(136,153,45,3.5,color(0,0,0,66)))
    shape(ellipse(167,155,56,7,color(0,0,0,35)));shape(ellipse(167,154,49,3.5,color(0,0,0,76)))
    shape(ellipse(283,156,66,6,color(0,0,0,38)));shape(ellipse(283,155,61,3,color(0,0,0,74)))
    option('TankShell','143,10 | LineTo 165,10 | CurveTo 217,67,194,10,217,35 | CurveTo 165,124,217,99,194,124 | LineTo 143,124 | ClosePath 1')
    option('MetalDepth','90 | '..P.shell..' ; 0.06 | '..P.edge..' ; 0.85')
    option('RimLight','90 | '..P.metal..' ; 0.05 | '..P.edge..' ; 1')
    option('WaterDepth','90 | '..P.foam..' ; 0 | '..P.water..' ; 0.055 | '..P.shell..' ; 1.65')
    option('TankFootLeft','102,104 | LineTo 117,113 | LineTo 109,150 | LineTo 88,150 | LineTo 88,146 | ClosePath 1')
    option('TankFootRight','179,109 | LineTo 193,106 | LineTo 205,146 | LineTo 205,150 | LineTo 184,150 | ClosePath 1')
    shape('Path TankFootRight | Fill LinearGradient MetalDepth | StrokeWidth 1 | Stroke Color '..P.edge)
    shape('Path TankFootLeft | Fill LinearGradient RimLight | StrokeWidth 1 | Stroke Color '..P.edge)
    shape(line(96,146,106,114,1.1,color(235,247,233,54)))
    shape('Path TankShell | Fill LinearGradient MetalDepth | StrokeWidth 0')
    shape('Ellipse 143,67,52,57 | Fill LinearGradient RimLight | StrokeWidth 0')
    shape(ellipse(143,67,46,51,P.glass))
    water(ellipse(143,67,46,51,clear),97,16,92,102,tank)
    option('TankGlint','94,55 | CurveTo 141,12,100,31,116,14')
    shape('Path TankGlint | StrokeWidth 1.1 | Stroke Color 226,247,235,65 | StrokeStartCap Round | StrokeEndCap Round')
    option('Inlet','212,26 | LineTo 157,26 | CurveTo 147,36,151,26,147,30 | LineTo 147,49 | CurveTo 139,57,147,54,144,57 | LineTo 124,57')
    shape('Path Inlet | StrokeWidth 10 | Stroke Color '..P.edge..' | StrokeStartCap Round | StrokeEndCap Round',true)
    shape('Path Inlet | StrokeWidth 6 | Stroke Color '..P.metal..' | StrokeStartCap Round | StrokeEndCap Round',true)
    shape('Path Inlet | StrokeWidth 3.8 | Stroke Color '..P.shell..' | StrokeStartCap Round | StrokeEndCap Round',true)
    option('ProviderCloud','215,38 | CurveTo 211,18,200,38,198,21 | CurveTo 231,11,214,9,224,7 | CurveTo 256,8,237,2,250,2 | CurveTo 270,14,263,7,268,9 | CurveTo 272,38,285,14,290,38 | ClosePath 1')
    shape('Path ProviderCloud | Fill Color 0,0,0,40 | StrokeWidth 0 | Offset 0,2',true)
    shape('Path ProviderCloud | Fill LinearGradient MetalDepth | StrokeWidth 1 | Stroke Color '..P.metal,true)
    pipeClock(147,44,52,true)
    option('PotFootLeft','119,154 | LineTo 130,133 | LineTo 145,135 | LineTo 137,154 | ClosePath 1')
    option('PotFootRight','194,135 | LineTo 208,132 | LineTo 219,151 | LineTo 219,154 | LineTo 202,154 | ClosePath 1')
    shape('Path PotFootLeft | Fill LinearGradient RimLight | StrokeWidth 1 | Stroke Color '..P.edge)
    shape('Path PotFootRight | Fill LinearGradient MetalDepth | StrokeWidth 1 | Stroke Color '..P.edge)
    shape(line(126,151,134,137,1,color(235,247,233,56)))
    option('FillPipe','196,51 | LineTo 203,51 | CurveTo 211,59,209,51,211,54 | LineTo 211,65 | CurveTo 202,74,211,71,207,74 | LineTo 181,74 | CurveTo 173,82,175,74,173,77 | LineTo 173,87')
    shape('Path FillPipe | StrokeWidth 7 | Stroke Color '..P.edge..' | StrokeStartCap Round | StrokeEndCap Round')
    shape('Path FillPipe | StrokeWidth 4 | Stroke Color '..P.metal..' | StrokeStartCap Round | StrokeEndCap Round')
    option('Outlet','218,100 | LineTo 224,100 | CurveTo 232,108,230,100,232,103 | LineTo 232,115')
    shape('Path Outlet | StrokeWidth 5.5 | Stroke Color '..P.metal..' | StrokeStartCap Round | StrokeEndCap Round')
    shape(rect(116,86,111,60,29,color(0,0,0,55)))
    shape('Rectangle 115,84,108,60,28,28 | Fill LinearGradient RimLight | StrokeWidth 0');shape(rect(120,89,98,50,24,P.glass))
    water(rect(120,89,98,50,24,clear),120,89,98,50,v)
    option('PotGlint','119,105 | CurveTo 140,86,123,95,130,86 | LineTo 158,86')
    shape('Path PotGlint | StrokeWidth 1.1 | Stroke Color 226,247,235,72 | StrokeStartCap Round | StrokeEndCap Round')
    shape(rect(164,81,18,8,3,P.shell));shape(ellipse(173,82,9,3,P.metal))
    local head,tail=clamp((f-.12)/.12),clamp((f-.64)/.16)
    local surface=139-50*(v or 0)/100
    local length=math.max(2,surface-88)
    local flow=p.fx and not paused and head>tail
    shape(line(173,88+length*tail,173,88+length*head,2.4,flow and P.foam or clear))
    local splash=p.fx and not paused and f>.24 and f<.77
    local spray=splash and 1+math.sin(phase*43)*.65 or 0
    shape(line(173,surface,169,surface-spray*3,1,splash and P.foam or clear))
    shape(line(173,surface,177,surface-spray*2,1,splash and P.foam or clear))
    pipeClock(211,65,43)
    local heat=clamp((p.rpm or 0)/48)^1.25
    local wave=paused and 0 or math.sin(phase*8)*heat
    local flameWidth, flameHeight = 3+7*heat, 4+14*heat+2*wave
    shape(ellipse(169,148,13+12*heat,5+7*heat,color(255,123,46,(p.blocked or not row.short) and 0 or math.floor(24+65*heat))))
    local fire=(p.blocked or not row.short) and clear or '246,151,53'
    local core=(p.blocked or not row.short) and clear or '255,224,145'
    local flamePath=string.format('%.2f,152 | CurveTo %.2f,%.2f,%.2f,%.2f | CurveTo %.2f,152,%.2f,%.2f | ClosePath 1',169-flameWidth,169+wave*3,152-flameHeight,166-flameWidth,147,169+flameWidth,176+flameWidth,148-flameHeight*.65)
    if set(meter,'FlamePath',flamePath) then changed=true end
    shape('Path FlamePath | Fill Color '..fire..' | StrokeWidth 0')
    shape(ellipse(169,150-flameHeight*.16,flameWidth*.38,flameHeight*.20,core))
    shape(rect(158,152,22,4,1,P.metal))
    option('WheelFootLeft','274,151 | LineTo 284,129 | LineTo 297,131 | LineTo 291,151 | ClosePath 1')
    option('WheelFootRight','319,131 | LineTo 332,128 | LineTo 342,151 | LineTo 324,151 | ClosePath 1')
    shape('Path WheelFootLeft | Fill LinearGradient RimLight | StrokeWidth 1 | Stroke Color '..P.edge)
    shape('Path WheelFootRight | Fill LinearGradient MetalDepth | StrokeWidth 1 | Stroke Color '..P.edge)
    shape(line(280,147,286,134,1.1,color(235,247,233,60)))
    shape(line(326,147,322,135,1.1,color(235,247,233,42)))
    shape(rect(217,149,131,6,2,P.metal));shape(line(220,150,345,150,1,color(224,238,226,65)))
    shape(ellipse(242,150,28,3.8,color(0,0,0,68)))
    option('CylinderFootLeft','218,149 | LineTo 224,135 | LineTo 233,136 | LineTo 231,149 | ClosePath 1')
    option('CylinderFootRight','249,136 | LineTo 258,135 | LineTo 264,149 | LineTo 252,149 | ClosePath 1')
    shape('Path CylinderFootLeft | Fill LinearGradient RimLight | StrokeWidth 1 | Stroke Color '..P.edge)
    shape('Path CylinderFootRight | Fill LinearGradient RimLight | StrokeWidth 1 | Stroke Color '..P.edge)
    shape(line(222,147,226,137,1,color(235,247,233,65)))
    shape(line(256,147,253,137,1,color(235,247,233,65)))
    shape(rect(214,114,54,24,7,color(0,0,0,75)))
    shape('Rectangle 213,113,54,24,6,6 | Fill LinearGradient RimLight | StrokeWidth 1 | Stroke Color '..P.edge)
    shape(rect(217,118,43,17,3,P.glass))
    shape(line(220,119,255,119,1,color(226,247,235,65)))
    shape(rect(259,115,8,21,3,P.metal));shape(rect(261,122,7,9,2,P.shell))
    local cx,cy=M.wheelX,M.wheelY
    shape('Ellipse 307.5,100,41,41 | Fill LinearGradient RimLight | StrokeWidth 0');shape(ellipse(cx,cy,36.5,36.5,P.bg))
    local a=p.angle or 0
    local function spoke(angle)
        local x,y=36*math.cos(angle),36*math.sin(angle)
        shape(line(cx-x,cy-y,cx+x,cy+y,3,P.metal))
    end
    spoke(a);spoke(a+math.pi/2)
    shape(ellipse(cx,cy,5,5,P.metal))
    shape(ellipse(cx+38.5*math.cos(a-.42),cy+38.5*math.sin(a-.42),2.3,2.3,'255,228,159'))
    local px,py,slide,piston=M.linkage(a)
    shape(line(cx,cy,px,py,4,P.metal));shape(line(piston,127.5,slide,127.5,4,'99,87,68'))
    shape(line(piston,126.5,slide,126.5,2.6,'230,219,181'))
    shape(rect(piston-2.5,120.5,6,12,1.3,'133,117,91'))
    shape(rect(piston-2.5,120.5,4.7,11,1,'230,219,181'))
    shape(line(piston-1.6,122,piston-1.6,130,1,'255,244,206'))
    shape(line(slide,126.5,px,py,3.8,'220,165,83'));shape(ellipse(slide,126.5,2,2,'252,221,164'));shape(ellipse(px,py,2.7,2.7,'255,235,184'))
    glow('weekly',143,56,38,19);glow('short',169,108,28,13)
    if changed then SKIN:Bang('!UpdateMeter',meter) end
    text(name..'Weekly',percent(row.weekly),row.weekly and row.weekly<=10 and lowColor or '255,244,219')
    text(name..'Short',percent(row.short),p.blocked and '171,185,183' or row.short and row.short<=10 and lowColor or '255,244,219')
    text(name..'WeeklyReset',resetLabel(row.weeklyReset,true,now))
    text(name..'ShortReset',p.blocked and 'HOLD' or resetLabel(row.shortReset,false,now))
    text(name..'Note',p.blocked and 'WEEKLY LIMIT REACHED' or row.short and row.short<=10 and '5H QUOTA LOW' or row.weekly and row.weekly<=10 and 'WEEKLY QUOTA LOW' or '')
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
    footer='Reading codexbar-cli...'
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

function ToastFinished()
    toastBusy=false
end

function TogglePause()
    paused=not paused
    SKIN:Bang('!WriteKeyValue','Variables','Motion',paused and '0' or '1',SKIN:GetVariable('@')..'SteamSettings.inc')
end

function Initialize()
    M=dofile(SKIN:GetVariable('@')..'SteamModel.lua')
    model=M.new()
    demoMode=SKIN:GetVariable('DataMode')~='Live'
    paused=SKIN:GetVariable('Motion')=='0'
    notifications=SKIN:GetVariable('Notifications')~='0'
    ratio=clamp(tonumber(SKIN:GetVariable('BoilerRatio')) or .20)
    output=SKIN:GetMeasure('SteamPoll')
    cache,paints,toastQueue={},{},{}
    phase,clock,demoStep,nextPoll=0,os.time()-60,0,0
    busy,toastBusy,footer=false,false,''
    for _,id in ipairs(ids) do
        local n=captions[id]
        paints[id]=palette(SKIN:GetVariable(n..'Color',''),id=='codex' and {69,188,175} or {215,135,99})
        model.providers[id].angle=id=='codex' and 2.4 or .35
    end
    if demoMode then DemoNext() end
end

function Update()
    local now=os.time()
    local dt=M.frameSeconds
    phase=phase+dt
    if not demoMode and not busy and now>=nextPoll then RefreshNow() end
    if not toastBusy and #toastQueue>0 then
        toastBusy=true
        SKIN:Bang('!SetVariable','SteamAlertBatch',table.concat(toastQueue,','))
        toastQueue={}
        SKIN:Bang('!CommandMeasure','SteamToast','Run')
    end
    for _,id in ipairs(ids) do
        local p=model.providers[id]
        local target=M.visibleRpm(p.target or 0)
        p.rpm=(p.rpm or 0)+(target-(p.rpm or 0))*(1-math.exp(-5*dt))
        if math.abs(p.rpm-target)<.035 then p.rpm=target end
        if not paused and p.rpm>0 then p.angle=(p.angle+p.rpm*dt*math.pi/30)%(2*math.pi) end
        draw(id,demoMode and clock or now)
    end
    local label=demoMode and ('DEMO  '..demoStep..'/'..#steps..'  /  click for next sample') or (footer~='' and footer or string.format('Updated %s  /  next in %ds',updated or '--',math.max(0,nextPoll-now)))
    text('SteamFooter',label..(paused and '  /  PAUSED' or ''))
    return 0
end
